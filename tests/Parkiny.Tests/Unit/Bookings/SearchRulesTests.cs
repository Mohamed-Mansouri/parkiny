using Parkiny.Api.Modules.Bookings.Search;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary><see cref="SearchRules"/> (004 T021; FR-002, FR-013; research.md R4, R5).</summary>
public sealed class SearchRulesTests
{
    // Monday 14 December 2026 is day 0 in M1's opening hours.
    private static DateTime Local(int day, int hour, int minute = 0) => new DateTime(2026, 12, 14).AddDays(day).AddHours(hour).AddMinutes(minute);

    private static readonly DayPeriod[] FridayEvening = [new(4, new TimeOnly(18, 0), new TimeOnly(2, 0))];

    [Fact]
    public void Distance_is_the_straight_line_in_km()
    {
        // About 1.43 km north and 1.02 km west of Les Berges du Lac: about 1.76 km.
        var d = SearchRules.DistanceKm(36.8381, 10.2386, 36.8510, 10.2272);
        Assert.InRange(d, 1.6, 1.8);
        Assert.Equal(0, SearchRules.DistanceKm(36.8, 10.2, 36.8, 10.2), 6);
        Assert.InRange(SearchRules.DistanceKm(36.8, 10.2, 36.8 + (5 / 111.2), 10.2), 4.95, 5.05);
    }

    [Fact]
    public void The_radii_are_2_5_and_10_km_with_5_by_default()
    {
        Assert.Equal([2, 5, 10], SearchRules.Radii);
        Assert.Equal(5, SearchRules.DefaultRadiusKm);
        Assert.Equal(20, SearchRules.MaxResults);
    }

    [Fact]
    public void Open_24_7_covers_any_slot() =>
        Assert.True(SearchRules.IsOpenForSlot(true, [], Local(0, 23), Local(1, 23)));

    [Fact]
    public void A_period_after_midnight_covers_a_slot_across_midnight()
    {
        Assert.True(SearchRules.IsOpenForSlot(false, FridayEvening, Local(4, 23), Local(5, 1, 30)));
        Assert.True(SearchRules.IsOpenForSlot(false, FridayEvening, Local(4, 18), Local(5, 2)));
    }

    [Fact]
    public void A_slot_running_past_the_close_or_before_the_open_is_not_covered()
    {
        Assert.False(SearchRules.IsOpenForSlot(false, FridayEvening, Local(5, 1), Local(5, 3)));
        Assert.False(SearchRules.IsOpenForSlot(false, FridayEvening, Local(4, 17, 45), Local(4, 19)));
    }

    [Fact]
    public void A_closed_day_is_never_covered() =>
        Assert.False(SearchRules.IsOpenForSlot(false, FridayEvening, Local(2, 10), Local(2, 12)));

    [Fact]
    public void A_close_between_two_quarter_hours_is_respected()
    {
        DayPeriod[] monday = [new(0, new TimeOnly(7, 0), new TimeOnly(22, 10))];

        Assert.True(SearchRules.IsOpenForSlot(false, monday, Local(0, 21), Local(0, 22)));
        Assert.False(SearchRules.IsOpenForSlot(false, monday, Local(0, 21), Local(0, 22, 15)));
    }

    [Fact]
    public void Back_to_back_periods_cover_a_slot_only_without_a_gap()
    {
        DayPeriod[] joined = [new(0, new TimeOnly(8, 0), new TimeOnly(0, 0)), new(1, new TimeOnly(0, 0), new TimeOnly(9, 0))];
        DayPeriod[] gap = [new(0, new TimeOnly(8, 0), new TimeOnly(23, 45)), new(1, new TimeOnly(0, 0), new TimeOnly(9, 0))];

        Assert.True(SearchRules.IsOpenForSlot(false, joined, Local(0, 23), Local(1, 1)));
        Assert.False(SearchRules.IsOpenForSlot(false, gap, Local(0, 23), Local(1, 1)));
    }

    [Fact]
    public void An_empty_slot_is_never_covered() =>
        Assert.False(SearchRules.IsOpenForSlot(false, FridayEvening, Local(4, 20), Local(4, 20)));
}
