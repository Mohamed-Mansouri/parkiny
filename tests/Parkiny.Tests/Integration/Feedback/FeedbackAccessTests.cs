using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Core.Users;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Reviews;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// <see cref="FeedbackAccess"/> (006 T007, decision D1): the Driver's booking and its display status for each of the eight
/// states (only <c>Ended</c> is reviewable), every « not yours » answer is the same null, and the payment state is
/// read without ever touching a refund.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class FeedbackAccessTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public FeedbackAccessTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private async Task<T> WithAccessAsync<T>(Func<FeedbackAccess, Task<T>> action, IBookingPayments? payments = null)
    {
        await using var scope = _api.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var access = new FeedbackAccess(
            sp.GetRequiredService<IBookingStates>(),
            sp.GetRequiredService<IParkingDirectory>(),
            sp.GetRequiredService<ICoreUserService>(),
            payments ?? sp.GetRequiredService<IBookingPayments>(),
            sp.GetRequiredService<TimeProvider>());
        return await action(access);
    }

    [Fact]
    public async Task Every_one_of_the_eight_statuses_is_read_and_only_Ended_is_reviewable()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);

        Assert.Equal(8, bookings.Count);
        Assert.Equal(FeedbackTestData.EveryStatus.Order(), bookings.Keys.Order());
        foreach (var (status, booking) in bookings)
        {
            var found = await WithAccessAsync(a => a.GetDriverBookingAsync(actors.Driver.Id, booking.Id));

            Assert.NotNull(found);
            Assert.Equal(status, found.Status);
            Assert.Equal(parking.Id, found.ParkingId);
            Assert.Equal(booking.StartUtc, found.StartUtc);
            Assert.Equal(booking.EndUtc, found.EndUtc);
            Assert.Equal(status == BookingStatus.Ended, FeedbackAccess.IsReviewable(found));
        }
    }

    [Fact]
    public async Task Another_drivers_booking_and_an_unknown_id_give_the_same_null()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        var mine = bookings[BookingStatus.Ended];

        Assert.Null(await WithAccessAsync(a => a.GetDriverBookingAsync(actors.OtherDriver.Id, mine.Id)));
        Assert.Null(await WithAccessAsync(a => a.GetDriverBookingAsync(actors.Driver.Id, Guid.NewGuid())));
        Assert.Null(await WithAccessAsync(a => a.GetDriverBookingAsync(actors.Owner, mine.Id)));
    }

    [Fact]
    public async Task The_parking_names_and_owner_come_from_M1_archived_parkings_included()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var published = await _api.SeedBookingParkingAsync(actors.Owner, name: "Parking Publié");
        var archived = await _api.SeedBookingParkingAsync(actors.Owner, Parkiny.Shared.ParkingBuilder.ParkingStatus.Archived, "Parking Archivé");

        var found = await WithAccessAsync(a => a.FindParkingAsync(archived.Id));
        Assert.NotNull(found);
        Assert.Equal(actors.Owner, found.OwnerId);
        Assert.Equal(Parkiny.Shared.ParkingBuilder.ParkingStatus.Archived, found.Status);
        Assert.Null(await WithAccessAsync(a => a.FindParkingAsync(Guid.NewGuid())));

        // The Owner's list is the active parkings only.
        var owned = await WithAccessAsync(a => a.GetOwnedParkingsAsync(actors.Owner));
        Assert.Equal([published.Id], owned.Select(p => p.Id));
    }

    [Fact]
    public async Task Names_are_read_live_in_one_call_and_unknown_ids_are_absent()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var unknown = Guid.NewGuid();

        var names = await WithAccessAsync(a => a.GetNamesAsync([actors.Driver.Id, actors.OtherDriver.Id, unknown]));

        Assert.Equal("Sami Ben Ali", names[actors.Driver.Id]);
        Assert.Equal("Leila Trabelsi", names[actors.OtherDriver.Id]);
        Assert.DoesNotContain(unknown, names.Keys);
    }

    [Fact]
    public async Task A_booking_without_a_charge_is_unpaid()
    {
        await _sql.ResetAsync();
        var payment = await WithAccessAsync(a => a.GetPaymentAsync(Guid.NewGuid()));

        Assert.Equal(new ComplaintPaymentDto(ComplaintPaymentState.Unpaid, null), payment);
    }

    [Theory]
    [InlineData(PaymentDisplayState.Paid, ComplaintPaymentState.Paid)]
    [InlineData(PaymentDisplayState.RefundInProgress, ComplaintPaymentState.RefundInProgress)]
    [InlineData(PaymentDisplayState.Refunded, ComplaintPaymentState.Refunded)]
    [InlineData(PaymentDisplayState.None, ComplaintPaymentState.Unpaid)]
    public async Task M3s_payment_state_is_mapped_with_its_amount_and_nothing_is_changed(PaymentDisplayState shown, ComplaintPaymentState expected)
    {
        var bookingId = Guid.NewGuid();
        var spy = new SpyPayments(new Dictionary<Guid, BookingPaymentInfo> { [bookingId] = new(12500, "PAY-1", shown) });

        var payment = await WithAccessAsync(a => a.GetPaymentAsync(bookingId), spy);

        Assert.Equal(new ComplaintPaymentDto(expected, 12500), payment);
        Assert.Equal(1, spy.Reads);
        Assert.Equal(0, spy.Changes); // read-only: no cancellation hook, no refund
    }

    [Fact]
    public async Task A_failing_payment_port_gives_Unavailable_instead_of_an_error()
    {
        var spy = new SpyPayments(null) { Throw = true };

        var payment = await WithAccessAsync(a => a.GetPaymentAsync(Guid.NewGuid()), spy);

        Assert.Equal(new ComplaintPaymentDto(ComplaintPaymentState.Unavailable, null), payment);
        Assert.Equal(0, spy.Changes);
    }

    /// <summary>A scripted <see cref="IBookingPayments"/> that counts reads and any call that could change a payment.</summary>
    private sealed class SpyPayments(IReadOnlyDictionary<Guid, BookingPaymentInfo>? facts) : IBookingPayments
    {
        public bool Throw { get; init; }

        public int Reads { get; private set; }

        public int Changes { get; private set; }

        public Task<IReadOnlyDictionary<Guid, BookingPaymentInfo>> GetAsync(IReadOnlyCollection<Guid> bookingIds, CancellationToken ct = default)
        {
            Reads++;
            if (Throw)
            {
                throw new InvalidOperationException("M3 is down");
            }

            var answer = (facts ?? new Dictionary<Guid, BookingPaymentInfo>())
                .Where(f => bookingIds.Contains(f.Key))
                .ToDictionary(f => f.Key, f => f.Value);
            return Task.FromResult<IReadOnlyDictionary<Guid, BookingPaymentInfo>>(answer);
        }

        public Task<RefundOutcome> OnCancelledAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default)
        {
            Changes++;
            return Task.FromResult(RefundOutcome.None);
        }

        public Task<RefundOutcome> PreviewCancelAsync(Guid bookingId, CancelledBy by, DateTime startUtc, CancellationToken ct = default)
        {
            Changes++;
            return Task.FromResult(RefundOutcome.None);
        }
    }
}
