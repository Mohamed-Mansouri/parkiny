using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Pricing.Suggestions;

/// <summary>A suggested rate after the limits, and which limit (if any) cut it.</summary>
public readonly record struct LimitedPrice(int Millimes, PriceLimit Limited);

/// <summary>
/// The limits of a suggested rate (008 FR-006, contracts/pricing-ai.md "Limits"): at most ±30 % of the current
/// rate (bounds rounded half up to the millime), then 005's absolute range 100–100 000 millimes. The result is
/// always a rate <see cref="RateRules.IsValid"/> accepts, so « Appliquer » cannot send an out-of-range value.
/// Integer arithmetic only.
/// </summary>
public static class PriceLimits
{
    /// <summary>Lowest rate allowed from <paramref name="oldMillimes"/>: −30 %, not below 100 millimes.</summary>
    public static int Lower(int oldMillimes) =>
        Math.Max(RateRules.MinMillimes, PercentOf(oldMillimes, 100 - PricingRules.MaxChangePercent));

    /// <summary>Highest rate allowed from <paramref name="oldMillimes"/>: +30 %, not above 100 000 millimes.</summary>
    public static int Upper(int oldMillimes) =>
        Math.Min(RateRules.MaxMillimes, PercentOf(oldMillimes, 100 + PricingRules.MaxChangePercent));

    /// <summary>
    /// Brings <paramref name="wantedMillimes"/> inside the limits. <see cref="PriceLimit.Percent"/> when the ±30 %
    /// bound cut it, else <see cref="PriceLimit.Range"/> when only the absolute range cut it, else
    /// <see cref="PriceLimit.None"/>.
    /// </summary>
    public static LimitedPrice Apply(int oldMillimes, int wantedMillimes)
    {
        var percentLow = PercentOf(oldMillimes, 100 - PricingRules.MaxChangePercent);
        var percentHigh = PercentOf(oldMillimes, 100 + PricingRules.MaxChangePercent);
        var result = Math.Clamp(wantedMillimes, Lower(oldMillimes), Upper(oldMillimes));

        if (wantedMillimes < percentLow || wantedMillimes > percentHigh)
        {
            return new LimitedPrice(result, PriceLimit.Percent);
        }

        return result == wantedMillimes
            ? new LimitedPrice(result, PriceLimit.None)
            : new LimitedPrice(result, PriceLimit.Range);
    }

    private static int PercentOf(int millimes, int percent) => (int)(((long)millimes * percent + 50) / 100);
}
