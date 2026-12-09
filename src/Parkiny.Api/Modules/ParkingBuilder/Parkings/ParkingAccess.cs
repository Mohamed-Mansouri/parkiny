using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Parkings;

/// <summary>
/// Ownership check for every M1 action (research.md B15, FR-004, FR-023). The role is already checked by
/// the endpoints' policy <c>ParkingOwner</c> (never <c>IsInRole</c>); here a parking is found only when the
/// caller owns it and it isn't archived. Anything else is "not found", so another Owner's or an archived
/// parking looks as if it did not exist.
/// </summary>
public sealed class ParkingAccess(ParkingBuilderDbContext db, ICurrentUser user)
{
    /// <summary>The caller's parkings that aren't archived (empty when there is no signed-in user).</summary>
    public IQueryable<Parking> OwnedParkings()
    {
        var ownerId = user.UserId;
        return db.Parkings.Where(p => ownerId != null && p.OwnerId == ownerId && p.Status != ParkingStatus.Archived);
    }

    /// <summary>The caller's parking (tracked), or null when it isn't theirs, is archived or doesn't exist.</summary>
    public Task<Parking?> FindParkingAsync(Guid parkingId, CancellationToken ct = default) =>
        OwnedParkings().FirstOrDefaultAsync(p => p.Id == parkingId, ct);

    /// <summary>
    /// The caller's parking and one of its levels that isn't removed (both tracked), or null when either
    /// is not found.
    /// </summary>
    public async Task<(Parking Parking, Level Level)?> FindLevelAsync(Guid parkingId, Guid levelId, CancellationToken ct = default)
    {
        var parking = await FindParkingAsync(parkingId, ct);
        if (parking is null)
        {
            return null;
        }

        var level = await db.Levels.FirstOrDefaultAsync(l => l.Id == levelId && l.ParkingId == parkingId && l.RemovedAt == null, ct);
        return level is null ? null : (parking, level);
    }

    /// <summary>The <c>404 not_found</c> problem every M1 endpoint returns for a parking or level it can't see.</summary>
    public static IResult NotFound() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
}
