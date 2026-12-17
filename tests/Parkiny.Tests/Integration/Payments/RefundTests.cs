using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 005 US5 refunds on cancellation (T047; FR-030–FR-033a): the four rules end to end (Driver early, Driver late,
/// Owner, never for a no-show), the refund seen on the booking, the receipt and the list, a refund taken once only,
/// the preview agreeing with the outcome, a failing gateway keeping « Remboursement en cours » until the failed
/// list shows it after 24 hours. Now is Monday 14 December 2026, 12:00 in Tunis; the booking starts the next day
/// at 10:00 (22 hours later).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class RefundTests : IDisposable
{
    private static readonly DateTimeOffset BookingStart = Now.AddHours(22);

    private readonly SqlServerFixture _sql;
    private ParkinyApiFactory _api;

    public RefundTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private sealed record Arranged(TestParking Parking, Guid OwnerId, SeededDriver Driver, HttpClient Client, BookingDto Booking, Guid PaymentId);

    private async Task<Arranged> PaidBookingAsync(bool pay = true)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        var driver = await _api.SeedDriverAsync("Salma Ben Ali", plates: ["111TU1"]);
        var client = _api.CreateUserClient(driver.Id);
        var created = await client.PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0]));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var booking = (await created.Content.ReadFromJsonAsync<BookingDto>())!;
        var paymentId = pay ? await client.PayAsync(booking.Id) : Guid.Empty;
        return new Arranged(parking, owner, driver, client, booking, paymentId);
    }

    private async Task<Payment> PaymentAsync(Guid paymentId)
    {
        await using var db = _sql.CreatePaymentsDbContext();
        return await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId);
    }

    private static async Task<CancelPreviewDto> PreviewAsync(Arranged a)
    {
        var response = await a.Client.GetAsync($"/api/bookings/{a.Booking.Id}/cancel-preview");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CancelPreviewDto>())!;
    }

    private static async Task<BookingDto> DriverCancelAsync(Arranged a)
    {
        var response = await a.Client.PostAsync($"/api/bookings/{a.Booking.Id}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BookingDto>())!;
    }

    [Fact]
    public async Task A_driver_cancelling_early_is_refunded_in_full_and_sees_it_everywhere()
    {
        var a = await PaidBookingAsync();

        Assert.Equal(RefundOutcome.Full, (await PreviewAsync(a)).Refund);
        var cancelled = await DriverCancelAsync(a);

        Assert.Equal(RefundOutcome.Full, cancelled.Refund);
        var payment = await PaymentAsync(a.PaymentId);
        Assert.Equal((RefundState.Refunded, RefundReason.Driver), (payment.RefundState, payment.RefundReason));
        Assert.Equal(PaymentDisplayState.Refunded, (await a.Client.GetFromJsonAsync<BookingDto>($"/api/bookings/{a.Booking.Id}"))!.Payment);

        var receipt = (await a.Client.GetFromJsonAsync<ReceiptDto>($"/api/payments/{a.PaymentId}/receipt"))!;
        Assert.Equal((4000, false), (receipt.Refund!.AmountMillimes, receipt.Refund.InProgress));
        var list = (await a.Client.GetFromJsonAsync<List<MyPaymentDto>>("/api/payments/mine"))!;
        Assert.Contains(list, p => p.Id == a.PaymentId && p.Refund == RefundDisplay.Refunded);
    }

    [Theory]
    [InlineData(121, RefundOutcome.Full)]
    [InlineData(120, RefundOutcome.None)]
    [InlineData(60, RefundOutcome.None)]
    public async Task The_preview_matches_what_cancelling_then_does(int minutesBeforeStart, RefundOutcome expected)
    {
        var a = await PaidBookingAsync();
        _api.Clock.Set(BookingStart.AddMinutes(-minutesBeforeStart));

        var preview = await PreviewAsync(a);
        var cancelled = await DriverCancelAsync(a);

        Assert.Equal(expected, preview.Refund);
        Assert.Equal(expected, cancelled.Refund);
        var payment = await PaymentAsync(a.PaymentId);
        Assert.Equal(expected == RefundOutcome.Full ? RefundState.Refunded : RefundState.None, payment.RefundState);
    }

    [Fact]
    public async Task A_late_driver_cancellation_frees_the_space_but_keeps_the_payment()
    {
        var a = await PaidBookingAsync();
        _api.Clock.Set(BookingStart.AddHours(-1));

        var cancelled = await DriverCancelAsync(a);

        Assert.Equal(BookingStatus.Cancelled, cancelled.Status);
        Assert.Equal(RefundOutcome.None, cancelled.Refund);
        var payment = await PaymentAsync(a.PaymentId);
        Assert.Equal((PaymentState.Succeeded, RefundState.None), (payment.State, payment.RefundState));
        Assert.Null((await a.Client.GetFromJsonAsync<ReceiptDto>($"/api/payments/{a.PaymentId}/receipt"))!.Refund);
    }

    [Theory]
    [InlineData(22 * 60)]
    [InlineData(30)]
    public async Task An_owner_cancellation_is_always_refunded_in_full(int minutesBeforeStart)
    {
        var a = await PaidBookingAsync();
        _api.Clock.Set(BookingStart.AddMinutes(-minutesBeforeStart));

        var response = await _api.CreateUserClient(a.OwnerId)
            .PostAsJsonAsync($"/api/bookings/owner/{a.Booking.Id}/cancel", new OwnerCancelRequest("Barrière en panne"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(RefundOutcome.Full, (await response.Content.ReadFromJsonAsync<OwnerBookingDto>())!.Refund);
        var payment = await PaymentAsync(a.PaymentId);
        Assert.Equal((RefundState.Refunded, RefundReason.Owner), (payment.RefundState, payment.RefundReason));
    }

    [Fact]
    public async Task A_booking_never_paid_has_nothing_to_refund()
    {
        var a = await PaidBookingAsync(pay: false);

        Assert.Equal(RefundOutcome.None, (await PreviewAsync(a)).Refund);
        var cancelled = await DriverCancelAsync(a);

        Assert.Equal(RefundOutcome.None, cancelled.Refund);
        await using var db = _sql.CreatePaymentsDbContext();
        Assert.False(await db.Payments.AnyAsync(p => p.BookingId == a.Booking.Id && p.RefundState != RefundState.None));
    }

    [Fact]
    public async Task A_payment_is_refunded_once_only()
    {
        var a = await PaidBookingAsync();
        await DriverCancelAsync(a);
        var first = await PaymentAsync(a.PaymentId);

        var again = await a.Client.PostAsync($"/api/bookings/{a.Booking.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var second = await PaymentAsync(a.PaymentId);
        Assert.Equal((first.RefundState, first.RefundedAt, first.RefundTries), (second.RefundState, second.RefundedAt, second.RefundTries));
    }

    [Fact]
    public async Task A_cancel_preview_of_someone_elses_or_an_unknown_booking_is_not_found()
    {
        var a = await PaidBookingAsync();
        var other = await _api.SeedDriverAsync("Karim Trabelsi");

        Assert.Equal(HttpStatusCode.NotFound, (await _api.CreateUserClient(other.Id).GetAsync($"/api/bookings/{a.Booking.Id}/cancel-preview")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.Client.GetAsync($"/api/bookings/{Guid.NewGuid()}/cancel-preview")).StatusCode);
    }

    [Fact]
    public async Task A_refund_the_gateway_refuses_stays_in_progress_then_is_listed_after_24_hours_and_still_retried()
    {
        _api.Dispose();
        _api = new ParkinyApiFactory(_sql) { FailRefunds = true };
        _api.Clock.Set(Now);
        var a = await PaidBookingAsync();
        var adminId = await _api.SeedUserAsync([Role.Administrator]);
        var admin = _api.CreateUserClient(adminId);

        var cancelled = await DriverCancelAsync(a);

        Assert.Equal(RefundOutcome.Full, cancelled.Refund);
        var payment = await PaymentAsync(a.PaymentId);
        Assert.Equal(RefundState.Requested, payment.RefundState);
        Assert.True(payment.RefundTries >= 1);
        Assert.NotNull(payment.RefundLastError);
        Assert.Equal(PaymentDisplayState.RefundInProgress, (await a.Client.GetFromJsonAsync<BookingDto>($"/api/bookings/{a.Booking.Id}"))!.Payment);
        Assert.True((await a.Client.GetFromJsonAsync<ReceiptDto>($"/api/payments/{a.PaymentId}/receipt"))!.Refund!.InProgress);

        Assert.DoesNotContain((await admin.GetFromJsonAsync<List<FailedRefundDto>>("/api/payments/admin/failed-refunds"))!, r => r.PaymentId == a.PaymentId);

        _api.Clock.Advance(TimeSpan.FromHours(25));
        await using (var scope = _api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Parkiny.Api.Modules.Payments.Checkout.PaymentsSweep>().RunOnceAsync();
        }

        var failed = (await admin.GetFromJsonAsync<List<FailedRefundDto>>("/api/payments/admin/failed-refunds"))!;
        var row = Assert.Single(failed, r => r.PaymentId == a.PaymentId);
        Assert.Equal((a.PaymentId, a.Booking.Id, "Salma Ben Ali", 4000), (row.PaymentId, row.BookingId, row.DriverName, row.AmountMillimes));
        Assert.True(row.Tries >= 2);
        Assert.False(string.IsNullOrEmpty(row.LastError));
        Assert.Matches("^PK-[A-Z2-7]{9}$", row.Reference);
    }

    [Fact]
    public async Task Only_an_administrator_reads_the_failed_refunds()
    {
        var driver = await _api.SeedDriverAsync("Salma Ben Ali");
        var owner = await _api.SeedOwnerAsync();
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        const string url = "/api/payments/admin/failed-refunds";

        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateAnonymousClient().GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(driver.Id).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(owner).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _api.CreateUserClient(admin).GetAsync(url)).StatusCode);
    }
}
