using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Locks;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Api.Modules.ParkingBuilder.Parkings;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Layouts;

/// <summary>What happened to a layout request.</summary>
public enum LayoutOutcome
{
    Done,
    Invalid,
    DuplicateCodes,
    SpacesBooked,

    /// <summary>004 FR-022a: spaces set « Hors service » have future bookings (listed in <see cref="LayoutResult.Booked"/>).</summary>
    SpacesBookedOutOfService,
    NotFound,
}

/// <summary>
/// Result of a layout request: the layout as stored, or why it was refused. <see cref="Codes"/> lists the
/// space codes of <see cref="LayoutOutcome.DuplicateCodes"/> and <see cref="LayoutOutcome.SpacesBooked"/>.
/// </summary>
public sealed record LayoutResult(
    LayoutOutcome Outcome,
    LevelLayout? Layout = null,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    IReadOnlyList<string>? Codes = null,
    IReadOnlyList<BookedSlotDto>? Booked = null);

/// <summary>
/// The layout of one level (US3; contracts/api.md "Layout of a level"; research.md B3). The builder sends
/// the whole level; the save makes the stored rows match it in one transaction, or refuses it whole.
/// Last save wins (spec edge case).
/// </summary>
public sealed class LayoutService(ParkingBuilderDbContext db, ParkingAccess access, IFutureBookings bookings)
{
    /// <summary>The level's zones, spaces that aren't removed, aisles and entrances; null when the level isn't found.</summary>
    public async Task<LevelLayout?> GetAsync(Guid parkingId, Guid levelId, CancellationToken ct = default) =>
        await access.FindLevelAsync(parkingId, levelId, ct) is null ? null : await ReadAsync(db, levelId, ct);

    /// <summary>Makes the level match <paramref name="request"/> (inserts, updates, removes), or refuses the whole save.</summary>
    public async Task<LayoutResult> SaveAsync(Guid parkingId, Guid levelId, LevelLayout request, CancellationToken ct = default)
    {
        if (await access.FindLevelAsync(parkingId, levelId, ct) is not var (parking, _))
        {
            return new LayoutResult(LayoutOutcome.NotFound);
        }

        var errors = LayoutValidation.Validate(request);
        if (errors.Count > 0)
        {
            return new LayoutResult(LayoutOutcome.Invalid, Errors: errors);
        }

        var layout = LayoutValidation.Normalize(request);
        var zones = await db.Zones.Where(z => z.LevelId == levelId).ToListAsync(ct);
        var spaces = await db.Spaces.Where(s => s.LevelId == levelId && s.RemovedAt == null).ToListAsync(ct);
        var aisles = await db.Aisles.Where(a => a.LevelId == levelId).ToListAsync(ct);
        var entrances = await db.Entrances.Where(e => e.LevelId == levelId).ToListAsync(ct);

        var foreign = await ForeignIdErrorsAsync(layout, zones, spaces, aisles, entrances, ct);
        var letters = await LetterErrorsAsync(parkingId, levelId, layout, ct);
        if (foreign.Count + letters.Count > 0)
        {
            return new LayoutResult(LayoutOutcome.Invalid, Errors: foreign.Concat(letters).ToDictionary());
        }

        var codes = layout.Spaces.Select(s => s.Code!).ToList();
        var duplicates = await db.Spaces
            .Where(s => s.ParkingId == parkingId && s.LevelId != levelId && s.RemovedAt == null && codes.Contains(s.Code))
            .Select(s => s.Code)
            .ToListAsync(ct);
        if (duplicates.Count > 0)
        {
            return new LayoutResult(LayoutOutcome.DuplicateCodes, Codes: [.. duplicates.Order(StringComparer.Ordinal)]);
        }

        var keptSpaceIds = layout.Spaces.Select(s => s.Id).ToHashSet();
        var removedSpaces = spaces.Where(s => !keptSpaceIds.Contains(s.Id)).ToList();
        var storedById = spaces.ToDictionary(s => s.Id);
        var turningOutOfService = layout.Spaces
            .Where(s => s.OutOfService && storedById.TryGetValue(s.Id, out var old) && !old.OutOfService)
            .Select(s => storedById[s.Id])
            .ToList();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (removedSpaces.Count + turningOutOfService.Count > 0)
        {
            // 004 D7: the same space locks as M2's booking, taken before the check, so a booking and this
            // save never both succeed (the check sees every booking committed before the lock).
            await SpaceLocks.AcquireAsync(db.Database, removedSpaces.Concat(turningOutOfService).Select(s => s.Id), ct);

            var booked = await bookings.BookedSpacesAsync(removedSpaces.Select(s => s.Id), ct);
            if (booked.Count > 0)
            {
                return new LayoutResult(
                    LayoutOutcome.SpacesBooked,
                    Codes: [.. removedSpaces.Where(s => booked.Contains(s.Id)).Select(s => s.Code).Order(StringComparer.Ordinal)]);
            }

            // 004 FR-022a: no « Hors service » on a space with future bookings; the list gives local times.
            var slots = await bookings.ListForSpacesAsync(turningOutOfService.Select(s => s.Id), ct);
            if (slots.Count > 0)
            {
                return new LayoutResult(
                    LayoutOutcome.SpacesBookedOutOfService,
                    Booked: [.. slots.Select(b => new BookedSlotDto(storedById[b.SpaceId].Code, TunisTime.FormatUtc(b.StartUtc), TunisTime.FormatUtc(b.EndUtc)))]);
            }
        }

        var now = DateTimeOffset.UtcNow;

        // Pass 1: removals, so a code or letter freed by this save can be reused by it (unique indexes).
        var keptZoneIds = layout.Zones.Select(z => z.Id).ToHashSet();
        var removedZoneIds = zones.Where(z => !keptZoneIds.Contains(z.Id)).Select(z => z.Id).ToList();
        if (removedZoneIds.Count > 0)
        {
            // NO ACTION key (data-model.md "Relationships"): spaces, removed ones included, leave the zone first.
            await db.Spaces
                .Where(s => s.ZoneId != null && removedZoneIds.Contains(s.ZoneId.Value))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ZoneId, (Guid?)null), ct);
            foreach (var space in spaces.Where(s => s.ZoneId is { } z && removedZoneIds.Contains(z)))
            {
                db.Entry(space).Property(s => s.ZoneId).OriginalValue = null;
                space.ZoneId = null;
            }
        }

        foreach (var space in removedSpaces)
        {
            if (parking.EverPublished)
            {
                space.RemovedAt = now; // B9: M2's bookings may still point to it
            }
            else
            {
                db.Spaces.Remove(space);
            }
        }

        var keptAisleIds = layout.Aisles.Select(a => a.Id).ToHashSet();
        db.Aisles.RemoveRange(aisles.Where(a => !keptAisleIds.Contains(a.Id)));
        var keptEntranceIds = layout.Entrances.Select(e => e.Id).ToHashSet();
        db.Entrances.RemoveRange(entrances.Where(e => !keptEntranceIds.Contains(e.Id)));
        await db.SaveChangesAsync(ct);

        await db.Zones.Where(z => removedZoneIds.Contains(z.Id)).ExecuteDeleteAsync(ct);

        // Pass 2: inserts and updates.
        UpsertZones(levelId, layout.Zones, zones);
        UpsertSpaces(parkingId, levelId, layout.Spaces, spaces);
        UpsertAisles(levelId, layout.Aisles, aisles);
        UpsertEntrances(levelId, layout.Entrances, entrances);
        parking.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new LayoutResult(LayoutOutcome.Done, await ReadAsync(db, levelId, ct));
    }

    /// <summary>A level's layout as stored; also read by <see cref="ParkingDirectory.GetLevelsAsync"/> for M2.</summary>
    internal static async Task<LevelLayout> ReadAsync(ParkingBuilderDbContext db, Guid levelId, CancellationToken ct)
    {
        var zones = await db.Zones.AsNoTracking().Where(z => z.LevelId == levelId)
            .OrderBy(z => z.Letter)
            .Select(z => new ZoneDto(z.Id, z.Letter, z.X, z.Y, z.Width, z.Length, z.Rotation, z.SpaceCount, z.Angle))
            .ToListAsync(ct);
        var spaces = await db.Spaces.AsNoTracking().Where(s => s.LevelId == levelId && s.RemovedAt == null)
            .OrderBy(s => s.Code)
            .Select(s => new SpaceDto(s.Id, s.ZoneId, s.Code, s.Type, s.OutOfService, s.X, s.Y, s.Width, s.Length, s.Rotation))
            .ToListAsync(ct);
        var aisles = await db.Aisles.AsNoTracking().Where(a => a.LevelId == levelId)
            .OrderBy(a => a.Id)
            .Select(a => new AisleDto(a.Id, a.X, a.Y, a.Width, a.Length, a.Rotation, a.Direction))
            .ToListAsync(ct);
        var entrances = await db.Entrances.AsNoTracking().Where(e => e.LevelId == levelId)
            .OrderBy(e => e.Id)
            .Select(e => new EntranceDto(e.Id, e.X, e.Y, e.Kind))
            .ToListAsync(ct);
        return new LevelLayout(zones, spaces, aisles, entrances);
    }

    /// <summary>
    /// Ids that aren't this level's and already exist elsewhere (another level or parking, or a removed
    /// space): a save can't take over another element (contracts/api.md "Refused saves").
    /// </summary>
    private async Task<Dictionary<string, string[]>> ForeignIdErrorsAsync(
        LevelLayout layout, List<Zone> zones, List<Space> spaces, List<Aisle> aisles, List<Entrance> entrances, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();

        async Task CheckAsync(string list, IReadOnlyList<Guid> requested, IEnumerable<Guid> own, Func<List<Guid>, Task<List<Guid>>> taken)
        {
            var ownIds = own.ToHashSet();
            var others = requested.Where(id => !ownIds.Contains(id)).ToList();
            if (others.Count == 0)
            {
                return;
            }

            var used = (await taken(others)).ToHashSet();
            for (var i = 0; i < requested.Count; i++)
            {
                if (used.Contains(requested[i]))
                {
                    errors[$"{list}[{i}].id"] = [LayoutValidation.IdMessage];
                }
            }
        }

        await CheckAsync("zones", [.. layout.Zones.Select(z => z.Id)], zones.Select(z => z.Id),
            ids => db.Zones.Where(z => ids.Contains(z.Id)).Select(z => z.Id).ToListAsync(ct));
        await CheckAsync("spaces", [.. layout.Spaces.Select(s => s.Id)], spaces.Select(s => s.Id),
            ids => db.Spaces.Where(s => ids.Contains(s.Id)).Select(s => s.Id).ToListAsync(ct));
        await CheckAsync("aisles", [.. layout.Aisles.Select(a => a.Id)], aisles.Select(a => a.Id),
            ids => db.Aisles.Where(a => ids.Contains(a.Id)).Select(a => a.Id).ToListAsync(ct));
        await CheckAsync("entrances", [.. layout.Entrances.Select(e => e.Id)], entrances.Select(e => e.Id),
            ids => db.Entrances.Where(e => ids.Contains(e.Id)).Select(e => e.Id).ToListAsync(ct));
        return errors;
    }

    /// <summary>Zone letters already used on another level of the parking that isn't removed (B7, D2).</summary>
    private async Task<Dictionary<string, string[]>> LetterErrorsAsync(Guid parkingId, Guid levelId, LevelLayout layout, CancellationToken ct)
    {
        var used = (await db.Zones
                .Where(z => z.LevelId != levelId && db.Levels.Any(l => l.Id == z.LevelId && l.ParkingId == parkingId && l.RemovedAt == null))
                .Select(z => z.Letter)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        var errors = new Dictionary<string, string[]>();
        for (var i = 0; i < layout.Zones.Count; i++)
        {
            if (used.Contains(layout.Zones[i].Letter!))
            {
                errors[$"zones[{i}].letter"] = [LetterUsedMessage];
            }
        }

        return errors;
    }

    public const string LetterUsedMessage = "This zone letter is already used on another level of the parking.";

    private void UpsertZones(Guid levelId, IEnumerable<ZoneDto> requested, List<Zone> stored)
    {
        var byId = stored.ToDictionary(z => z.Id);
        foreach (var dto in requested)
        {
            if (!byId.TryGetValue(dto.Id, out var zone))
            {
                zone = new Zone { Id = dto.Id, LevelId = levelId, Letter = dto.Letter! };
                db.Zones.Add(zone);
            }

            zone.Letter = dto.Letter!;
            (zone.X, zone.Y, zone.Width, zone.Length, zone.Rotation) = (dto.X, dto.Y, dto.Width, dto.Length, dto.Rotation);
            (zone.SpaceCount, zone.Angle) = (dto.SpaceCount, dto.Angle);
        }
    }

    private void UpsertSpaces(Guid parkingId, Guid levelId, IEnumerable<SpaceDto> requested, List<Space> stored)
    {
        var byId = stored.ToDictionary(s => s.Id);
        foreach (var dto in requested)
        {
            if (!byId.TryGetValue(dto.Id, out var space))
            {
                space = new Space { Id = dto.Id, ParkingId = parkingId, LevelId = levelId, Code = dto.Code! };
                db.Spaces.Add(space);
            }

            (space.Code, space.ZoneId, space.Type, space.OutOfService) = (dto.Code!, dto.ZoneId, dto.Type, dto.OutOfService);
            (space.X, space.Y, space.Width, space.Length, space.Rotation) = (dto.X, dto.Y, dto.Width, dto.Length, dto.Rotation);
        }
    }

    private void UpsertAisles(Guid levelId, IEnumerable<AisleDto> requested, List<Aisle> stored)
    {
        var byId = stored.ToDictionary(a => a.Id);
        foreach (var dto in requested)
        {
            if (!byId.TryGetValue(dto.Id, out var aisle))
            {
                aisle = new Aisle { Id = dto.Id, LevelId = levelId };
                db.Aisles.Add(aisle);
            }

            (aisle.X, aisle.Y, aisle.Width, aisle.Length, aisle.Rotation, aisle.Direction) =
                (dto.X, dto.Y, dto.Width, dto.Length, dto.Rotation, dto.Direction);
        }
    }

    private void UpsertEntrances(Guid levelId, IEnumerable<EntranceDto> requested, List<Entrance> stored)
    {
        var byId = stored.ToDictionary(e => e.Id);
        foreach (var dto in requested)
        {
            if (!byId.TryGetValue(dto.Id, out var entrance))
            {
                entrance = new Entrance { Id = dto.Id, LevelId = levelId };
                db.Entrances.Add(entrance);
            }

            (entrance.X, entrance.Y, entrance.Kind) = (dto.X, dto.Y, dto.Kind);
        }
    }
}
