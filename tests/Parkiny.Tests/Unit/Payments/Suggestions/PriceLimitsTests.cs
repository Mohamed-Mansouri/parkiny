using Parkiny.Api.Modules.Payments.Pricing.Suggestions;
using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Unit.Payments.Suggestions;

/// <summary><see cref="PriceLimits"/> (008 T003, FR-006): ±30 %, the absolute range, rounding, the Limited flag.</summary>
public sealed class PriceLimitsTests
{
    [Theory]
    [InlineData(2000, 3000, 2600)]
    [InlineData(2000, 2600, 2600)]
    [InlineData(2000, 2601, 2600)]
    public void A_rise_is_cut_at_plus_30_percent(int old, int wanted, int expected) =>
        Assert.Equal(new LimitedPrice(expected, wanted == expected ? PriceLimit.None : PriceLimit.Percent), PriceLimits.Apply(old, wanted));

    [Theory]
    [InlineData(2000, 1000, 1400)]
    [InlineData(2000, 1400, 1400)]
    [InlineData(2000, 1399, 1400)]
    public void A_drop_is_cut_at_minus_30_percent(int old, int wanted, int expected) =>
        Assert.Equal(new LimitedPrice(expected, wanted == expected ? PriceLimit.None : PriceLimit.Percent), PriceLimits.Apply(old, wanted));

    [Fact]
    public void The_bounds_round_half_up_to_the_millime()
    {
        // 1 005 × 1.30 = 1 306.5 → 1 307; 1 005 × 0.70 = 703.5 → 704.
        Assert.Equal(1307, PriceLimits.Upper(1005));
        Assert.Equal(704, PriceLimits.Lower(1005));
    }

    [Fact]
    public void The_floor_of_the_range_cuts_a_drop_that_the_percent_allows()
    {
        // 120 − 30 % = 84, but a rate is never below 100: wanted 90 is inside ±30 % and cut only by the range.
        Assert.Equal(new LimitedPrice(100, PriceLimit.Range), PriceLimits.Apply(120, 90));
    }

    [Fact]
    public void The_ceiling_of_the_range_cuts_a_rise_that_the_percent_allows()
    {
        // 90 000 + 30 % = 117 000, never above 100 000: wanted 99 000 is inside ±30 %… and inside the range; 105 000 is cut by the range only.
        Assert.Equal(new LimitedPrice(99_000, PriceLimit.None), PriceLimits.Apply(90_000, 99_000));
        Assert.Equal(new LimitedPrice(100_000, PriceLimit.Range), PriceLimits.Apply(90_000, 105_000));
    }

    [Fact]
    public void Both_limits_cutting_report_the_percent_one()
    {
        Assert.Equal(new LimitedPrice(100, PriceLimit.Percent), PriceLimits.Apply(120, 50));
    }

    [Theory]
    [InlineData(2000, 2000)]
    [InlineData(2000, 2100)]
    [InlineData(100, 100)]
    [InlineData(100_000, 100_000)]
    public void A_value_already_inside_is_unchanged(int old, int wanted) =>
        Assert.Equal(new LimitedPrice(wanted, PriceLimit.None), PriceLimits.Apply(old, wanted));

    [Fact]
    public void Every_result_is_a_rate_the_rules_accept()
    {
        int[] olds = [100, 101, 119, 120, 143, 999, 1005, 2000, 33_333, 76_923, 99_999, 100_000];
        int[] wants = [1, 99, 100, 150, 1000, 5000, 70_000, 100_000, 100_001, 400_000, int.MaxValue / 2];
        foreach (var old in olds)
        {
            foreach (var wanted in wants)
            {
                var result = PriceLimits.Apply(old, wanted).Millimes;
                Assert.True(RateRules.IsValid(result), $"old {old}, wanted {wanted} gave {result}");
                Assert.InRange(result, PriceLimits.Lower(old), PriceLimits.Upper(old));
            }
        }
    }
}
