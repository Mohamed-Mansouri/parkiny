using Parkiny.Shared.Bookings;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary><see cref="TunisTime"/>: Tunisia wall time ↔ UTC (004 T009, research.md R4, D6).</summary>
public sealed class TunisTimeTests
{
    [Fact]
    public void Local_time_is_utc_plus_one()
    {
        var utc = TunisTime.ToUtc(new DateTime(2026, 12, 20, 10, 0, 0));

        Assert.Equal(new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc), utc);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
    }

    [Fact]
    public void Converting_back_gives_the_same_wall_time_across_midnight()
    {
        var local = new DateTime(2026, 12, 20, 0, 30, 0);

        var utc = TunisTime.ToUtc(local);

        Assert.Equal(new DateTime(2026, 12, 19, 23, 30, 0), utc);
        Assert.Equal(local, TunisTime.ToLocal(utc));
        Assert.Equal(DateTimeKind.Unspecified, TunisTime.ToLocal(utc).Kind);
    }

    [Fact]
    public void A_local_day_is_a_24_hour_utc_range_starting_the_evening_before()
    {
        var (from, to) = TunisTime.DayToUtc(new DateOnly(2026, 12, 20));

        Assert.Equal(new DateTime(2026, 12, 19, 23, 0, 0), from);
        Assert.Equal(new DateTime(2026, 12, 20, 23, 0, 0), to);
    }

    [Fact]
    public void Now_comes_from_the_given_clock()
    {
        var clock = new Parkiny.Tests.Integration.Bookings.TestClock();
        clock.Set(new DateTimeOffset(2026, 12, 14, 23, 15, 0, TimeSpan.Zero));

        Assert.Equal(new DateTime(2026, 12, 15, 0, 15, 0), TunisTime.LocalNow(clock));
    }

    [Fact]
    public void Times_are_written_without_seconds_or_offset()
    {
        Assert.Equal("2026-12-20T23:00", TunisTime.Format(new DateTime(2026, 12, 20, 23, 0, 0)));
        Assert.Equal("2026-12-21T00:00", TunisTime.FormatUtc(new DateTime(2026, 12, 20, 23, 0, 0, DateTimeKind.Utc)));
    }

    [Theory]
    [InlineData("2026-12-20", true)]
    [InlineData(" 2026-12-20 ", true)]
    [InlineData("20/12/2026", false)]
    [InlineData("2026-02-30", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Dates_are_read_as_yyyy_MM_dd_only(string? value, bool readable) =>
        Assert.Equal(readable, TunisTime.ParseDate(value) is not null);
}
