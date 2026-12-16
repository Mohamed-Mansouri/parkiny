using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Locks;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Parkings;

/// <summary>What happened to a level request.</summary>
public enum LevelOutcome
{
    Done,
    Invalid,
    SpacesBooked,
    NotFound,
}

/// <summary>
/// Result of a level request: the level(s) after it, or why it was refused. <see cref="Codes"/> lists the
/// booked spaces of <see cref="LevelOutcome.SpacesBooked"/>.
/// </summary>
public sealed record LevelResult(
    LevelOutcome Outcome,
    IReadOnlyList<LevelSummary>? Levels = null,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    IReadOnlyList<string>? Codes = null);

/// <summary>
/// A parking's levels (US5, FR-006, FR-007; contracts/api.md "Levels"; data-model.md Level). Names are
/// 1–30 characters and unique in the parking, case-insensitive, among levels that aren't removed;
/// positions are 0-based with no gaps. Deleting a level is refused when M2 reports future bookings on its
/// spaces (B8); in a parking that was ever published the level and its spaces are only marked removed
/// (B9), otherwise they are deleted. Zones, aisles and entrances always go.
/// </summary>
public sealed class LevelService(ParkingBuilderDbContext db, ParkingAccess access, IFutureBookings bookings)
{
    /// <summary>Adds a level after the others (<c>POST …/levels</c>).</summary>
    public async Task<LevelResult> AddAsync(Guid parkingId, LevelNameRequest request, CancellationToken ct = default)
    {
        var parking = await access.FindParkingAsync(parkingId, ct);
        if (parking is null)
        {
            return new LevelResult(LevelOutcome.NotFound);
        }

        var levels = await LevelsAsync(parkingId, ct);
        if (NameErrors(request.Name, levels, except: null) is { } errors)
        {
            return new LevelResult(LevelOutcome.Invalid, Errors: errors);
        }

        var level = new Level { Id = Guid.NewGuid(), ParkingId = parkingId, Name = ParkingValidation.Clean(request.Name), Position = levels.Count };
        db.Levels.Add(level);
        parking.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return new LevelResult(LevelOutcome.Done, [new LevelSummary(level.Id, level.Name, level.Position, 0, 0, 0)]);
    }

    /// <summary>Renames a level (<c>PUT …/levels/{levelId}</c>).</summary>
    public async Task<LevelResult> RenameAsync(Guid parkingId, Guid levelId, LevelNameRequest request, CancellationToken ct = default)
    {
        if (await access.FindLevelAsync(parkingId, levelId, ct) is not var (parking, level))
        {
            return new LevelResult(LevelOutcome.NotFound);
        }

        var levels = await LevelsAsync(parkingId, ct);
        if (NameErrors(request.Name, levels, except: levelId) is { } errors)
        {
            return new LevelResult(LevelOutcome.Invalid, Errors: errors);
        }

        level.Name = ParkingValidation.Clean(request.Name);
        parking.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return new LevelResult(LevelOutcome.Done, (await SummariesAsync(parkingId, ct)).Where(l => l.Id == levelId).ToList());
    }

    /// <summary>Puts the levels in the given order (<c>PUT …/levels/order</c>): every level exactly once.</summary>
    public async Task<LevelResult> ReorderAsync(Guid parkingId, LevelOrderRequest request, CancellationToken ct = default)
    {
        var parking = await access.FindParkingAsync(parkingId, ct);
        if (parking is null)
        {
            return new LevelResult(LevelOutcome.NotFound);
        }

        var levels = await LevelsAsync(parkingId, ct);
        var ids = request.LevelIds ?? [];
        if (ids.Count != levels.Count || ids.Distinct().Count() != ids.Count || !levels.All(l => ids.Contains(l.Id)))
        {
            return new LevelResult(
                LevelOutcome.Invalid,
                Errors: new Dictionary<string, string[]> { [ParkingValidation.LevelIdsField] = [ParkingValidation.LevelOrderMessage] });
        }

        foreach (var level in levels)
        {
            level.Position = ids.ToList().IndexOf(level.Id);
        }

        parking.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return new LevelResult(LevelOutcome.Done, await SummariesAsync(parkingId, ct));
    }

    /// <summary>
    /// Deletes a level with its contents (<c>DELETE …/levels/{levelId}</c>); the other levels close up.
    /// Deleting the only level is allowed (contracts/api.md).
    /// </summary>
    public async Task<LevelResult> DeleteAsync(Guid parkingId, Guid levelId, CancellationToken ct = default)
    {
        if (await access.FindLevelAsync(parkingId, levelId, ct) is not var (parking, level))
        {
            return new LevelResult(LevelOutcome.NotFound);
        }

        // Not tracked: the bulk deletes below would leave tracked rows that EF then deletes a second time.
        var spaces = await db.Spaces.AsNoTracking().Where(s => s.LevelId == levelId && s.RemovedAt == null).ToListAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // 004 D7: lock the level's spaces like M2's booking does, then check, so both never succeed.
        await SpaceLocks.AcquireAsync(db.Database, spaces.Select(s => s.Id), ct);
        var booked = await bookings.BookedSpacesAsync(spaces.Select(s => s.Id), ct);
        if (booked.Count > 0)
        {
            return new LevelResult(
                LevelOutcome.SpacesBooked,
                Codes: [.. spaces.Where(s => booked.Contains(s.Id)).Select(s => s.Code).Order(StringComparer.Ordinal)]);
        }

        var now = DateTimeOffset.UtcNow;

        // NO ACTION key Space → Zone (data-model.md "Relationships"): spaces leave their zones first.
        await db.Spaces.Where(s => s.LevelId == levelId && s.ZoneId != null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ZoneId, (Guid?)null), ct);
        await db.Zones.Where(z => z.LevelId == levelId).ExecuteDeleteAsync(ct);
        await db.Aisles.Where(a => a.LevelId == levelId).ExecuteDeleteAsync(ct);
        await db.Entrances.Where(e => e.LevelId == levelId).ExecuteDeleteAsync(ct);

        // 003 data-model.md "Lifecycle": the level image goes for good, also when the level is only soft-deleted.
        await db.LevelImages.Where(i => i.LevelId == levelId).ExecuteDeleteAsync(ct);

        if (parking.EverPublished)
        {
            // B9: M2's bookings and history may still point to the level's spaces.
            await db.Spaces.Where(s => s.LevelId == levelId && s.RemovedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RemovedAt, now), ct);
            level.RemovedAt = now;
        }
        else
        {
            await db.Spaces.Where(s => s.LevelId == levelId).ExecuteDeleteAsync(ct);
            db.Levels.Remove(level);
        }

        await db.SaveChangesAsync(ct);

        var position = 0;
        foreach (var other in (await LevelsAsync(parkingId, ct)).Where(l => l.Id != levelId))
        {
            other.Position = position++;
        }

        parking.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new LevelResult(LevelOutcome.Done);
    }

    /// <summary>The parking's levels that aren't removed, tracked, in tab order.</summary>
    private Task<List<Level>> LevelsAsync(Guid parkingId, CancellationToken ct) =>
        db.Levels.Where(l => l.ParkingId == parkingId && l.RemovedAt == null).OrderBy(l => l.Position).ToListAsync(ct);

    /// <summary>Null when the name is valid and free; otherwise the <c>name</c> error.</summary>
    private static Dictionary<string, string[]>? NameErrors(string? name, IEnumerable<Level> levels, Guid? except)
    {
        if (!ParkingValidation.IsValidLevelName(name))
        {
            return new() { [ParkingValidation.NameField] = [ParkingValidation.LevelNameMessage] };
        }

        var clean = ParkingValidation.Clean(name);
        return levels.Any(l => l.Id != except && string.Equals(l.Name, clean, StringComparison.OrdinalIgnoreCase))
            ? new() { [ParkingValidation.NameField] = [ParkingValidation.LevelNameUsedMessage] }
            : null;
    }

    /// <summary>The levels with their counts (spaces that aren't removed; data-model.md "Derived values").</summary>
    private async Task<List<LevelSummary>> SummariesAsync(Guid parkingId, CancellationToken ct)
    {
        var levels = await db.Levels.AsNoTracking()
            .Where(l => l.ParkingId == parkingId && l.RemovedAt == null)
            .OrderBy(l => l.Position)
            .ToListAsync(ct);
        var ids = levels.Select(l => l.Id).ToList();
        var counts = await db.Spaces.AsNoTracking()
            .Where(s => ids.Contains(s.LevelId) && s.RemovedAt == null)
            .GroupBy(s => s.LevelId)
            .Select(g => new
            {
                g.Key,
                Spaces = g.Count(),
                Pmr = g.Count(s => s.Type == SpaceType.Pmr),
                Electric = g.Count(s => s.Type == SpaceType.Electric),
            })
            .ToDictionaryAsync(g => g.Key, ct);

        return levels
            .Select(l => counts.TryGetValue(l.Id, out var c)
                ? new LevelSummary(l.Id, l.Name, l.Position, c.Spaces, c.Pmr, c.Electric)
                : new LevelSummary(l.Id, l.Name, l.Position, 0, 0, 0))
            .ToList();
    }
}
