using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Api.Modules.Payments.Checkout;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Api.Modules.Payments.Gateways;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.Payments;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 005 US3 « Driver pays at booking » (T034; FR-012–FR-015, FR-021, FR-022): a booking is held 15 minutes,
/// paying on the simulator confirms it, a refusal can be retried, a forged or repeated return changes nothing,
/// a payment that arrives late, twice or after a cancellation is refunded in full, and a gateway that is down
/// leaves the booking waiting. Now is Monday 14 December 2026, 12:00 in Tunis; the booking is for tomorrow.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PaymentFlowTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public PaymentFlowTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private async Task<(TestParking Parking, SeededDriver Driver, HttpClient Client)> ArrangeAsync(ParkinyApiFactory? api = null)
    {
        api ??= _api;
        var owner = await api.SeedOwnerAsync();
        var parking = await api.SeedBookingParkingAsync(owner);
        var driver = await api.SeedDriverAsync("Salma Ben Ali", plates: ["111TU1", "222TU2", "333TU3", "444TU4"]);
        return (parking, driver, api.CreateUserClient(driver.Id));
    }

    private static CreateBookingRequest RequestFor(TestParking parking, SeededDriver driver, string space = "A01", int vehicle = 0, int hour = 10) =>
        Request(parking.Id, parking.Space(space).Id, driver.VehicleIds[vehicle], ("2026-12-15", $"{hour:00}:00", "2026-12-15", $"{hour + 1:00}:00"));

    private static async Task<BookingDto> BookAsync(HttpClient driver, CreateBookingRequest request)
    {
        var response = await driver.PostAsJsonAsync("/api/bookings", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BookingDto>())!;
    }

    private static async Task<(Guid PaymentId, string OrderId)> StartAsync(HttpClient driver, Guid bookingId)
    {
        var start = await driver.PostAsJsonAsync($"/api/payments/bookings/{bookingId}/start", new StartPaymentRequest("fr"));
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var started = (await start.Content.ReadFromJsonAsync<StartPaymentResponse>())!;
        return (started.PaymentId, started.RedirectUrl[(started.RedirectUrl.LastIndexOf('/') + 1)..]);
    }

    private static async Task ChooseAsync(HttpClient driver, string orderId, bool decline = false) =>
        Assert.Equal(HttpStatusCode.NoContent, (await driver.PostAsJsonAsync($"/api/payments/simulator/{orderId}", new SimulatorPayRequest(decline))).StatusCode);

    private static async Task<string> ReturnAsync(HttpClient driver, Guid paymentId)
    {
        var response = await driver.GetAsync($"/api/payments/return?paymentId={paymentId}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.OriginalString;
    }

    private async Task<Payment> PaymentAsync(Guid paymentId)
    {
        await using var db = _sql.CreatePaymentsDbContext();
        return await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId);
    }

    private async Task<BookingState> StateAsync(Guid bookingId)
    {
        await using var db = _sql.CreateBookingsDbContext();
        return await db.Bookings.AsNoTracking().Where(b => b.Id == bookingId).Select(b => b.Status).SingleAsync();
    }

    [Fact]
    public async Task A_new_booking_is_held_for_15_minutes_with_its_price_and_no_qr_code()
    {
        var (parking, driver, client) = await ArrangeAsync();

        var booking = await BookAsync(client, RequestFor(parking, driver));

        Assert.Equal(BookingStatus.AwaitingPayment, booking.Status);
        Assert.Equal(Now.UtcDateTime.AddMinutes(15), booking.PaymentDueUtc);
        Assert.Equal(2000, booking.PriceMillimes); // 1 h at 2,000 TND
        var detail = (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!;
        Assert.Null(detail.QrSvg);
        var mine = (await client.GetFromJsonAsync<MyBookings>("/api/bookings/mine"))!;
        Assert.Contains(mine.Upcoming, b => b.Id == booking.Id && b.Status == BookingStatus.AwaitingPayment);
    }

    [Fact]
    public async Task The_pay_page_gives_the_amount_the_deadline_and_the_seconds_left()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        _api.Clock.Advance(TimeSpan.FromMinutes(5));

        var page = (await client.GetFromJsonAsync<PayPageDto>($"/api/payments/bookings/{booking.Id}/pay"))!;

        Assert.Equal(2000, page.AmountMillimes);
        Assert.Equal(10 * 60, page.SecondsLeft);
        Assert.Equal("Parking Lac 1", page.Parking);
        Assert.Null(page.LastAttempt);
    }

    [Fact]
    public async Task Paying_on_the_simulator_confirms_the_booking_and_shows_its_qr_code()
    {
        var (parking, driver, client) = await ArrangeAsync();

        var booking = await client.BookAndPayAsync(RequestFor(parking, driver));

        Assert.Equal(BookingStatus.Upcoming, booking.Status);
        Assert.NotNull((await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!.QrSvg);
        await using var db = _sql.CreatePaymentsDbContext();
        var payment = await db.Payments.AsNoTracking().SingleAsync(p => p.BookingId == booking.Id);
        Assert.Equal((PaymentState.Succeeded, RefundState.None, 2000, "Simulator"), (payment.State, payment.RefundState, payment.AmountMillimes, payment.Provider));
        Assert.Matches("^PK-[A-Z2-7]{9}$", payment.Reference);
        Assert.NotNull(payment.SettledAt);
    }

    [Fact]
    public async Task A_refused_payment_leaves_the_booking_pending_and_a_new_try_works()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));

        var refused = await client.PayAsync(booking.Id, decline: true);

        Assert.Equal(PaymentState.Declined, (await PaymentAsync(refused)).State);
        Assert.Equal(BookingState.Pending, await StateAsync(booking.Id));
        var page = (await client.GetFromJsonAsync<PayPageDto>($"/api/payments/bookings/{booking.Id}/pay"))!;
        Assert.Equal(PaymentState.Declined, page.LastAttempt!.State);

        var paid = await client.PayAsync(booking.Id);

        Assert.Equal(PaymentState.Succeeded, (await PaymentAsync(paid)).State);
        Assert.Equal(BookingState.Confirmed, await StateAsync(booking.Id));
        Assert.Equal(2, await CountPaymentsAsync(booking.Id)); // the refusal stays « Refusé »
    }

    private async Task<int> CountPaymentsAsync(Guid bookingId)
    {
        await using var db = _sql.CreatePaymentsDbContext();
        return await db.Payments.CountAsync(p => p.BookingId == bookingId);
    }

    [Fact]
    public async Task Coming_back_without_paying_declines_the_attempt_and_the_return_is_never_trusted()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        var (paymentId, _) = await StartAsync(client, booking.Id);

        var location = await ReturnAsync(client, paymentId); // a forged return: nothing was paid

        Assert.Equal($"/reservations/{booking.Id}/payer?erreur=payment_declined", location);
        Assert.Equal(PaymentState.Declined, (await PaymentAsync(paymentId)).State);
        Assert.Equal(BookingState.Pending, await StateAsync(booking.Id));
    }

    [Fact]
    public async Task A_repeated_return_changes_nothing_and_shows_the_same_receipt()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        var (paymentId, orderId) = await StartAsync(client, booking.Id);
        await ChooseAsync(client, orderId);

        var first = await ReturnAsync(client, paymentId);
        var settled = (await PaymentAsync(paymentId)).SettledAt;
        var second = await ReturnAsync(client, paymentId);

        Assert.Equal($"/paiements/{paymentId}/recu", first);
        Assert.Equal(first, second);
        Assert.Equal(settled, (await PaymentAsync(paymentId)).SettledAt);
        Assert.Equal(1, await CountPaymentsAsync(booking.Id));
    }

    [Fact]
    public async Task Another_drivers_return_and_pay_page_are_not_found()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        var (paymentId, orderId) = await StartAsync(client, booking.Id);
        var other = _api.CreateUserClient((await _api.SeedDriverAsync("Autre", plates: "999TU9")).Id);

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/payments/return?paymentId={paymentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/payments/bookings/{booking.Id}/pay")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"/api/payments/bookings/{booking.Id}/start", new StartPaymentRequest("fr"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/payments/simulator/{orderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"/api/payments/simulator/{orderId}", new SimulatorPayRequest(false))).StatusCode);
        Assert.Equal(PaymentState.Started, (await PaymentAsync(paymentId)).State);
    }

    [Fact]
    public async Task The_simulator_page_gives_the_amount_and_the_return_address()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        var (paymentId, orderId) = await StartAsync(client, booking.Id);

        var order = (await client.GetFromJsonAsync<SimulatorOrderDto>($"/api/payments/simulator/{orderId}"))!;

        Assert.Equal((2000, "Parking Lac 1", $"/api/payments/return?paymentId={paymentId}"), (order.AmountMillimes, order.ParkingName, order.ReturnUrl));
    }

    [Fact]
    public async Task Starting_after_the_deadline_is_refused_with_hold_expired()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        _api.Clock.Advance(TimeSpan.FromMinutes(15)); // the deadline itself is already too late

        var response = await client.PostAsJsonAsync($"/api/payments/bookings/{booking.Id}/start", new StartPaymentRequest("fr"));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, PaymentProblemTypes.HoldExpired);
        Assert.Equal(0, await CountPaymentsAsync(booking.Id));
        await AssertProblemAsync(await client.GetAsync($"/api/payments/bookings/{booking.Id}/pay"), HttpStatusCode.Conflict, PaymentProblemTypes.HoldExpired);
    }

    [Fact]
    public async Task A_paid_booking_can_not_be_paid_again()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await client.BookAndPayAsync(RequestFor(parking, driver));

        var response = await client.PostAsJsonAsync($"/api/payments/bookings/{booking.Id}/start", new StartPaymentRequest("fr"));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, PaymentProblemTypes.PaymentNotPending);
    }

    [Fact]
    public async Task A_payment_that_arrives_after_the_deadline_is_refunded_and_the_booking_stays_expired()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        var (paymentId, orderId) = await StartAsync(client, booking.Id);
        await ChooseAsync(client, orderId); // paid at the gateway…
        _api.Clock.Advance(TimeSpan.FromMinutes(16)); // …but the Driver comes back after the hold

        var location = await ReturnAsync(client, paymentId);
        await SweepAsync();

        Assert.Equal("/mes-reservations?info=late_refunded", location);
        var payment = await PaymentAsync(paymentId);
        Assert.Equal((PaymentState.Succeeded, RefundState.Refunded, RefundReason.Late), (payment.State, payment.RefundState, payment.RefundReason));
        Assert.NotNull(payment.RefundedAt);
        Assert.Equal(BookingState.Expired, await StateAsync(booking.Id));
        Assert.Equal(BookingStatus.Expired, (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!.Status);
    }

    [Fact]
    public async Task A_second_success_for_the_same_booking_is_refunded_as_a_duplicate()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        var (first, firstOrder) = await StartAsync(client, booking.Id);
        var (second, secondOrder) = await StartAsync(client, booking.Id); // e.g. a second browser tab
        await ChooseAsync(client, firstOrder);
        await ChooseAsync(client, secondOrder);

        var firstLocation = await ReturnAsync(client, first);
        var secondLocation = await ReturnAsync(client, second);

        Assert.Equal($"/paiements/{first}/recu", firstLocation);
        Assert.Equal("/mes-reservations", secondLocation);
        var duplicate = await PaymentAsync(second);
        Assert.Equal((PaymentState.Succeeded, RefundState.Refunded, RefundReason.Duplicate), (duplicate.State, duplicate.RefundState, duplicate.RefundReason));
        Assert.Equal(RefundState.None, (await PaymentAsync(first)).RefundState);
        Assert.Equal(BookingState.Confirmed, await StateAsync(booking.Id));
    }

    [Fact]
    public async Task A_booking_cancelled_while_the_payment_is_open_is_refunded_when_the_gateway_confirms()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        var (paymentId, orderId) = await StartAsync(client, booking.Id);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/bookings/{booking.Id}/cancel", null)).StatusCode);
        await ChooseAsync(client, orderId);

        var location = await ReturnAsync(client, paymentId);

        Assert.Equal("/mes-reservations?info=refunded", location);
        var payment = await PaymentAsync(paymentId);
        Assert.Equal((PaymentState.Succeeded, RefundState.Refunded, RefundReason.Cancelled), (payment.State, payment.RefundState, payment.RefundReason));
        Assert.Equal(BookingState.Cancelled, await StateAsync(booking.Id));
    }

    [Fact]
    public async Task A_pending_booking_counts_in_the_limit_of_three()
    {
        var (parking, driver, client) = await ArrangeAsync();
        await BookAsync(client, RequestFor(parking, driver, "A01", 0, 8));
        await BookAsync(client, RequestFor(parking, driver, "A02", 1, 10));
        await BookAsync(client, RequestFor(parking, driver, "A03", 2, 12));

        var fourth = await client.PostAsJsonAsync("/api/bookings", RequestFor(parking, driver, "A04", 3, 14));

        await AssertProblemAsync(fourth, HttpStatusCode.Conflict, BookingProblemTypes.BookingLimit);
    }

    [Fact]
    public async Task A_held_space_is_not_offered_to_someone_else_until_the_hold_ends()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        var otherDriver = await _api.SeedDriverAsync("Autre", plates: "888TU8");
        var otherClient = _api.CreateUserClient(otherDriver.Id);

        var taken = await otherClient.PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, otherDriver.VehicleIds[0]));
        await AssertProblemAsync(taken, HttpStatusCode.Conflict, BookingProblemTypes.SpaceTaken);

        _api.Clock.Advance(TimeSpan.FromMinutes(15));
        await SweepAsync();
        Assert.Equal(BookingState.Expired, await StateAsync(booking.Id));

        var free = await otherClient.PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, otherDriver.VehicleIds[0]));
        Assert.Equal(HttpStatusCode.Created, free.StatusCode);
    }

    [Fact]
    public async Task A_suspended_driver_can_not_start_a_payment()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, RequestFor(parking, driver));
        await using (var users = _sql.CreateDbContext())
        {
            await users.Users.Where(u => u.Id == driver.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, UserStatus.Suspended));
        }

        var response = await client.PostAsJsonAsync($"/api/payments/bookings/{booking.Id}/start", new StartPaymentRequest("fr"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, await CountPaymentsAsync(booking.Id));
    }

    [Theory]
    [InlineData(GatewayErrors.Unavailable, HttpStatusCode.ServiceUnavailable, PaymentProblemTypes.GatewayUnavailable)]
    [InlineData("clictopay_5", HttpStatusCode.BadGateway, PaymentProblemTypes.GatewayRefused)]
    public async Task A_gateway_that_fails_on_register_leaves_the_booking_pending_and_no_payment(string error, HttpStatusCode status, string problem)
    {
        using var api = new ParkinyApiFactory(_sql) { Gateway = _ => new FailingGateway(error) };
        api.Clock.Set(Now);
        var (parking, driver, client) = await ArrangeAsync(api);
        var booking = await BookAsync(client, RequestFor(parking, driver));

        var response = await client.PostAsJsonAsync($"/api/payments/bookings/{booking.Id}/start", new StartPaymentRequest("fr"));

        await AssertProblemAsync(response, status, problem);
        Assert.Equal(0, await CountPaymentsAsync(booking.Id));
        Assert.Equal(BookingState.Pending, await StateAsync(booking.Id));
    }

    [Fact]
    public async Task A_refund_the_gateway_refuses_is_kept_and_tried_again_by_the_sweep()
    {
        using var api = new ParkinyApiFactory(_sql) { FailRefunds = true };
        api.Clock.Set(Now);
        var (parking, driver, client) = await ArrangeAsync(api);
        var booking = await BookAsync(client, RequestFor(parking, driver));
        var (paymentId, orderId) = await StartAsync(client, booking.Id);
        await ChooseAsync(client, orderId);
        api.Clock.Advance(TimeSpan.FromMinutes(16));

        await ReturnAsync(client, paymentId);

        var payment = await PaymentAsync(paymentId);
        Assert.Equal((RefundState.Requested, RefundReason.Late, 1, GatewayErrors.SimulatedRefundFailure), (payment.RefundState, payment.RefundReason, payment.RefundTries, payment.RefundLastError));

        api.Clock.Advance(TimeSpan.FromHours(2));
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PaymentsSweep>().RunOnceAsync();

        Assert.Equal(2, (await PaymentAsync(paymentId)).RefundTries);
    }

    private async Task SweepAsync()
    {
        await using var scope = _api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PaymentsSweep>().RunOnceAsync();
    }

    /// <summary>A gateway whose registration always fails with the given code.</summary>
    private sealed class FailingGateway(string error) : IPaymentGateway
    {
        public string Provider => "Simulator";

        public Task<GatewayRegistration> RegisterAsync(GatewayOrder order, CancellationToken ct) =>
            Task.FromResult(new GatewayRegistration(false, null, null, error));

        public Task<GatewayStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct) =>
            Task.FromResult(new GatewayStatus(GatewayOrderState.Unknown, null, error));

        public Task<GatewayRefund> RefundAsync(string gatewayOrderId, int amountMillimes, CancellationToken ct) =>
            Task.FromResult(new GatewayRefund(false, error));
    }
}
