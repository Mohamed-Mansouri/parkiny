using Parkiny.Api.Modules.Payments.Pricing;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Unit.Payments;

/// <summary>
/// <see cref="PriceRules"/> (005 T010; FR-007; SC-002; research.md R2): rate × duration in 15-minute steps,
/// rounded half up to the millime; overnight slots priced on their whole duration.
/// </summary>
public sealed class PriceRulesTests
{
    private static readonly DateTime Start = new(2026, 12, 15, 8, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(15, 1)]
    [InlineData(30, 2)]
    [InlineData(105, 7)]
    [InlineData(90, 6)]
    [InlineData(24 * 60, 96)]
    public void A_slot_counts_its_quarter_hours(int minutes, int quarters) =>
        Assert.Equal(quarters, PriceRules.Quarters(Start, Start.AddMinutes(minutes)));

    [Fact]
    public void Every_quarter_from_1_to_96_costs_a_quarter_of_the_rate()
    {
        for (var q = 1; q <= 96; q++)
        {
            Assert.Equal(2000 * q / 4, PriceRules.Price(2000, Start, Start.AddMinutes(15 * q)));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-15)]
    [InlineData(10)]
    [InlineData(20)]
    [InlineData(24 * 60 + 15)]
    public void Empty_too_long_or_uneven_slots_are_refused(int minutes) =>
        Assert.ThrowsAny<ArgumentException>(() => PriceRules.Quarters(Start, Start.AddMinutes(minutes)));

    [Fact]
    public void One_hour_forty_five_at_two_dinars_is_three_dinars_five_hundred() =>
        Assert.Equal(3500, PriceRules.Price(2000, Start, Start.AddMinutes(105))); // spec US2 scenario 3

    [Fact]
    public void An_overnight_slot_is_priced_on_its_whole_duration()
    {
        // 22:00 on 15 December to 01:30 on 16 December, Tunis time: 3 h 30 = 14 quarters.
        var start = TunisTime.ToUtc(new DateTime(2026, 12, 15, 22, 0, 0));
        var end = TunisTime.ToUtc(new DateTime(2026, 12, 16, 1, 30, 0));

        Assert.Equal(14, PriceRules.Quarters(start, end));
        Assert.Equal(7000, PriceRules.Price(2000, start, end));
    }

    [Fact]
    public void A_full_day_from_evening_to_evening_is_96_quarters()
    {
        var start = TunisTime.ToUtc(new DateTime(2026, 12, 15, 18, 0, 0));
        Assert.Equal(96 * 2500 / 4, PriceRules.Price(2500, start, start.AddHours(24)));
    }

    [Theory]
    [InlineData(1001, 1, 250)] // 250,25 → 250
    [InlineData(1002, 1, 251)] // 250,5 → 251 (half up)
    [InlineData(1003, 1, 251)] // 250,75 → 251
    [InlineData(1001, 3, 751)] // 750,75 → 751
    [InlineData(1234, 7, 2160)] // 2159,5 → 2160
    [InlineData(100, 1, 25)]
    [InlineData(101, 1, 25)] // 25,25 → 25
    [InlineData(2500, 4, 2500)]
    public void Prices_are_rounded_half_up_to_the_millime(int hourly, int quarters, int price) =>
        Assert.Equal(price, PriceRules.Price(hourly, quarters));

    [Fact]
    public void The_highest_price_fits()
    {
        Assert.Equal(2_400_000, PriceRules.Price(RateRules.MaxMillimes, 96)); // 100 TND/h for 24 h
        Assert.Equal(25, PriceRules.Price(RateRules.MinMillimes, 1));
    }

    [Theory]
    [InlineData(2000, 0)]
    [InlineData(2000, 97)]
    [InlineData(-1, 4)]
    public void Out_of_range_inputs_are_refused(int hourly, int quarters) =>
        Assert.ThrowsAny<ArgumentException>(() => PriceRules.Price(hourly, quarters));
}
