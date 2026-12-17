using System.Globalization;
using System.Text;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Payments.Pricing.Suggestions;

/// <summary>One space type of the input: spaces in service, current rate, occupancy (whole percent).</summary>
public sealed record PricingTypeInput(SpaceType Type, int Spaces, int RateMillimes, int OccupancyPercent);

/// <summary>
/// The numbers sent to the AI and used by the rules (008 contracts/pricing-ai.md "What is sent"): aggregates only,
/// no parking name, address, id, booking, user, plate or e-mail. Occupancy values are whole percents.
/// </summary>
public sealed record PricingInput(
    int WindowDays,
    int Bookings,
    int CancelledPercent,
    int ExpiredPercent,
    IReadOnlyList<PricingTypeInput> Types,
    IReadOnlyList<int> OccupancyByHourPercent,
    IReadOnlyList<int> OccupancyByWeekdayPercent)
{
    private static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    /// <summary>The JSON block of the prompt (rates in TND with 3 decimals, invariant culture).</summary>
    public string ToJson()
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append(inv, $"  \"windowDays\": {WindowDays}, \"bookings\": {Bookings}, \"cancelledPercent\": {CancelledPercent}, \"expiredPercent\": {ExpiredPercent},\n");
        sb.Append("  \"types\": [\n");
        for (var i = 0; i < Types.Count; i++)
        {
            var t = Types[i];
            var rate = (t.RateMillimes / 1000m).ToString("0.000", inv);
            sb.Append(inv, $"    {{ \"type\": \"{t.Type.ToString().ToLowerInvariant()}\", \"spaces\": {t.Spaces}, \"currentRateTnd\": {rate}, \"occupancyPercent\": {t.OccupancyPercent} }}");
            sb.Append(i < Types.Count - 1 ? ",\n" : "\n");
        }

        sb.Append("  ],\n");
        sb.Append("  \"occupancyByHourPercent\": [").Append(string.Join(", ", OccupancyByHourPercent.Select(v => v.ToString(inv)))).Append("],\n");
        sb.Append("  \"occupancyByWeekdayPercent\": { ")
            .Append(string.Join(", ", OccupancyByWeekdayPercent.Select((v, i) => $"\"{Weekdays[i]}\": {v.ToString(inv)}")))
            .Append(" }\n}");
        return sb.ToString();
    }
}
