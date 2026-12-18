using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Pricing.Suggestions;

/// <summary>The input of one parking plus its name (shown on the page, never sent to the AI).</summary>
public sealed record PricingSnapshot(Guid ParkingId, string ParkingName, PricingInput Input);

/// <summary>
/// Builds <see cref="PricingInput"/> from three sources (008 T011): the rates and ownership from
/// <see cref="RateService"/>, the spaces in service from M1's <see cref="IParkingDirectory"/> and the booking
/// aggregates of the last 30 days from M2's <see cref="IBookingStatistics"/>. Types without a rate are left out.
/// An unpublished parking has no statistics: zero bookings, so the caller treats it as insufficient data.
/// </summary>
public sealed class PricingInputBuilder(
    RateService rates,
    IParkingDirectory parkings,
    IBookingStatistics statistics,
    TimeProvider time)
{
    /// <summary>The input of a parking the caller owns, or null when it is not theirs, archived or unknown.</summary>
    public async Task<PricingSnapshot?> BuildAsync(Guid parkingId, CancellationToken ct = default)
    {
        var current = await rates.GetAsync(parkingId, ct);
        if (current is null)
        {
            return null;
        }

        var spaces = await parkings.GetSpacesAsync(parkingId, ct) ?? [];
        var inService = spaces.Where(s => !s.OutOfService).GroupBy(s => s.Type).ToDictionary(g => g.Key, g => g.Count());

        var to = time.GetUtcNow().UtcDateTime;
        var from = to.AddDays(-PricingRules.WindowDays);
        var stats = await statistics.GetAsync(parkingId, from, to, ct);

        var types = current.Types
            .Where(t => t.HourlyMillimes is not null)
            .Select(t => new PricingTypeInput(
                t.Type,
                inService.GetValueOrDefault(t.Type),
                t.HourlyMillimes!.Value,
                stats.OccupancyByType.TryGetValue(t.Type, out var share) ? Percent(share) : 0))
            .ToList();

        var input = new PricingInput(
            PricingRules.WindowDays,
            stats.Bookings,
            ShareOf(stats.Cancelled, stats.Bookings),
            ShareOf(stats.Expired, stats.Bookings),
            types,
            stats.OccupancyByHour.Select(Percent).ToList(),
            stats.OccupancyByWeekday.Select(Percent).ToList());
        return new PricingSnapshot(parkingId, current.ParkingName, input);
    }

    /// <summary>A ratio 0.0–1.0 as a whole percent, half up, kept in 0–100.</summary>
    public static int Percent(double ratio) =>
        (int)Math.Clamp(Math.Round(ratio * 100, MidpointRounding.AwayFromZero), 0, 100);

    private static int ShareOf(int part, int total) => total <= 0 ? 0 : Percent((double)part / total);
}
