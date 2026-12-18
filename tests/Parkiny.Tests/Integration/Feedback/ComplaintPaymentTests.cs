using System.Net;
using Parkiny.Api.Modules.Bookings.Data;
using System.Net.Http.Json;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// The payment line of a Payment complaint (006 T032, FR-014, decision D5): read-only through <see cref="IBookingPayments"/>; the
/// state is Paid, RefundInProgress, Refunded or Unpaid, Unavailable when the port fails (the complaint still opens), no line for
/// other categories, and a spy proves no refund or payment call is ever made. Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ComplaintPaymentTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private ParkinyApiFactory _api;

    public ComplaintPaymentTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = Create(null);
    }

    public void Dispose() => _api.Dispose();

    private ParkinyApiFactory Create(Func<IServiceProvider, IBookingPayments>? payments)
    {
        var api = new ParkinyApiFactory(_sql) { BookingPayments = payments };
        api.Clock.Set(BookingTestData.Now);
        return api;
    }

    /// <summary>A payments port that answers a fixed state (or throws) and records every call, to prove nothing is changed.</summary>
    private sealed class SpyPayments(PaymentDisplayState? state, bool fail = false) : IBookingPayments
    {
        public List<string> Calls { get; } = [];

        public Task<IReadOnlyDictionary<Guid, BookingPaymentInfo>> GetAsync(IReadOnlyCollection<Guid> bookingIds, CancellationToken ct = default)
        {
            Calls.Add("Get");
            if (fail)
            {
                throw new InvalidOperationException("M3 is down");
            }

            IReadOnlyDictionary<Guid, BookingPaymentInfo> result = state is { } s
                ? bookingIds.ToDictionary(id => id, _ => new BookingPaymentInfo(12_500, "PAY-1", s))
                : new Dictionary<Guid, BookingPaymentInfo>();
            return Task.FromResult(result);
        }

        public Task<RefundOutcome> OnCancelledAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default)
        {
            Calls.Add("OnCancelled");
            return Task.FromResult(RefundOutcome.None);
        }

        public Task<RefundOutcome> PreviewCancelAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default)
        {
            Calls.Add("PreviewCancel");
            return Task.FromResult(RefundOutcome.None);
        }
    }

    private async Task<(FeedbackActors Actors, Booking Booking)> ArrangeAsync(ParkinyApiFactory api)
    {
        await _sql.ResetAsync();
        var actors = await api.SeedActorsAsync();
        var parking = await api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        return (actors, bookings[BookingStatus.Ended]);
    }

    private static async Task<HttpResponseMessage> FileAsync(ParkinyApiFactory api, FeedbackActors actors, Booking booking, ComplaintCategory category) =>
        await api.CreateUserClient(actors.Driver.Id).PostAsJsonAsync(
            $"/api/feedback/driver/bookings/{booking.Id}/complaints", new ComplaintRequest(category, "Je conteste ce paiement."));

    [Theory]
    [InlineData(PaymentDisplayState.Paid, ComplaintPaymentState.Paid)]
    [InlineData(PaymentDisplayState.RefundInProgress, ComplaintPaymentState.RefundInProgress)]
    [InlineData(PaymentDisplayState.Refunded, ComplaintPaymentState.Refunded)]
    [InlineData(PaymentDisplayState.None, ComplaintPaymentState.Unpaid)]
    public async Task The_payment_line_shows_the_state_M3_reports(PaymentDisplayState reported, ComplaintPaymentState expected)
    {
        _api.Dispose();
        _api = Create(_ => new SpyPayments(reported));
        var (actors, booking) = await ArrangeAsync(_api);

        var response = await FileAsync(_api, actors, booking, ComplaintCategory.Payment);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<ComplaintDto>())!;
        Assert.Equal(expected, dto.Payment!.State);
        Assert.Equal(12_500, dto.Payment.AmountMillimes);

        // The detail of every role carries the same line.
        var owner = (await _api.CreateUserClient(actors.Owner).GetFromJsonAsync<ComplaintDto>($"/api/feedback/owner/complaints/{dto.Id}"))!;
        var admin = (await _api.CreateUserClient(actors.Admin).GetFromJsonAsync<ComplaintDto>($"/api/feedback/admin/complaints/{dto.Id}"))!;
        Assert.Equal((expected, expected), (owner.Payment!.State, admin.Payment!.State));
    }

    [Fact]
    public async Task A_booking_absent_from_M3_is_unpaid()
    {
        _api.Dispose();
        _api = Create(_ => new SpyPayments(null));
        var (actors, booking) = await ArrangeAsync(_api);

        var dto = (await (await FileAsync(_api, actors, booking, ComplaintCategory.Payment)).Content.ReadFromJsonAsync<ComplaintDto>())!;

        Assert.Equal((ComplaintPaymentState.Unpaid, (int?)null), (dto.Payment!.State, dto.Payment.AmountMillimes));
    }

    [Fact]
    public async Task When_the_port_fails_the_line_is_unavailable_and_the_complaint_still_opens_and_reads()
    {
        _api.Dispose();
        _api = Create(_ => new SpyPayments(null, fail: true));
        var (actors, booking) = await ArrangeAsync(_api);

        var response = await FileAsync(_api, actors, booking, ComplaintCategory.Payment);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<ComplaintDto>())!;
        Assert.Equal(ComplaintPaymentState.Unavailable, dto.Payment!.State);
        var read = await _api.CreateUserClient(actors.Driver.Id).GetAsync($"/api/feedback/driver/complaints/{dto.Id}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Theory]
    [InlineData(ComplaintCategory.PlaceOccupied)]
    [InlineData(ComplaintCategory.WrongInfo)]
    [InlineData(ComplaintCategory.Safety)]
    [InlineData(ComplaintCategory.Other)]
    public async Task Other_categories_have_no_payment_line_and_never_ask_M3(ComplaintCategory category)
    {
        var spy = new SpyPayments(PaymentDisplayState.Paid);
        _api.Dispose();
        _api = Create(_ => spy);
        var (actors, booking) = await ArrangeAsync(_api);

        var dto = (await (await FileAsync(_api, actors, booking, category)).Content.ReadFromJsonAsync<ComplaintDto>())!;

        Assert.Null(dto.Payment);
        Assert.DoesNotContain("Get", spy.Calls);
    }

    [Fact]
    public async Task No_refund_or_payment_call_is_ever_made_from_a_complaint()
    {
        var spy = new SpyPayments(PaymentDisplayState.Paid);
        _api.Dispose();
        _api = Create(_ => spy);
        var (actors, booking) = await ArrangeAsync(_api);

        var filed = (await (await FileAsync(_api, actors, booking, ComplaintCategory.Payment)).Content.ReadFromJsonAsync<ComplaintDto>())!;
        await _api.CreateUserClient(actors.Owner).PostAsJsonAsync($"/api/feedback/owner/complaints/{filed.Id}/messages", new ComplaintMessageRequest("Remboursé"));
        await _api.CreateUserClient(actors.Admin).PostAsJsonAsync($"/api/feedback/admin/complaints/{filed.Id}/status", new SetComplaintStatusRequest(ComplaintStatus.InProgress));
        await _api.CreateUserClient(actors.Admin).PostAsJsonAsync($"/api/feedback/admin/complaints/{filed.Id}/status", new SetComplaintStatusRequest(ComplaintStatus.Resolved));
        await _api.CreateUserClient(actors.Driver.Id).GetAsync("/api/feedback/driver/complaints");

        Assert.NotEmpty(spy.Calls);
        Assert.All(spy.Calls, call => Assert.Equal("Get", call));
    }
}
