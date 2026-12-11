using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Contracts;

/// <summary>
/// M1's <see cref="IParkingDirectory"/> (002 T068, contracts/services.md): read-only queries on M1's own
/// tables, for every caller (no owner filter: M2 lists all published parkings).
/// </summary>
public sealed class ParkingDirectory(ParkingBuilderDbContext db) : IParkingDirectory
{
    public async Task<IReadOnlyList<PublishedParking>> GetPublishedAsync(CancellationToken ct = default)
    {
        var parkings = await db.Parkings.AsNoTracking()
            .Where(p => p.Status == ParkingStatus.Published && p.Latitude != null && p.Longitude != null)
            .Include(p => p.OpeningPeriods)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);

        return parkings
            .Select(p => new PublishedParking(
                p.Id,
                p.Name,
                p.Address,
                p.Latitude!.Value,
                p.Longitude!.Value,
                p.AlwaysOpen,
                p.OpeningPeriods.OrderBy(o => o.DayOfWeek).Select(o => new DayPeriod(o.DayOfWeek, o.Opens, o.Closes)).ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<PublishedSpace>?> GetSpacesAsync(Guid parkingId, CancellationToken ct = default)
    {
        if (!await db.Parkings.AnyAsync(p => p.Id == parkingId && p.Status == ParkingStatus.Published, ct))
        {
            return null;
        }

        return await db.Spaces.AsNoTracking()
            .Where(s => s.ParkingId == parkingId && s.RemovedAt == null)
            .Join(
                db.Levels.Where(l => l.RemovedAt == null),
                s => s.LevelId,
                l => l.Id,
                (s, l) => new { Space = s, l.Name, l.Position })
            .OrderBy(x => x.Position)
            .ThenBy(x => x.Space.Code)
            .Select(x => new PublishedSpace(x.Space.Id, x.Space.LevelId, x.Name, x.Space.Code, x.Space.Type, x.Space.OutOfService))
            .ToListAsync(ct);
    }

    public Task<ParkingReference?> FindAsync(Guid parkingId, CancellationToken ct = default) =>
        db.Parkings.AsNoTracking()
            .Where(p => p.Id == parkingId)
            .Select(p => new ParkingReference(p.Id, p.Name, p.Address, p.Status))
            .FirstOrDefaultAsync(ct);

    public Task<SpaceReference?> FindSpaceAsync(Guid spaceId, CancellationToken ct = default) =>
        db.Spaces.AsNoTracking()
            .Where(s => s.Id == spaceId)
            .Join(db.Levels, s => s.LevelId, l => l.Id, (s, l) => new { Space = s, l.Name })
            .Select(x => new SpaceReference(
                x.Space.Id, x.Space.ParkingId, x.Space.LevelId, x.Name, x.Space.Code, x.Space.Type, x.Space.RemovedAt != null))
            .FirstOrDefaultAsync(ct);
}
