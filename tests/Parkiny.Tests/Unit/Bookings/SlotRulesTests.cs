using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary>
/// <see cref="SlotRules"/> (004 T009; spec FR-009; D6): 15-minute steps, end after start, at most 24 h
/// with an explicit end date, start in the future and at most 30 days ahead.
/// </summary>
public sealed class SlotRulesTests
{
    /// <summary>"Now" in Tunisia for every test: Monday 14 December 2026, 12:00.</summary>
    private static readonly DateTime Now = new(2026, 12, 14, 12, 0, 0);

    private static SlotError Check(string startDate, string start, string endDate, string end)
    {
        Assert.True(SlotRules.TryParse(startDate, start, endDate, end, out var slot));
        return SlotRules.Check(slot, Now);
    }

    [Fact]
    public void A_two_hour_slot_tomorrow_is_valid() =>
        Assert.Equal(SlotError.None, Check("2026-12-15", "10:00", "2026-12-15", "12:00"));

    [Fact]
    public void A_slot_across_midnight_needs_the_next_day_as_end_date()
    {
        Assert.Equal(SlotError.None, Check("2026-12-15", "23:00", "2026-12-16", "01:30"));
        Assert.Equal(SlotError.Invalid, Check("2026-12-15", "23:00", "2026-12-15", "01:30"));
    }

    [Fact]
    public void An_end_equal_to_the_start_is_refused() =>
        Assert.Equal(SlotError.Invalid, Check("2026-12-15", "10:00", "2026-12-15", "10:00"));

    [Fact]
    public void Exactly_24_hours_with_the_next_day_as_end_date_is_valid() =>
        Assert.Equal(SlotError.None, Check("2026-12-15", "10:00", "2026-12-16", "10:00"));

    [Fact]
    public void Twenty_four_hours_and_15_minutes_is_too_long() =>
        Assert.Equal(SlotError.TooLong, Check("2026-12-15", "10:00", "2026-12-16", "10:15"));

    [Theory]
    [InlineData(10, 10, 0, 12, 0, 0)]
    [InlineData(10, 0, 0, 12, 5, 0)]
    [InlineData(10, 0, 0, 12, 0, 30)]
    public void Times_must_be_on_15_minute_steps(int sh, int sm, int ss, int eh, int em, int es)
    {
        var day = new DateOnly(2026, 12, 15);
        var slot = new LocalSlot(day, new TimeOnly(sh, sm, ss), day, new TimeOnly(eh, em, es));

        Assert.Equal(SlotError.Invalid, SlotRules.Check(slot, Now));
    }

    [Fact]
    public void A_start_now_or_earlier_is_past()
    {
        Assert.Equal(SlotError.Past, Check("2026-12-14", "12:00", "2026-12-14", "13:00"));
        Assert.Equal(SlotError.Past, Check("2026-12-14", "11:45", "2026-12-14", "13:00"));
        Assert.Equal(SlotError.None, Check("2026-12-14", "12:15", "2026-12-14", "13:00"));
    }

    [Fact]
    public void The_start_may_be_30_days_ahead_but_not_more()
    {
        Assert.Equal(SlotError.None, Check("2027-01-13", "12:00", "2027-01-13", "14:00"));
        Assert.Equal(SlotError.TooFar, Check("2027-01-13", "12:15", "2027-01-13", "14:00"));
    }

    [Theory]
    [InlineData("2026/12/15", "10:00", "2026-12-15", "12:00")]
    [InlineData("2026-12-15", "25:00", "2026-12-15", "12:00")]
    [InlineData("2026-12-15", "10:00", "", "12:00")]
    [InlineData("2026-12-15", "10:00", "2026-12-15", null)]
    public void Unreadable_values_are_refused(string? startDate, string? start, string? endDate, string? end) =>
        Assert.False(SlotRules.TryParse(startDate, start, endDate, end, out _));

    [Theory]
    [InlineData("23:00", "01:30", "2026-12-16")]
    [InlineData("10:00", "12:00", "2026-12-15")]
    [InlineData("10:00", "10:00", "2026-12-15")]
    public void The_form_moves_the_end_date_only_when_the_end_time_is_earlier(string start, string end, string expected) =>
        Assert.Equal(
            DateOnly.Parse(expected),
            SlotRules.EndDateFor(new DateOnly(2026, 12, 15), TimeOnly.Parse(start), TimeOnly.Parse(end)));

    [Fact]
    public void Each_error_has_its_problem_code()
    {
        Assert.Equal(ProblemTypes.Validation, SlotRules.ProblemType(SlotError.Invalid));
        Assert.Equal(BookingProblemTypes.SlotPast, SlotRules.ProblemType(SlotError.Past));
        Assert.Equal(BookingProblemTypes.SlotTooFar, SlotRules.ProblemType(SlotError.TooFar));
        Assert.Equal(BookingProblemTypes.SlotTooLong, SlotRules.ProblemType(SlotError.TooLong));
        Assert.Null(SlotRules.ProblemType(SlotError.None));
    }
}
