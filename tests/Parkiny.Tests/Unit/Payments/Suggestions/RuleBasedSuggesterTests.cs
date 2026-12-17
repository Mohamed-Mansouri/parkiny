using Parkiny.Api.Modules.Payments.Pricing.Suggestions;
using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Unit.Payments.Suggestions;

/// <summary><see cref="RuleBasedSuggester"/> (008 T005, FR-007, SC-005): the thresholds are strict.</summary>
public sealed class RuleBasedSuggesterTests
{
    [Theory]
    [InlineData(29, 1800, PricingRules.Reasons.OccupancyLow)]
    [InlineData(30, 2000, PricingRules.Reasons.OccupancyStable)]
    [InlineData(50, 2000, PricingRules.Reasons.OccupancyStable)]
    [InlineData(80, 2000, PricingRules.Reasons.OccupancyStable)]
    [InlineData(81, 2200, PricingRules.Reasons.OccupancyHigh)]
    public void The_thresholds_are_strict(int occupancy, int expected, string code)
    {
        var s = RuleBasedSuggester.Suggest(2000, occupancy);
        Assert.Equal(expected, s.SuggestedMillimes);
        Assert.Equal(code, s.ReasonCode);
        Assert.Equal(occupancy, s.OccupancyPercent);
        Assert.Equal(PriceLimit.None, s.Limited);
    }

    [Theory]
    [InlineData(1005, 90, 1106)] // 1 005 × 1.10 = 1 105.5 → 1 106
    [InlineData(1005, 10, 905)]  // 1 005 × 0.90 = 904.5 → 905
    [InlineData(1001, 90, 1101)] // 1 101.1 → 1 101
    public void Rounding_is_half_up_to_the_millime(int old, int occupancy, int expected) =>
        Assert.Equal(expected, RuleBasedSuggester.Suggest(old, occupancy).SuggestedMillimes);

    [Fact]
    public void A_drop_is_clamped_to_the_absolute_floor()
    {
        var s = RuleBasedSuggester.Suggest(100, 5);
        Assert.Equal(100, s.SuggestedMillimes);
        Assert.Equal(PriceLimit.Range, s.Limited);
    }

    [Fact]
    public void A_rise_is_clamped_to_the_absolute_ceiling()
    {
        var s = RuleBasedSuggester.Suggest(100_000, 95);
        Assert.Equal(100_000, s.SuggestedMillimes);
        Assert.Equal(PriceLimit.Range, s.Limited);
    }

    [Fact]
    public void An_unchanged_result_keeps_the_rate()
    {
        var s = RuleBasedSuggester.Suggest(1234, 55);
        Assert.Equal(1234, s.SuggestedMillimes);
        Assert.Equal(PricingRules.Reasons.OccupancyStable, s.ReasonCode);
    }
}
