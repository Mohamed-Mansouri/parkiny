using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Parkings;

/// <summary>What happened to a parking request.</summary>
public enum ParkingOutcome
{
    Done,
    Invalid,
    NotFound,

    /// <summary>Publishing refused: <see cref="ParkingResult.Missing"/> lists what is missing (B14).</summary>
    Incomplete,

    /// <summary>Unpublishing refused: M2 reports future bookings (FR-022, SC-009).</summary>
    HasFutureBookings,

    /// <summary>Unpublishing a draft.</summary>
    NotPublished,

    /// <summary>Deleting a published parking: unpublish first (FR-023).</summary>
    Published,
}

/// <summary>Result of a parking request: the parking's details, or why it was refused.</summary>
public sealed record ParkingResult(
    ParkingOutcome Outcome,
    ParkingDetails? Parking = null,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    IReadOnlyList<string>? Missing = null);

/// <summary>
/// A Parking Owner's parkings (US1, US2; contracts/api.md "Parkings"). Every method works on the caller's
/// own parkings that aren't archived (<see cref="ParkingAccess"/>): anything else is not found. The role is
/// checked by the endpoints' policy.
/// </summary>
public sealed class ParkingService(ParkingBuilderDbContext db, ParkingAccess access, IFutureBookings bookings)
{
    /// <summary>"Mes parkings" (FR-005): the caller's parkings that aren't archived, newest first, with counts.</summary>
    public async Task<IReadOnlyList<ParkingSummary>> ListAsync(CancellationToken ct = default)
    {
        var parkings = await access.OwnedParkings()
            .AsNoTracking()
            .OrderByDescending(p => p.CreatedAt)
            .ThenBy(p => p.Name)
            .Select(p => new { p.Id, p.Name, p.Status })
            .ToListAsync(ct);

        var ids = parkings.Select(p => p.Id).ToList();
        var counts = await CountsAsync(db.Spaces.Where(s => ids.Contains(s.ParkingId)), s => s.ParkingId, ct);

        return parkings
            .Select(p => counts.TryGetValue(p.Id, out var c)
                ? new ParkingSummary(p.Id, p.Name, p.Status, c.Spaces, c.Pmr, c.Electric)
                : new ParkingSummary(p.Id, p.Name, p.Status, 0, 0, 0))
            .ToList();
    }

    /// <summary>Creates a draft with one level (FR-001, FR-002), owned by <paramref name="ownerId"/>.</summary>
    public async Task<ParkingResult> CreateAsync(Guid ownerId, CreateParkingRequest request, CancellationToken ct = default)
    {
        var errors = ParkingValidation.Validate(request);
        if (errors.Count > 0)
        {
            return new ParkingResult(ParkingOutcome.Invalid, Errors: errors);
        }

        var now = DateTimeOffset.UtcNow;
        var parking = new Parking
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Name = "",
            Address = "",
            Status = ParkingStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now,
            Levels = [new Level { Id = Guid.NewGuid(), Name = ParkingValidation.Clean(request.FirstLevelName), Position = 0 }],
        };
        Apply(parking, request.Parking);
        db.Parkings.Add(parking);
        await db.SaveChangesAsync(ct);

        return new ParkingResult(ParkingOutcome.Done, await DetailsAsync(parking.Id, ct));
    }

    /// <summary>One of the caller's parkings, or null.</summary>
    public async Task<ParkingDetails?> GetAsync(Guid parkingId, CancellationToken ct = default) =>
        await access.OwnedParkings().AnyAsync(p => p.Id == parkingId, ct) ? await DetailsAsync(parkingId, ct) : null;

    /// <summary>Changes a parking's details; its status stays as it is (FR-003, FR-016).</summary>
    public async Task<ParkingResult> UpdateAsync(Guid parkingId, SaveParkingRequest request, CancellationToken ct = default)
    {
        var errors = ParkingValidation.Validate(request);
        if (errors.Count > 0)
        {
            return new ParkingResult(ParkingOutcome.Invalid, Errors: errors);
        }

        var parking = await access.OwnedParkings()
            .Include(p => p.OpeningPeriods)
            .FirstOrDefaultAsync(p => p.Id == parkingId, ct);
        if (parking is null)
        {
            return new ParkingResult(ParkingOutcome.NotFound);
        }

        Apply(parking, request);
        parking.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return new ParkingResult(ParkingOutcome.Done, await DetailsAsync(parking.Id, ct));
    }

    /// <summary>
    /// Publishes a draft (US6, FR-015): refused with every missing item unless <see cref="PublishCheck"/>
    /// finds nothing missing; then Published and <c>EverPublished</c> for good (data-model.md "Parking
    /// status"). An already published parking is returned unchanged (contracts/api.md).
    /// </summary>
    public async Task<ParkingResult> PublishAsync(Guid parkingId, CancellationToken ct = default)
    {
        var parking = await access.OwnedParkings()
            .Include(p => p.OpeningPeriods)
            .FirstOrDefaultAsync(p => p.Id == parkingId, ct);
        if (parking is null)
        {
            return new ParkingResult(ParkingOutcome.NotFound);
        }

        if (parking.Status == ParkingStatus.Published)
        {
            return new ParkingResult(ParkingOutcome.Done, await DetailsAsync(parking.Id, ct));
        }

        var missing = PublishCheck.Missing(ToRequest(parking), await PublishLevelsAsync(parking.Id, ct));
        if (missing.Count > 0)
        {
            return new ParkingResult(ParkingOutcome.Incomplete, Missing: missing);
        }

        parking.Status = ParkingStatus.Published;
        parking.EverPublished = true;
        parking.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return new ParkingResult(ParkingOutcome.Done, await DetailsAsync(parking.Id, ct));
    }

    /// <summary>
    /// Unpublishes a parking (US8, FR-022): back to a draft, no longer offered to M2, unless M2 reports
    /// future bookings (<see cref="IFutureBookings.HasAnyAsync"/>, B8). <c>EverPublished</c> stays set.
    /// </summary>
    public async Task<ParkingResult> UnpublishAsync(Guid parkingId, CancellationToken ct = default)
    {
        var parking = await access.OwnedParkings().FirstOrDefaultAsync(p => p.Id == parkingId, ct);
        if (parking is null)
        {
            return new ParkingResult(ParkingOutcome.NotFound);
        }

        if (parking.Status != ParkingStatus.Published)
        {
            return new ParkingResult(ParkingOutcome.NotPublished);
        }

        if (await bookings.HasAnyAsync(parking.Id, ct))
        {
            return new ParkingResult(ParkingOutcome.HasFutureBookings);
        }

        parking.Status = ParkingStatus.Draft;
        parking.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return new ParkingResult(ParkingOutcome.Done, await DetailsAsync(parking.Id, ct));
    }

    /// <summary>
    /// Deletes a draft (US8, FR-023; data-model.md "Parking status"). A draft that was never published is
    /// removed for good with everything in it; one that was ever published is archived instead (kept for
    /// M2/M3, invisible to its Owner). A published parking is refused: unpublish first.
    /// </summary>
    public async Task<ParkingOutcome> DeleteAsync(Guid parkingId, CancellationToken ct = default)
    {
        var parking = await access.OwnedParkings().FirstOrDefaultAsync(p => p.Id == parkingId, ct);
        if (parking is null)
        {
            return ParkingOutcome.NotFound;
        }

        if (parking.Status == ParkingStatus.Published)
        {
            return ParkingOutcome.Published;
        }

        if (parking.EverPublished)
        {
            parking.Status = ParkingStatus.Archived;
            parking.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return ParkingOutcome.Done;
        }

        // Spaces point to the parking without a cascade (data-model.md), so they go first; deleting the
        // parking then cascades to its opening periods, levels, zones, aisles and entrances/exits. Level
        // images (003) are removed explicitly too, in the same transaction (data-model.md "Lifecycle").
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LevelImages.Where(i => db.Levels.Any(l => l.Id == i.LevelId && l.ParkingId == parking.Id)).ExecuteDeleteAsync(ct);
        await db.Spaces.Where(s => s.ParkingId == parking.Id).ExecuteDeleteAsync(ct);
        await db.Parkings.Where(p => p.Id == parking.Id).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        return ParkingOutcome.Done;
    }

    /// <summary>The stored parking as the fields the publishing check reads.</summary>
    private static SaveParkingRequest ToRequest(Parking parking) => new(
        parking.Name,
        parking.Address,
        parking.Latitude,
        parking.Longitude,
        parking.AlwaysOpen,
        parking.OpeningPeriods
            .OrderBy(o => o.DayOfWeek)
            .Select(o => OpeningHours.ToDto(new DayPeriod(o.DayOfWeek, o.Opens, o.Closes)))
            .ToList());

    /// <summary>Every level of the parking (removed ones flagged) with its spaces and entrance kinds.</summary>
    private async Task<List<PublishLevel>> PublishLevelsAsync(Guid parkingId, CancellationToken ct)
    {
        var levels = await db.Levels.AsNoTracking()
            .Where(l => l.ParkingId == parkingId)
            .Select(l => new { l.Id, Removed = l.RemovedAt != null })
            .ToListAsync(ct);
        var ids = levels.Select(l => l.Id).ToList();
        var spaces = await db.Spaces.AsNoTracking()
            .Where(s => ids.Contains(s.LevelId))
            .Select(s => new { s.LevelId, s.OutOfService, Removed = s.RemovedAt != null })
            .ToListAsync(ct);
        var entrances = await db.Entrances.AsNoTracking()
            .Where(e => ids.Contains(e.LevelId))
            .Select(e => new { e.LevelId, e.Kind })
            .ToListAsync(ct);

        return levels
            .Select(l => new PublishLevel(
                l.Removed,
                spaces.Where(s => s.LevelId == l.Id).Select(s => new PublishSpace(s.OutOfService, s.Removed)).ToList(),
                entrances.Where(e => e.LevelId == l.Id).Select(e => e.Kind).ToList()))
            .ToList();
    }

    /// <summary>
    /// Copies a valid request onto the parking. Opening periods are updated day by day (a day keeps its row
    /// when it stays open); they are kept even when "open 24/7" is on, so turning it off restores them
    /// (data-model.md OpeningPeriod).
    /// </summary>
    private static void Apply(Parking parking, SaveParkingRequest request)
    {
        parking.Name = ParkingValidation.Clean(request.Name);
        parking.Address = ParkingValidation.Clean(request.Address);
        parking.Latitude = request.Latitude is { } lat ? Math.Round(lat, 6) : null;
        parking.Longitude = request.Longitude is { } lng ? Math.Round(lng, 6) : null;
        parking.AlwaysOpen = request.AlwaysOpen;

        OpeningHours.TryParse(request.Periods, out var periods);
        parking.OpeningPeriods.RemoveAll(row => periods.All(p => p.Day != row.DayOfWeek));
        foreach (var period in periods)
        {
            var row = parking.OpeningPeriods.FirstOrDefault(r => r.DayOfWeek == period.Day);
            if (row is null)
            {
                row = new OpeningPeriod { ParkingId = parking.Id, DayOfWeek = (byte)period.Day };
                parking.OpeningPeriods.Add(row);
            }

            row.Opens = period.Opens;
            row.Closes = period.Closes;
        }
    }

    /// <summary>The details of a parking the caller may see (contracts/api.md <c>ParkingDetails</c>).</summary>
    private async Task<ParkingDetails> DetailsAsync(Guid parkingId, CancellationToken ct)
    {
        var parking = await db.Parkings.AsNoTracking()
            .Include(p => p.OpeningPeriods)
            .SingleAsync(p => p.Id == parkingId, ct);

        var levels = await db.Levels.AsNoTracking()
            .Where(l => l.ParkingId == parkingId && l.RemovedAt == null)
            .OrderBy(l => l.Position)
            .ToListAsync(ct);
        var levelIds = levels.Select(l => l.Id).ToList();

        var spaces = db.Spaces.Where(s => s.ParkingId == parkingId && levelIds.Contains(s.LevelId));
        var counts = await CountsAsync(spaces, s => s.LevelId, ct);
        var codes = await spaces.Where(s => s.RemovedAt == null).OrderBy(s => s.Code).Select(s => s.Code).ToListAsync(ct);
        var letters = await db.Zones.Where(z => levelIds.Contains(z.LevelId)).Select(z => z.Letter).Distinct().ToListAsync(ct);

        return new ParkingDetails(
            parking.Id,
            parking.Name,
            parking.Address,
            parking.Latitude,
            parking.Longitude,
            parking.AlwaysOpen,
            parking.OpeningPeriods
                .OrderBy(o => o.DayOfWeek)
                .Select(o => OpeningHours.ToDto(new DayPeriod(o.DayOfWeek, o.Opens, o.Closes)))
                .ToList(),
            parking.Status,
            parking.EverPublished,
            levels
                .Select(l => counts.TryGetValue(l.Id, out var c)
                    ? new LevelSummary(l.Id, l.Name, l.Position, c.Spaces, c.Pmr, c.Electric)
                    : new LevelSummary(l.Id, l.Name, l.Position, 0, 0, 0))
                .ToList(),
            codes,
            letters.Order(StringComparer.Ordinal).ToList());
    }

    private sealed record Counts(int Spaces, int Pmr, int Electric);

    /// <summary>
    /// Counts of spaces that aren't removed, by a key (parking or level): total, PMR and electric.
    /// Out-of-service spaces are counted (spec assumption; data-model.md "Derived values").
    /// </summary>
    private static async Task<Dictionary<Guid, Counts>> CountsAsync(
        IQueryable<Space> spaces, System.Linq.Expressions.Expression<Func<Space, Guid>> key, CancellationToken ct)
    {
        var rows = await spaces
            .Where(s => s.RemovedAt == null)
            .GroupBy(key)
            .Select(g => new
            {
                g.Key,
                Spaces = g.Count(),
                Pmr = g.Count(s => s.Type == SpaceType.Pmr),
                Electric = g.Count(s => s.Type == SpaceType.Electric),
            })
            .ToListAsync(ct);

        return rows.ToDictionary(r => r.Key, r => new Counts(r.Spaces, r.Pmr, r.Electric));
    }
}
