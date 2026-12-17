using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 005 US4 receipts and « Mes paiements » (T040; FR-026–FR-029, FR-034): the receipt of a paid booking with all its
/// fields and its refund, another Driver's or an unsuccessful payment is not found, the list is the Driver's own,
/// newest first, with each state, and the booking shows its payment and reference. Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReceiptEndpointsTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ReceiptEndpointsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private async Task<(TestParking Parking, SeededDriver Driver, HttpClient Client)> ArrangeAsync()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        var driver = await _api.SeedDriverAsync("Salma Ben Ali", plates: ["111TU1", "222TU2", "333TU3"]);
        return (parking, driver, _api.CreateUserClient(driver.Id));
    }

    private static async Task<BookingDto> BookAsync(HttpClient client, TestParking parking, SeededDriver driver, string space, int vehicle, int hour)
    {
        var request = Request(parking.Id, parking.Space(space).Id, driver.VehicleIds[vehicle], ("2026-12-15", $"{hour:00}:00", "2026-12-15", $"{hour + 2:00}:00"));
        var response = await client.PostAsJsonAsync("/api/bookings", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BookingDto>())!;
    }

    private async Task SetRefundAsync(Guid paymentId, RefundState state)
    {
        await using var db = _sql.CreatePaymentsDbContext();
        await db.Payments.Where(p => p.Id == paymentId).ExecuteUpdateAsync(s => s
            .SetProperty(p => p.RefundState, state)
            .SetProperty(p => p.RefundReason, RefundReason.Driver)
            .SetProperty(p => p.RefundedAt, state == RefundState.Refunded ? Now.AddHours(1) : (DateTimeOffset?)null));
    }

    [Fact]
    public async Task The_receipt_of_a_paid_booking_shows_every_field()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, parking, driver, "A01", 0, 10);
        var paymentId = await client.PayAsync(booking.Id);

        var receipt = (await client.GetFromJsonAsync<ReceiptDto>($"/api/payments/{paymentId}/receipt"))!;

        Assert.Equal(("Parking Lac 1", "Rue du Lac Léman, Les Berges du Lac, Tunis", "Niveau 0", "A01", "111TU1"),
            (receipt.Parking, receipt.Address, receipt.Level, receipt.Space, receipt.Plate));
        Assert.Equal("2026-12-15T10:00 → 2026-12-15T12:00", receipt.Slot);
        Assert.Equal((4000, PaymentState.Succeeded, Now), (receipt.AmountMillimes, receipt.State, receipt.PaidAt));
        Assert.Matches("^PK-[A-Z2-7]{9}$", receipt.Reference);
        Assert.Null(receipt.Refund);
    }

    [Theory]
    [InlineData(RefundState.Requested, true)]
    [InlineData(RefundState.Refunded, false)]
    public async Task A_refund_shows_on_the_receipt_with_its_amount_and_date(RefundState state, bool inProgress)
    {
        var (parking, driver, client) = await ArrangeAsync();
        var paymentId = await client.PayAsync((await BookAsync(client, parking, driver, "A01", 0, 10)).Id);
        await SetRefundAsync(paymentId, state);

        var refund = (await client.GetFromJsonAsync<ReceiptDto>($"/api/payments/{paymentId}/receipt"))!.Refund!;

        Assert.Equal((4000, inProgress), (refund.AmountMillimes, refund.InProgress));
        Assert.Equal(inProgress ? null : Now.AddHours(1), refund.At);
    }

    [Fact]
    public async Task Another_drivers_declined_started_or_unknown_payments_have_no_receipt()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var paid = await client.PayAsync((await BookAsync(client, parking, driver, "A01", 0, 10)).Id);
        var refused = await client.PayAsync((await BookAsync(client, parking, driver, "A02", 1, 10)).Id, decline: true);
        var started = (await (await client.PostAsJsonAsync(
            $"/api/payments/bookings/{(await BookAsync(client, parking, driver, "A03", 2, 10)).Id}/start", new StartPaymentRequest("fr")))
            .Content.ReadFromJsonAsync<StartPaymentResponse>())!.PaymentId;
        var other = _api.CreateUserClient((await _api.SeedDriverAsync("Autre", plates: "999TU9")).Id);

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/payments/{paid}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/payments/{refused}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/payments/{started}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/payments/{Guid.NewGuid()}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/payments/{paid}/receipt")).StatusCode);
    }

    [Fact]
    public async Task Mes_paiements_lists_only_the_drivers_payments_newest_first_with_their_states()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var first = await BookAsync(client, parking, driver, "A01", 0, 10);
        var refused = await client.PayAsync(first.Id, decline: true);
        _api.Clock.Advance(TimeSpan.FromMinutes(1));
        var paid = await client.PayAsync(first.Id);
        _api.Clock.Advance(TimeSpan.FromMinutes(1));
        var started = (await (await client.PostAsJsonAsync(
            $"/api/payments/bookings/{(await BookAsync(client, parking, driver, "A02", 1, 14)).Id}/start", new StartPaymentRequest("fr")))
            .Content.ReadFromJsonAsync<StartPaymentResponse>())!.PaymentId;
        await SetRefundAsync(paid, RefundState.Refunded);
        var other = _api.CreateUserClient((await _api.SeedDriverAsync("Autre", plates: "999TU9")).Id);

        var mine = (await client.GetFromJsonAsync<MyPaymentDto[]>("/api/payments/mine"))!;

        Assert.Equal([started, paid, refused], mine.Select(p => p.Id));
        Assert.Equal(
            [(PaymentState.Started, RefundDisplay.None), (PaymentState.Succeeded, RefundDisplay.Refunded), (PaymentState.Declined, RefundDisplay.None)],
            mine.Select(p => (p.State, p.Refund)));
        Assert.All(mine, p => Assert.Equal(("Parking Lac 1", 4000), (p.ParkingName, p.AmountMillimes)));
        Assert.Null(mine[0].SettledAt);
        Assert.NotNull(mine[1].SettledAt);
        Assert.Equal(first.Id, mine[1].BookingId);
        Assert.Empty((await other.GetFromJsonAsync<MyPaymentDto[]>("/api/payments/mine"))!);
    }

    [Fact]
    public async Task The_booking_shows_its_payment_reference_and_refund()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await BookAsync(client, parking, driver, "A01", 0, 10);
        Assert.Equal(PaymentDisplayState.None, (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!.Payment);

        var paymentId = await client.PayAsync(booking.Id);
        var reference = (await client.GetFromJsonAsync<ReceiptDto>($"/api/payments/{paymentId}/receipt"))!.Reference;
        var paid = (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!;
        Assert.Equal((PaymentDisplayState.Paid, reference), (paid.Payment, paid.PaymentReference));

        await SetRefundAsync(paymentId, RefundState.Requested);
        Assert.Equal(PaymentDisplayState.RefundInProgress, (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!.Payment);
        await SetRefundAsync(paymentId, RefundState.Refunded);
        Assert.Equal(PaymentDisplayState.Refunded, (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!.Payment);
    }
}
