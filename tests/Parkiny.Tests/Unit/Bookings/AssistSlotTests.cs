using Parkiny.Api.Modules.Bookings.Assistant;
using Parkiny.Shared.Bookings;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary>
/// Days and slots of a suggestion (007 T008; FR-005–FR-007, clarification 1, research.md R6). "Now" is
/// Monday 14 December 2026, 12:00 in Tunis (the tests' clock).
/// </summary>
public sealed class AssistSlotTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private static readonly DateTime Noon = new(2026, 12, 14, 12, 0, 0);

    [Theory]
    [InlineData("today", "2026-12-14")]
    [InlineData("tomorrow", "2026-12-15")]
    [InlineData("after_tomorrow", "2026-12-16")]
    [InlineData("tuesday", "2026-12-15")]
    [InlineData("saturday", "2026-12-19")]
    [InlineData("sunday", "2026-12-20")]
    [InlineData("monday", "2026-12-21")] // the next Monday after today, never today
    [InlineData("2026-12-24", "2026-12-24")]
    [InlineData("2026-03-01", "2027-03-01")] // already past this year: next year
    public void Days_are_resolved_on_the_server_clock(string day, string expected) =>
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), DayResolver.Resolve(day, Monday));

    [Theory]
    [InlineData(null)]
    [InlineData("next week")]
    [InlineData("3")]
    public void Unknown_days_resolve_to_nothing(string? day) => Assert.Null(DayResolver.Resolve(day, Monday));

    private static AssistSlot Build(string? day, string? start, string? end = null, int? minutes = null, DateTime? now = null) =>
        AssistSlotBuilder.Build(
            new AssistantAnswer(Day: day, Start: AssistantAnswerParser.ReadTime(start), End: AssistantAnswerParser.ReadTime(end), DurationMinutes: minutes),
            now ?? Noon);

    private static void AssertSlot(AssistSlot slot, string? startDate, string? start, string? endDate, string? end, params string[] hints)
    {
        Assert.Equal(startDate, slot.StartDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(start, slot.Start?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(endDate, slot.EndDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(end, slot.End?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(hints.Order(), slot.Hints.Select(h => $"{h.Key}:{h.Value}").Order());
    }

    [Fact]
    public void A_duration_gives_the_end() =>
        AssertSlot(Build("tomorrow", "09:00", minutes: 120), "2026-12-15", "09:00", "2026-12-15", "11:00");

    [Fact]
    public void Times_are_rounded_to_15_minutes() =>
        AssertSlot(Build("friday", "08:20", "09:50"), "2026-12-18", "08:15", "2026-12-18", "09:45");

    [Fact]
    public void An_end_earlier_than_the_start_ends_the_next_day() =>
        AssertSlot(Build("2026-12-24", "18:00", "00:00"), "2026-12-24", "18:00", "2026-12-25", "00:00");

    [Fact]
    public void A_missing_end_is_hinted() =>
        AssertSlot(Build("saturday", "20:00"), "2026-12-19", "20:00", null, null, "end:end_missing");

    [Fact]
    public void An_end_equal_to_the_start_is_not_understood() =>
        AssertSlot(Build("tomorrow", "09:00", "09:00"), "2026-12-15", "09:00", null, null, "end:end_missing");

    [Fact]
    public void A_day_alone_hints_both_times() =>
        AssertSlot(Build("tomorrow", null), "2026-12-15", null, null, null, "start:start_missing", "end:end_missing");

    [Fact]
    public void Nothing_said_hints_the_three_fields()
    {
        var slot = Build(null, null);

        Assert.False(slot.HasAny);
        AssertSlot(slot, null, null, null, null, "date:day_missing", "start:start_missing", "end:end_missing");
    }

    [Fact]
    public void Without_a_day_a_time_still_ahead_is_today_otherwise_tomorrow()
    {
        AssertSlot(Build(null, "20:00", "22:00"), "2026-12-14", "20:00", "2026-12-14", "22:00");
        AssertSlot(Build(null, "09:00", "10:00"), "2026-12-15", "09:00", "2026-12-15", "10:00");
    }

    [Fact]
    public void A_start_already_past_today_is_left_empty() =>
        AssertSlot(Build("today", "09:00", "11:00"), "2026-12-14", null, null, null, "start:slot_past", "end:end_missing");

    [Fact]
    public void More_than_30_days_ahead_leaves_the_date_empty_and_keeps_the_times() =>
        AssertSlot(Build("2027-01-30", "10:00", minutes: 180), null, "10:00", null, "13:00", "date:slot_too_far");

    [Fact]
    public void Exactly_30_days_ahead_is_kept() =>
        AssertSlot(Build("2027-01-13", "12:00", "13:00"), "2027-01-13", "12:00", "2027-01-13", "13:00");

    [Fact]
    public void Longer_than_24_hours_leaves_the_end_empty() =>
        AssertSlot(Build("tomorrow", "08:00", minutes: 30 * 60), "2026-12-15", "08:00", null, null, "end:slot_too_long");

    [Fact]
    public void Exactly_24_hours_is_kept() =>
        AssertSlot(Build("tomorrow", "08:00", minutes: 24 * 60), "2026-12-15", "08:00", "2026-12-16", "08:00");

    [Theory]
    [InlineData(7, 52, 7, 45)]
    [InlineData(7, 53, 8, 0)]
    [InlineData(23, 53, 0, 0)]
    [InlineData(10, 15, 10, 15)]
    public void Rounding_goes_to_the_nearest_quarter(int h, int m, int eh, int em) =>
        Assert.Equal(new TimeOnly(eh, em), AssistSlotBuilder.Round(new TimeOnly(h, m)));

    [Fact]
    public void Every_hint_code_is_a_known_one()
    {
        var slots = new[]
        {
            Build(null, null), Build("today", "09:00"), Build("2027-01-30", "10:00"), Build("tomorrow", "08:00", minutes: 2000),
        };

        Assert.All(slots.SelectMany(s => s.Hints.Values), code => Assert.Contains(code, AssistRules.HintCodes));
    }
}
