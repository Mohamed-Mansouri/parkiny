using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Earnings;

/// <summary>What <see cref="EarningsService.GetAsync"/> found.</summary>
public enum EarningsOutcome
{
    Done,

    /// <summary>The year or month is out of range: <c>400 validation</c>.</summary>
    Invalid,

    /// <summary>The chosen parking isn't the caller's (or doesn't exist): <c>404 not_found</c>.</summary>
    NotFound,
}

public sealed record EarningsResult(EarningsOutcome Outcome, EarningsDto? Earnings = null, IDictionary<string, string[]>? Errors = null);

/// <summary>
/// « Revenus » (005 US6, FR-035, FR-036; T049). For the Owner's own parkings, per Tunisia day of a month or per month
/// of a year: <i>paid</i> = the amounts of payments that succeeded that day (<c>SettledAt</c>), <i>refunded</i> = the
/// amounts of refunds the gateway accepted that day (<c>RefundedAt</c>), <i>net</i> = paid − refunded. Like a bank
/// statement, a later refund never changes an earlier day. The role is checked by the Owner group's policy; the
/// parkings are the caller's own, read through M1's <see cref="IParkingDirectory"/> (archived ones included, so their
/// history stays visible). Only periods with activity are returned.
/// </summary>
public sealed class EarningsService(PaymentsDbContext db, IParkingDirectory parkings, ICurrentUser user)
{
    public async Task<EarningsResult> GetAsync(int year, int? month, Guid? parkingId, CancellationToken ct = default)
    {
        if (!EarningsDays.IsValid(year, month))
        {
            var errors = new Dictionary<string, string[]>();
            if (year is < EarningsDays.MinYear or > EarningsDays.MaxYear)
            {
                errors["year"] = ["year_invalid"];
            }

            if (month is not null and (< 1 or > 12))
            {
                errors["month"] = ["month_invalid"];
            }

            return new EarningsResult(EarningsOutcome.Invalid, Errors: errors);
        }

        var me = user.UserId!.Value;
        var names = new Dictionary<Guid, string>();
        if (parkingId is { } wanted)
        {
            var one = await parkings.FindAsync(wanted, ct);
            if (one is null || one.OwnerId != me)
            {
                return new EarningsResult(EarningsOutcome.NotFound);
            }

            names[one.Id] = one.Name;
        }

        var (from, to) = EarningsDays.Range(year, month);
        var fromAt = new DateTimeOffset(from, TimeSpan.Zero);
        var toAt = new DateTimeOffset(to, TimeSpan.Zero);

        var paid = await db.Payments.AsNoTracking()
            .Where(p => p.State == PaymentState.Succeeded && p.SettledAt >= fromAt && p.SettledAt < toAt
                && (parkingId == null || p.ParkingId == parkingId))
            .Select(p => new { p.ParkingId, At = p.SettledAt!.Value, p.AmountMillimes })
            .ToListAsync(ct);
        var refunded = await db.Payments.AsNoTracking()
            .Where(p => p.RefundState == RefundState.Refunded && p.RefundedAt >= fromAt && p.RefundedAt < toAt
                && (parkingId == null || p.ParkingId == parkingId))
            .Select(p => new { p.ParkingId, At = p.RefundedAt!.Value, p.AmountMillimes })
            .ToListAsync(ct);

        // Without a filter, keep only the parkings that are the caller's.
        foreach (var id in paid.Select(p => p.ParkingId).Concat(refunded.Select(p => p.ParkingId)).Distinct())
        {
            if (!names.ContainsKey(id) && await parkings.FindAsync(id, ct) is { } found && found.OwnerId == me)
            {
                names[id] = found.Name;
            }
        }

        var perDay = month is not null;
        var totals = new Dictionary<(Guid Parking, string Period), (int Paid, int Refunded)>();
        foreach (var p in paid.Where(p => names.ContainsKey(p.ParkingId)))
        {
            var key = (p.ParkingId, EarningsDays.Key(p.At, perDay));
            var (a, b) = totals.GetValueOrDefault(key);
            totals[key] = (a + p.AmountMillimes, b);
        }

        foreach (var p in refunded.Where(p => names.ContainsKey(p.ParkingId)))
        {
            var key = (p.ParkingId, EarningsDays.Key(p.At, perDay));
            var (a, b) = totals.GetValueOrDefault(key);
            totals[key] = (a, b + p.AmountMillimes);
        }

        var rows = totals
            .Select(t => new EarningsRow(t.Key.Parking, names[t.Key.Parking], t.Key.Period, t.Value.Paid, t.Value.Refunded, t.Value.Paid - t.Value.Refunded))
            .OrderBy(r => r.ParkingName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.ParkingId).ThenBy(r => r.Period, StringComparer.Ordinal)
            .ToList();
        return new EarningsResult(EarningsOutcome.Done, new EarningsDto(rows));
    }
}
