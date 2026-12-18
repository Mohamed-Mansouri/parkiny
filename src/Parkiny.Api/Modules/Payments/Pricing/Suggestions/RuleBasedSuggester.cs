using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Pricing.Suggestions;

/// <summary>A rule-based suggestion for one type: the rate, the limit that cut it and the reason.</summary>
public sealed record RuleSuggestion(int SuggestedMillimes, PriceLimit Limited, string ReasonCode, int OccupancyPercent);

/// <summary>
/// The suggestion without AI (008 FR-007, contracts/pricing-ai.md "Rules"): occupancy strictly above 80 % →
/// +10 %, strictly below 30 % → −10 %, otherwise unchanged; whole millimes half up, then <see cref="PriceLimits"/>.
/// </summary>
public static class RuleBasedSuggester
{
    public static RuleSuggestion Suggest(int oldMillimes, int occupancyPercent)
    {
        var (wanted, code) = occupancyPercent switch
        {
            > PricingRules.HighOccupancyPercent => (Step(oldMillimes, 100 + PricingRules.StepPercent), PricingRules.Reasons.OccupancyHigh),
            < PricingRules.LowOccupancyPercent => (Step(oldMillimes, 100 - PricingRules.StepPercent), PricingRules.Reasons.OccupancyLow),
            _ => (oldMillimes, PricingRules.Reasons.OccupancyStable),
        };

        var limited = PriceLimits.Apply(oldMillimes, wanted);
        return new RuleSuggestion(limited.Millimes, limited.Limited, code, occupancyPercent);
    }

    private static int Step(int millimes, int percent) => (int)(((long)millimes * percent + 50) / 100);
}
