using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Payments.Checkout;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Api.Modules.Payments.Gateways;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 005 US3 background pass (T035; FR-013, FR-014; research.md R5), run directly with the test clock: the hold ends
/// at 15 minutes and not before, a paid order the Driver never came back from is settled after 5 minutes, an
/// unpaid one stays « En cours » until the gateway page can't be paid any more, a late payment is refunded, and
/// one failing step doesn't stop the others. Now is Monday 14 December 2026, 12:00 in Tunis.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PaymentsSweepTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public PaymentsSweepTests(SqlServerFixture sql)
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
        var driver = await api.SeedDriverAsync("Salma Ben Ali", plates: ["111TU1", "222TU2"]);
        return (parking, driver, api.CreateUserClient(driver.Id));
    }

    private static async Task<BookingDto> BookAsync(HttpClient client, TestParking parking, SeededDriver driver, string space = "A01", int vehicle = 0)
    {
        var response = await client.PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space(space).Id, driver.VehicleIds[vehicle]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BookingDto>())!;
    }

    private static async Task<(Guid PaymentId, string OrderId)> StartAsync(HttpClient client, Guid bookingId, bool pay = false)
    {
        var start = await client.PostAsJsonAsync($"/api/payments/bookings/{bookingId}/start", new StartPaymentRequest("fr"));
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var started = (await start.Content.ReadFromJsonAsync<StartPaymentResponse>())!;
        var orderId = started.RedirectUrl[(started.RedirectUrl.LastIndexOf('/') + 1)..];
        if (pay)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync($"/api/payments/simulator/{orderId}", new SimulatorPayRequest(false))).StatusCode);
        }

        return (started.PaymentId, orderId);
    }

    private async Task<SweepResult> SweepAsync(ParkinyApiFactory? api = null)
    {
        await using var scope = (api ?? _api).Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PaymentsSweep>().RunOnceAsync();
    }

    private async Task<Payment> PaymentAsync(Guid id)
    {
        await using var db = _sql.CreatePaymentsDbContext();
        return await db.Payments.AsNoTracking().SingleAsync(p => p.Id == id);
    }

    private async Task<BookingState> StateAsync(Guid bookingId)
    {
        await using var db = _sql.CreateBookingsDbContext();
        return await db.Bookings.AsNoTracking().Where(b => b.Id == bookingId).Select(b => b.Status).SingleAsync();
    }

    [Fact]
    public async Task The_hold_ends_at_15_minutes_and_not_one_second_before_and_the_space_is_free_again()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, parking, driver);

        _api.Clock.Advance(TimeSpan.FromMinutes(14) + TimeSpan.FromSeconds(59));
        await SweepAsync();
        Assert.Equal(BookingState.Pending, await StateAsync(booking.Id));

        _api.Clock.Advance(TimeSpan.FromSeconds(1));
        var result = await SweepAsync();

        Assert.True(result.Expired >= 1);
        Assert.Equal(BookingState.Expired, await StateAsync(booking.Id));
        var other = await _api.SeedDriverAsync("Autre", plates: "999TU9");
        var again = await _api.CreateUserClient(other.Id)
            .PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, other.VehicleIds[0]));
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    [Fact]
    public async Task A_paid_order_the_driver_never_came_back_from_is_settled_after_5_minutes_before_the_hold_ends()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, parking, driver);
        var (paymentId, _) = await StartAsync(client, booking.Id, pay: true);

        _api.Clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));
        await SweepAsync();
        Assert.Equal(PaymentState.Started, (await PaymentAsync(paymentId)).State); // too young to ask about

        _api.Clock.Advance(TimeSpan.FromSeconds(1));
        var result = await SweepAsync();

        Assert.True(result.Settled >= 1);
        Assert.Equal(PaymentState.Succeeded, (await PaymentAsync(paymentId)).State);
        Assert.Equal(BookingState.Confirmed, await StateAsync(booking.Id));
        _api.Clock.Advance(TimeSpan.FromMinutes(30));
        await SweepAsync();
        Assert.Equal(BookingState.Confirmed, await StateAsync(booking.Id)); // a paid booking never expires
    }

    [Fact]
    public async Task An_unpaid_attempt_stays_started_until_the_gateway_page_can_not_be_paid_any_more()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, parking, driver);
        var (paymentId, _) = await StartAsync(client, booking.Id);

        _api.Clock.Advance(TimeSpan.FromMinutes(6));
        await SweepAsync();
        Assert.Equal(PaymentState.Started, (await PaymentAsync(paymentId)).State);

        _api.Clock.Advance(TimeSpan.FromMinutes(18)); // 24 minutes: the hold is over, the gateway page may still be paid
        await SweepAsync();
        Assert.Equal(PaymentState.Started, (await PaymentAsync(paymentId)).State);
        Assert.Equal(BookingState.Expired, await StateAsync(booking.Id));

        _api.Clock.Advance(TimeSpan.FromMinutes(1)); // 25 minutes = hold + 10
        await SweepAsync();
        var payment = await PaymentAsync(paymentId);
        Assert.Equal(PaymentState.Declined, payment.State);
        Assert.NotNull(payment.SettledAt);
    }

    [Fact]
    public async Task A_payment_the_gateway_confirms_after_the_hold_is_refunded_as_late_and_the_booking_expires()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, parking, driver);
        var (paymentId, _) = await StartAsync(client, booking.Id, pay: true);

        _api.Clock.Advance(TimeSpan.FromMinutes(16));
        await SweepAsync();

        var payment = await PaymentAsync(paymentId);
        Assert.Equal((PaymentState.Succeeded, RefundState.Refunded, RefundReason.Late), (payment.State, payment.RefundState, payment.RefundReason));
        Assert.Equal(BookingState.Expired, await StateAsync(booking.Id));
    }

    [Fact]
    public async Task A_failing_step_does_not_stop_the_others()
    {
        using var api = new ParkinyApiFactory(_sql) { Gateway = _ => new BrokenStatusGateway() };
        api.Clock.Set(Now);
        var (parking, driver, client) = await ArrangeAsync(api);
        var booking = await BookAsync(client, parking, driver);
        var (paymentId, _) = await StartAsync(client, booking.Id);

        api.Clock.Advance(TimeSpan.FromMinutes(16)); // the gateway throws when asked, the hold is over
        var result = await SweepAsync(api);

        Assert.True(result.Expired >= 1);
        Assert.Equal(BookingState.Expired, await StateAsync(booking.Id));
        Assert.Equal(PaymentState.Started, (await PaymentAsync(paymentId)).State);
    }

    /// <summary>Registers fine, then throws whenever it is asked about an order.</summary>
    private sealed class BrokenStatusGateway : IPaymentGateway
    {
        public string Provider => "Simulator";

        public Task<GatewayRegistration> RegisterAsync(GatewayOrder order, CancellationToken ct) =>
            Task.FromResult(new GatewayRegistration(true, "BROKEN-" + order.PaymentId.ToString("N"), new Uri("/paiement/simulateur/x", UriKind.Relative), null));

        public Task<GatewayStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct) =>
            throw new InvalidOperationException("The gateway is on fire.");

        public Task<GatewayRefund> RefundAsync(string gatewayOrderId, int amountMillimes, CancellationToken ct) =>
            Task.FromResult(new GatewayRefund(true, null));
    }
}
