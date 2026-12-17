using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Data;

/// <summary>Queries on active bookings (not cancelled or expired) shared by search, availability and booking (FR-004).</summary>
public static class BookingQueries
{
    /// <summary>
    /// Active bookings: not cancelled and not expired. A pending booking is active while it is held (005
    /// FR-012, FR-017, FR-018): it takes its space, counts in the 3-booking limit and as a future booking.
    /// </summary>
    public static IQueryable<Booking> Active(this IQueryable<Booking> bookings) =>
        bookings.Where(b => b.Status != BookingState.Cancelled && b.Status != BookingState.Expired);

    /// <summary>Active bookings overlapping [startUtc, endUtc): touching ends don't overlap.</summary>
    public static IQueryable<Booking> Overlapping(this IQueryable<Booking> bookings, DateTime startUtc, DateTime endUtc) =>
        bookings.Active().Where(b => b.StartUtc < endUtc && b.EndUtc > startUtc);

    /// <summary>The spaces of these parkings taken for the slot.</summary>
    public static async Task<HashSet<Guid>> TakenSpacesAsync(
        this BookingsDbContext db, IReadOnlyCollection<Guid> parkingIds, DateTime startUtc, DateTime endUtc, CancellationToken ct)
    {
        if (parkingIds.Count == 0)
        {
            return [];
        }

        var taken = await db.Bookings.AsNoTracking()
            .Where(b => parkingIds.Contains(b.ParkingId))
            .Overlapping(startUtc, endUtc)
            .Select(b => b.SpaceId)
            .Distinct()
            .ToListAsync(ct);
        return [.. taken];
    }
}
