using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Core.Users;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews;

/// <summary>A Driver's booking as M4 needs it: the parking, the slot, and what the booking is now (research R1, D1).</summary>
public sealed record DriverBooking(
    Guid Id, Guid ParkingId, string ParkingName, DateTime StartUtc, DateTime EndUtc, BookingStatus Status);

/// <summary>
/// The one place where M4 reads other modules (006 research R1, decision D1): the Driver's booking through M2's
/// <see cref="IBookingStates"/>, the parking and its Owner through M1's <see cref="IParkingDirectory"/>, names through
/// Core's <see cref="ICoreUserService"/>, the payment state through M2's <see cref="IBookingPayments"/> (implemented by
/// M3, read-only: <c>OnCancelledAsync</c> is never called). Every « not yours » answer is the same <c>null</c>, which the
/// services turn into one <c>404 not_found</c>, so nothing tells a missing id from someone else's.
/// </summary>
public sealed class FeedbackAccess(
    IBookingStates bookings,
    IParkingDirectory parkings,
    ICoreUserService users,
    IBookingPayments payments,
    TimeProvider time)
{
    /// <summary>The Driver's booking and its display status now; null when it does not exist or is not theirs.</summary>
    public async Task<DriverBooking?> GetDriverBookingAsync(Guid driverId, Guid bookingId, CancellationToken ct = default)
    {
        var booking = await bookings.GetForPaymentAsync(driverId, bookingId, ct);
        if (booking is null || booking.DriverId != driverId)
        {
            return null;
        }

        var status = BookingRules.StatusAt(booking.State, booking.StartUtc, booking.EndUtc, time.GetUtcNow().UtcDateTime);
        return new DriverBooking(booking.Id, booking.ParkingId, booking.ParkingName, booking.StartUtc, booking.EndUtc, status);
    }

    /// <summary>A review needs an <see cref="BookingStatus.Ended"/> booking: checked in and the slot is over (FR-001).</summary>
    public static bool IsReviewable(DriverBooking booking) => booking.Status == BookingStatus.Ended;

    /// <summary>The parking, archived ones included (<c>Status</c> and <c>OwnerId</c> tell who may do what); null if unknown.</summary>
    public Task<ParkingReference?> FindParkingAsync(Guid parkingId, CancellationToken ct = default) =>
        parkings.FindAsync(parkingId, ct);

    /// <summary>The Owner's active parkings (archived ones are not listed, spec edge case P-0174).</summary>
    public Task<IReadOnlyList<ParkingReference>> GetOwnedParkingsAsync(Guid ownerId, CancellationToken ct = default) =>
        parkings.GetOwnedAsync(ownerId, ct);

    /// <summary>Live display names, one call for a page; unknown ids are absent.</summary>
    public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid> userIds, CancellationToken ct = default) =>
        users.GetDisplayNamesAsync(userIds, ct);

    /// <summary>
    /// The payment state of a booking for a <see cref="ComplaintCategory.Payment"/> complaint: absent from M3 means
    /// « Non payé »; any failure of the port is <see cref="ComplaintPaymentState.Unavailable"/> and the rest still works.
    /// </summary>
    public async Task<ComplaintPaymentDto> GetPaymentAsync(Guid bookingId, CancellationToken ct = default)
    {
        try
        {
            var found = await payments.GetAsync([bookingId], ct);
            if (!found.TryGetValue(bookingId, out var info))
            {
                return new ComplaintPaymentDto(ComplaintPaymentState.Unpaid, null);
            }

            var state = info.Payment switch
            {
                PaymentDisplayState.Paid => ComplaintPaymentState.Paid,
                PaymentDisplayState.RefundInProgress => ComplaintPaymentState.RefundInProgress,
                PaymentDisplayState.Refunded => ComplaintPaymentState.Refunded,
                _ => ComplaintPaymentState.Unpaid,
            };
            return new ComplaintPaymentDto(state, info.AmountMillimes);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return new ComplaintPaymentDto(ComplaintPaymentState.Unavailable, null);
        }
    }
}
