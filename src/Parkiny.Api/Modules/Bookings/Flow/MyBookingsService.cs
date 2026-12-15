using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Flow;

/// <summary>What happened to a Driver's cancel request.</summary>
public enum DriverCancelOutcome
{
    Cancelled,
    NotFound,
    NotCancellable,
}

/// <summary>
/// « Mes réservations » (004 US3; FR-016, FR-017; research.md R7): a Driver's own bookings only, statuses
/// derived from the server's "now", and cancelling an upcoming booking.
/// </summary>
public sealed class MyBookingsService(BookingsDbContext db, IParkingDirectory directory, TimeProvider time)
{
    /// <summary>Past bookings shown at most (most recent first).</summary>
    public const int MaxPast = 50;

    /// <summary>Upcoming soonest first, current by start, past most recent first.</summary>
    public async Task<MyBookings> GetMineAsync(Guid driverId, CancellationToken ct = default)
    {
        var nowUtc = time.GetUtcNow().UtcDateTime;
        var active = await db.Bookings.AsNoTracking()
            .Where(b => b.DriverId == driverId && b.Status != BookingState.Cancelled && b.EndUtc > nowUtc)
            .OrderBy(b => b.StartUtc)
            .ToListAsync(ct);
        var past = await db.Bookings.AsNoTracking()
            .Where(b => b.DriverId == driverId && (b.Status == BookingState.Cancelled || b.EndUtc <= nowUtc))
            .OrderByDescending(b => b.StartUtc)
            .Take(MaxPast)
            .ToListAsync(ct);

        var dtos = await ToDtosAsync([.. active, .. past], nowUtc, ct);
        return new MyBookings(
            dtos.Where(d => BookingRules.GroupOf(d.Status) == MyBookingsGroup.Upcoming).ToList(),
            dtos.Where(d => BookingRules.GroupOf(d.Status) == MyBookingsGroup.Current).ToList(),
            dtos.Where(d => BookingRules.GroupOf(d.Status) == MyBookingsGroup.Past).ToList());
    }

    /// <summary>One of the Driver's bookings; null when it doesn't exist or is someone else's.</summary>
    public async Task<BookingDto?> GetAsync(Guid driverId, Guid bookingId, CancellationToken ct = default)
    {
        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bookingId && b.DriverId == driverId, ct);
        return booking is null ? null : (await ToDtosAsync([booking], time.GetUtcNow().UtcDateTime, ct))[0];
    }

    /// <summary>The check-in code of one of the Driver's bookings (for its QR image); null otherwise.</summary>
    public Task<string?> GetCodeAsync(Guid driverId, Guid bookingId, CancellationToken ct = default) =>
        db.Bookings.AsNoTracking()
            .Where(b => b.Id == bookingId && b.DriverId == driverId)
            .Select(b => (string?)b.Code)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Cancels an upcoming booking (FR-017). One conditional update, so a booking that started, was
    /// checked in or cancelled meanwhile is refused; the space is free again at once (FR-004).
    /// </summary>
    public async Task<(DriverCancelOutcome Outcome, BookingDto? Booking)> CancelAsync(Guid driverId, Guid bookingId, CancellationToken ct = default)
    {
        var now = time.GetUtcNow();
        var nowUtc = now.UtcDateTime;
        var changed = await db.Bookings
            .Where(b => b.Id == bookingId && b.DriverId == driverId && b.Status == BookingState.Confirmed && b.StartUtc > nowUtc)
            .ExecuteUpdateAsync(
                s => s.SetProperty(b => b.Status, BookingState.Cancelled)
                    .SetProperty(b => b.CancelledBy, CancelledBy.Driver)
                    .SetProperty(b => b.CancelledAt, now),
                ct);

        var booking = await GetAsync(driverId, bookingId, ct);
        return booking is null ? (DriverCancelOutcome.NotFound, null)
            : changed == 1 ? (DriverCancelOutcome.Cancelled, booking)
            : (DriverCancelOutcome.NotCancellable, booking);
    }

    /// <summary>Booking rows → the Driver's view, with each parking's name and address from M1 (archived included).</summary>
    public async Task<List<BookingDto>> ToDtosAsync(IReadOnlyList<Booking> bookings, DateTime nowUtc, CancellationToken ct)
    {
        var parkings = new Dictionary<Guid, BookingParking>();
        foreach (var id in bookings.Select(b => b.ParkingId).Distinct())
        {
            var reference = await directory.FindAsync(id, ct);
            parkings[id] = new BookingParking(id, reference?.Name ?? "", reference?.Address ?? "");
        }

        return bookings.Select(b => ToDto(b, parkings[b.ParkingId], nowUtc)).ToList();
    }

    public static BookingDto ToDto(Booking b, BookingParking parking, DateTime nowUtc) => new(
        b.Id,
        CheckInCode.Display(b.Code),
        parking,
        b.LevelName,
        b.SpaceCode,
        b.SpaceType,
        b.Plate,
        TunisTime.FormatUtc(b.StartUtc),
        TunisTime.FormatUtc(b.EndUtc),
        b.StartUtc,
        b.EndUtc,
        BookingRules.StatusAt(b.Status, b.StartUtc, b.EndUtc, nowUtc),
        b.CancelledBy,
        b.CancelledBy == CancelledBy.Owner ? b.CancelReason : null,
        b.CheckedInAt,
        PriceNote.SetByM3);
}
