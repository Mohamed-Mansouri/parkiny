using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Pricing;

/// <summary>What <see cref="RateService.SaveAsync"/> did.</summary>
public enum RatesOutcome
{
    Done,

    /// <summary>Not the caller's parking, archived or unknown: <c>404 not_found</c>.</summary>
    NotFound,

    /// <summary><c>400 validation</c> with <see cref="RatesResult.Errors"/>.</summary>
    Invalid,
}

public sealed record RatesResult(RatesOutcome Outcome, RatesDto? Rates = null, IDictionary<string, string[]>? Errors = null);

/// <summary>
/// The « Tarifs » page (005 US1, FR-001–FR-006; T013). The role is checked by the Owner group's policy
/// (never <c>IsInRole</c>); here the parking must be the caller's and not archived, read through M1's
/// <see cref="IParkingDirectory"/> (FR-004), otherwise it looks as if it did not exist. The page shows the
/// space types present in the parking (<see cref="IParkingDirectory.GetSpaceTypesAsync"/>, drafts included).
/// Saving touches only the types sent: a value is upserted, null deletes the rate. Bookings keep the price
/// stored with them (<c>BookingCharges</c>), so a change never reaches an existing booking (FR-006).
/// </summary>
public sealed class RateService(PaymentsDbContext db, IParkingDirectory parkings, ICurrentUser user, TimeProvider time)
{
    /// <summary>The parking's types with their rates, or null when the caller can't see the parking.</summary>
    public async Task<RatesDto?> GetAsync(Guid parkingId, CancellationToken ct = default)
    {
        var owned = await FindOwnedAsync(parkingId, ct);
        return owned is null ? null : await ReadAsync(owned.Value.Parking, owned.Value.Types, ct);
    }

    public async Task<RatesResult> SaveAsync(Guid parkingId, SaveRatesRequest? request, CancellationToken ct = default)
    {
        var owned = await FindOwnedAsync(parkingId, ct);
        if (owned is not { } found)
        {
            return new RatesResult(RatesOutcome.NotFound);
        }

        var errors = Validate(request, found.Types);
        if (errors.Count > 0)
        {
            return new RatesResult(RatesOutcome.Invalid, Errors: errors);
        }

        var sent = request!.Rates!;
        var types = sent.Select(r => r.Type).ToList();
        var stored = await db.Rates.Where(r => r.ParkingId == parkingId && types.Contains(r.SpaceType)).ToListAsync(ct);
        var now = time.GetUtcNow();
        foreach (var rate in sent)
        {
            var current = stored.FirstOrDefault(r => r.SpaceType == rate.Type);
            if (rate.HourlyMillimes is not { } millimes)
            {
                if (current is not null)
                {
                    db.Rates.Remove(current);
                }

                continue;
            }

            if (current is null)
            {
                db.Rates.Add(new Rate
                {
                    ParkingId = parkingId,
                    SpaceType = rate.Type,
                    HourlyMillimes = millimes,
                    UpdatedAt = now,
                    UpdatedBy = user.UserId!.Value,
                });
            }
            else if (current.HourlyMillimes != millimes)
            {
                current.HourlyMillimes = millimes;
                current.UpdatedAt = now;
                current.UpdatedBy = user.UserId!.Value;
            }
        }

        await db.SaveChangesAsync(ct);
        return new RatesResult(RatesOutcome.Done, await ReadAsync(found.Parking, found.Types, ct));
    }

    /// <summary>
    /// Field errors of a save (codes of <see cref="RateRules.Errors"/>, keys <c>rates</c> / <c>rates[i]</c>):
    /// a list is required, each rate is null or 100–100 000 millimes (FR-002), each type is present in the
    /// parking and sent once.
    /// </summary>
    public static Dictionary<string, string[]> Validate(SaveRatesRequest? request, IReadOnlySet<SpaceType> present)
    {
        var errors = new Dictionary<string, string[]>();
        if (request?.Rates is not { } rates)
        {
            errors[RateRules.RatesField] = [RateRules.Errors.Required];
            return errors;
        }

        var seen = new HashSet<SpaceType>();
        for (var i = 0; i < rates.Count; i++)
        {
            var rate = rates[i];
            string? error = rate switch
            {
                null => RateRules.Errors.Required,
                _ when !present.Contains(rate.Type) => RateRules.Errors.TypeNotInParking,
                _ when !seen.Add(rate.Type) => RateRules.Errors.DuplicateType,
                { HourlyMillimes: { } millimes } when !RateRules.IsValid(millimes) => RateRules.Errors.OutOfRange,
                _ => null,
            };

            if (error is not null)
            {
                errors[RateRules.RateField(i)] = [error];
            }
        }

        return errors;
    }

    private async Task<(ParkingReference Parking, IReadOnlySet<SpaceType> Types)?> FindOwnedAsync(Guid parkingId, CancellationToken ct)
    {
        var parking = await parkings.FindAsync(parkingId, ct);
        if (parking is null || user.UserId is not { } me || parking.OwnerId != me || parking.Status == ParkingStatus.Archived)
        {
            return null;
        }

        var types = await parkings.GetSpaceTypesAsync(parkingId, ct);
        return types is null ? null : (parking, types);
    }

    private async Task<RatesDto> ReadAsync(ParkingReference parking, IReadOnlySet<SpaceType> types, CancellationToken ct)
    {
        var rates = await db.Rates.AsNoTracking()
            .Where(r => r.ParkingId == parking.Id)
            .ToDictionaryAsync(r => r.SpaceType, r => r.HourlyMillimes, ct);
        var rows = Enum.GetValues<SpaceType>()
            .Where(types.Contains)
            .Select(t => new RateDto(t, rates.TryGetValue(t, out var m) ? m : null))
            .ToList();
        return new RatesDto(parking.Id, parking.Name, rows);
    }
}
