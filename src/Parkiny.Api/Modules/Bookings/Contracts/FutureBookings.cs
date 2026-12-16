using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;

namespace Parkiny.Api.Modules.Bookings.Contracts;

/// <summary>
/// M2's answer to M1's <see cref="IFutureBookings"/> port (004 US6, FR-022, FR-022a; contracts/services.md):
/// a future booking is an active one (not cancelled) whose end is after now, so a current booking counts
/// and a no-show or ended booking doesn't. Registered with <c>services.Replace</c> in
/// <see cref="BookingsModule"/>, so M1's <see cref="NoFutureBookings"/> is no longer used.
/// </summary>
public sealed class FutureBookings(BookingsDbContext db, TimeProvider time) : IFutureBookings
{
    public async Task<IReadOnlySet<Guid>> BookedSpacesAsync(IEnumerable<Guid> spaceIds, CancellationToken ct = default)
    {
        var ids = spaceIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var booked = await Future().Where(b => ids.Contains(b.SpaceId)).Select(b => b.SpaceId).Distinct().ToListAsync(ct);
        return booked.ToHashSet();
    }

    public Task<bool> HasAnyAsync(Guid parkingId, CancellationToken ct = default) =>
        Future().AnyAsync(b => b.ParkingId == parkingId, ct);

    public async Task<IReadOnlyList<FutureBookingSlot>> ListForSpacesAsync(IEnumerable<Guid> spaceIds, CancellationToken ct = default)
    {
        var ids = spaceIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        return await Future()
            .Where(b => ids.Contains(b.SpaceId))
            .OrderBy(b => b.StartUtc)
            .Select(b => new FutureBookingSlot(b.SpaceId, b.StartUtc, b.EndUtc))
            .ToListAsync(ct);
    }

    private IQueryable<Booking> Future()
    {
        var nowUtc = time.GetUtcNow().UtcDateTime;
        return db.Bookings.AsNoTracking().Active().Where(b => b.EndUtc > nowUtc);
    }
}
