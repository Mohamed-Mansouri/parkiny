extern alias client;

using client::Parkiny.Client.Modules.ParkingBuilder.Components;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// Opening hours (002 tasks.md T019, FR-025, research.md B10): "open 24/7" or per day one period or closed;
/// a period may cross midnight; equal open and close times are invalid; at most one period a day. Also the
/// details form's model (<see cref="OpeningHoursForm"/>).
/// </summary>
public sealed class OpeningHoursTests
{
    private static OpeningPeriodDto P(string? day, string? opens, string? closes) => new(day, opens, closes);

    [Fact]
    public void Valid_periods_are_parsed_and_sorted_monday_first()
    {
        Assert.True(OpeningHours.TryParse([P("Friday", "18:00", "02:00"), P("monday", "07:00", "22:00")], out var parsed));

        Assert.Equal(
            [new DayPeriod(0, new TimeOnly(7, 0), new TimeOnly(22, 0)), new DayPeriod(4, new TimeOnly(18, 0), new TimeOnly(2, 0))],
            parsed);
        Assert.False(parsed[0].CrossesMidnight);
        Assert.True(parsed[1].CrossesMidnight);
    }

    [Fact]
    public void No_period_means_closed_every_day_and_is_valid()
    {
        Assert.True(OpeningHours.TryParse(null, out var none));
        Assert.Empty(none);
        Assert.True(OpeningHours.IsValid([]));
    }

    public static TheoryData<OpeningPeriodDto[]> InvalidPeriods => new()
    {
        { [P("Monday", "08:00", "08:00")] }, // close = open
        { [P("Monday", "08:00", "20:00"), P("Monday", "21:00", "23:00")] }, // two periods on one day
        { [P("Lundi", "08:00", "20:00")] }, // not an API day name
        { [P(null, "08:00", "20:00")] },
        { [P("Monday", "8h", "20:00")] },
        { [P("Monday", "08:00", "24:00")] },
        { [P("Monday", "08:00", null)] },
        { [null!] },
    };

    [Theory]
    [MemberData(nameof(InvalidPeriods))]
    public void Invalid_periods_are_refused(OpeningPeriodDto[] periods)
    {
        Assert.False(OpeningHours.TryParse(periods, out var parsed));
        Assert.Empty(parsed);
        Assert.False(OpeningHours.IsValid(periods));
    }

    [Fact]
    public void A_parsed_period_goes_back_to_the_api_form()
    {
        Assert.Equal(P("Sunday", "06:05", "23:59"), OpeningHours.ToDto(new DayPeriod(6, new TimeOnly(6, 5), new TimeOnly(23, 59))));
    }

    [Theory]
    [InlineData(DayOfWeek.Monday, 0)]
    [InlineData(DayOfWeek.Saturday, 5)]
    [InlineData(DayOfWeek.Sunday, 6)]
    public void Monday_is_day_zero(DayOfWeek day, int expected) => Assert.Equal(expected, OpeningHours.DayIndex(day));

    // 2026-12-11 is a Friday.
    [Theory]
    [InlineData("2026-12-11 17:59", false)]
    [InlineData("2026-12-11 18:00", true)]
    [InlineData("2026-12-11 23:59", true)]
    [InlineData("2026-12-12 01:59", true)] // Saturday, still Friday's period
    [InlineData("2026-12-12 02:00", false)]
    [InlineData("2026-12-12 09:00", true)] // Saturday's own period
    [InlineData("2026-12-13 01:00", false)] // Sunday: Saturday's period doesn't cross midnight
    [InlineData("2026-12-14 07:00", true)] // Monday
    [InlineData("2026-12-14 22:00", false)]
    public void Is_open_follows_the_midnight_rule(string at, bool expected)
    {
        DayPeriod[] periods =
        [
            new(0, new TimeOnly(7, 0), new TimeOnly(22, 0)),
            new(4, new TimeOnly(18, 0), new TimeOnly(2, 0)),
            new(5, new TimeOnly(9, 0), new TimeOnly(12, 0)),
        ];

        Assert.Equal(expected, OpeningHours.IsOpen(false, periods, DateTime.Parse(at, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void A_crossing_period_covers_the_next_morning_whatever_that_day_says()
    {
        // Sunday 22:00–03:00 then Monday 01:00–05:00: Monday 02:30 is open either way, 04:00 by Monday's own period.
        DayPeriod[] periods = [new(6, new TimeOnly(22, 0), new TimeOnly(3, 0)), new(0, new TimeOnly(1, 0), new TimeOnly(5, 0))];
        var monday = new DateTime(2026, 12, 14);

        Assert.True(OpeningHours.IsOpen(false, periods, monday.AddHours(2.5)));
        Assert.True(OpeningHours.IsOpen(false, periods, monday.AddHours(4)));
        Assert.False(OpeningHours.IsOpen(false, periods, monday.AddHours(5)));
    }

    [Fact]
    public void Always_open_is_open_at_any_time() =>
        Assert.True(OpeningHours.IsOpen(true, [], new DateTime(2026, 12, 13, 3, 0, 0)));

    [Fact]
    public void Form_loads_the_periods_and_sends_only_open_days()
    {
        var form = OpeningHoursForm.From(false, [P("Tuesday", "07:00", "22:00"), P("Friday", "18:00", "02:00")]);

        Assert.Equal([1, 4], form.Days.Where(d => d.Open).Select(d => d.Day));
        Assert.True(form.Days[4].CrossesMidnight);
        Assert.False(form.HasInvalidDay);
        Assert.Equal([P("Tuesday", "07:00", "22:00"), P("Friday", "18:00", "02:00")], form.ToPeriods());
    }

    [Fact]
    public void Opening_a_day_proposes_default_times_and_closing_it_keeps_them()
    {
        var form = new OpeningHoursForm();
        var monday = form.Days[0];

        form.SetOpen(monday, true);
        Assert.Equal((OpeningHoursForm.DefaultOpens, OpeningHoursForm.DefaultCloses), (monday.Opens, monday.Closes));

        monday.Closes = "23:00";
        form.SetOpen(monday, false);
        Assert.Empty(form.ToPeriods());
        form.SetOpen(monday, true);
        Assert.Equal("23:00", monday.Closes);
    }

    [Fact]
    public void Equal_times_make_the_day_invalid()
    {
        var form = new OpeningHoursForm();
        form.SetOpen(form.Days[2], true);
        form.Days[2].Closes = form.Days[2].Opens;

        Assert.True(form.Days[2].IsInvalid);
        Assert.True(form.HasInvalidDay);
        Assert.False(OpeningHours.IsValid(form.ToPeriods()));
    }

    [Fact]
    public void Times_are_kept_while_always_open_is_on()
    {
        var form = OpeningHoursForm.From(true, [P("Monday", "07:00", "22:00")]);

        Assert.True(form.AlwaysOpen);
        Assert.Equal([P("Monday", "07:00", "22:00")], form.ToPeriods());
    }
}
