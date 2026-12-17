using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Core.Users;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Owner;

/// <summary>What an Owner cancel did.</summary>
public enum OwnerCancelOutcome
{
    Cancelled,
    InvalidReason,
    NotCancellable,
    NotFound,
}

/// <summary>
/// The Owner's day view and cancel (004 US5, FR-021, FR-021a): the bookings of the Owner's non-archived
/// parkings overlapping a Tunisia day (a 23:00–01:30 booking is on both days), every status, grouped by
/// parking (by name) and start time; Driver names only, never email or phone. An upcoming booking can be
/// cancelled with a reason of 1–200 characters; the Driver then sees « Annulée par le propriétaire ».
/// </summary>
public sealed class OwnerBookingService(
    BookingsDbContext db, IParkingDirectory directory, ICoreUserService users, Contracts.IBookingPayments payments, TimeProvider time)
{
    public async Task<IReadOnlyList<OwnerDayParking>> GetDayAsync(Guid ownerId, DateOnly day, Guid? parkingId, CancellationToken ct = default)
    {
        var owned = (await directory.GetOwnedAsync(ownerId, ct))
            .Where(p => parkingId is null || p.Id == parkingId)
            .ToList();
        if (owned.Count == 0)
        {
            return [];
        }

        var ids = owned.Select(p => p.Id).ToList();
        var (fromUtc, toUtc) = TunisTime.DayToUtc(day);
        var bookings = await db.Bookings.AsNoTracking()
            .Where(b => ids.Contains(b.ParkingId) && b.StartUtc < toUtc && b.EndUtc > fromUtc)
            .OrderBy(b => b.StartUtc).ThenBy(b => b.SpaceCode)
            .ToListAsync(ct);
        var names = await users.GetDisplayNamesAsync(bookings.Select(b => b.DriverId), ct);
        var nowUtc = time.GetUtcNow().UtcDateTime;

        return owned
            .Select(p => new OwnerDayParking(
                new BookingParking(p.Id, p.Name, p.Address),
                bookings.Where(b => b.ParkingId == p.Id).Select(b => OwnerBookings.ToDto(b, names.GetValueOrDefault(b.DriverId, ""), nowUtc)).ToList()))
            .Where(g => g.Bookings.Count > 0)
            .ToList();
    }

    /// <summary>Cancels an upcoming booking of the Owner's parking, with the trimmed reason (one conditional update).</summary>
    public async Task<(OwnerCancelOutcome Outcome, OwnerBookingDto? Booking)> CancelAsync(
        Guid ownerId, Guid bookingId, string? reason, CancellationToken ct = default)
    {
        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null || (await directory.FindAsync(booking.ParkingId, ct))?.OwnerId != ownerId)
        {
            return (OwnerCancelOutcome.NotFound, null);
        }

        var text = reason?.Trim() ?? "";
        if (text.Length is 0 or > Booking.CancelReasonMaxLength)
        {
            return (OwnerCancelOutcome.InvalidReason, null);
        }

        var now = time.GetUtcNow();
        var nowUtc = now.UtcDateTime;
        var changed = await db.Bookings
            .Where(b => b.Id == bookingId && ((b.Status == BookingState.Confirmed && b.StartUtc > nowUtc) || b.Status == BookingState.Pending))
            .ExecuteUpdateAsync(
                s => s.SetProperty(b => b.Status, BookingState.Cancelled)
                    .SetProperty(b => b.CancelledBy, CancelledBy.Owner)
                    .SetProperty(b => b.CancelReason, text)
                    .SetProperty(b => b.CancelledAt, now),
                ct);

        var refund = changed == 1
            ? await payments.OnCancelledAsync(bookingId, CancelledBy.Owner, booking.StartUtc, ct) // always in full (FR-031)
            : Parkiny.Shared.Payments.RefundOutcome.None;
        var after = await db.Bookings.AsNoTracking().FirstAsync(b => b.Id == bookingId, ct);
        var names = await users.GetDisplayNamesAsync([after.DriverId], ct);
        var dto = OwnerBookings.ToDto(after, names.GetValueOrDefault(after.DriverId, ""), nowUtc) with { Refund = changed == 1 ? refund : null };
        return (changed == 1 ? OwnerCancelOutcome.Cancelled : OwnerCancelOutcome.NotCancellable, dto);
    }
}
