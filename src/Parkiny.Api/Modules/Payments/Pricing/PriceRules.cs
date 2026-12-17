using Parkiny.Api.Modules.Payments.Data;

namespace Parkiny.Api.Modules.Payments.Pricing;

/// <summary>
/// The price of a slot (005 spec FR-007; research.md R2): the hourly rate × the slot's duration in 15-minute
/// steps, each step a quarter of the rate, rounded half up to the millime, in integer arithmetic:
/// <c>price = (rate × quarters + 2) / 4</c>. Slots are already in 15-minute steps (004); overnight slots use
/// their UTC start and end, so the whole duration counts.
/// </summary>
public static class PriceRules
{
    public static readonly TimeSpan Step = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The number of quarter-hours in [<paramref name="startUtc"/>, <paramref name="endUtc"/>): 1 to 96.
    /// Throws when the slot is empty, longer than 24 hours or not in 15-minute steps.
    /// </summary>
    public static int Quarters(DateTime startUtc, DateTime endUtc)
    {
        var duration = endUtc - startUtc;
        if (duration.Ticks % Step.Ticks != 0)
        {
            throw new ArgumentException("The slot is not in 15-minute steps.", nameof(endUtc));
        }

        var quarters = duration.Ticks / Step.Ticks;
        if (quarters is < BookingCharge.MinQuarters or > BookingCharge.MaxQuarters)
        {
            throw new ArgumentOutOfRangeException(nameof(endUtc), "A slot lasts from 15 minutes to 24 hours.");
        }

        return (int)quarters;
    }

    /// <summary>The price in millimes of <paramref name="quarters"/> quarter-hours at an hourly rate in millimes.</summary>
    public static int Price(int hourlyMillimes, int quarters)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hourlyMillimes);
        ArgumentOutOfRangeException.ThrowIfLessThan(quarters, BookingCharge.MinQuarters);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quarters, BookingCharge.MaxQuarters);
        return (int)((((long)hourlyMillimes * quarters) + 2) / 4);
    }

    /// <summary>The price in millimes of a slot at an hourly rate in millimes.</summary>
    public static int Price(int hourlyMillimes, DateTime startUtc, DateTime endUtc) =>
        Price(hourlyMillimes, Quarters(startUtc, endUtc));
}
