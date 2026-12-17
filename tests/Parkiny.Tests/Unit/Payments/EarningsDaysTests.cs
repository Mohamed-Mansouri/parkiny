using Parkiny.Api.Modules.Payments.Earnings;

namespace Parkiny.Tests.Unit.Payments;

/// <summary>
/// <see cref="EarningsDays"/> (005 T049; FR-035; clarification Q4): the Tunisia (UTC+1) day and month an instant
/// belongs to, the UTC range of a month or a year, and what can be asked for.
/// </summary>
public sealed class EarningsDaysTests
{
    private static DateTimeOffset Utc(int month, int day, int hour, int minute = 0, int second = 0, int year = 2026) =>
        new(year, month, day, hour, minute, second, TimeSpan.Zero);

    [Theory]
    [InlineData(12, 14, 22, 59, 59, "2026-12-14")] // 23:59:59 in Tunisia
    [InlineData(12, 14, 23, 0, 0, "2026-12-15")] // 00:00:00 in Tunisia
    [InlineData(12, 15, 0, 0, 0, "2026-12-15")]
    [InlineData(12, 15, 22, 59, 59, "2026-12-15")]
    [InlineData(12, 31, 22, 59, 59, "2026-12-31")]
    [InlineData(12, 31, 23, 0, 0, "2027-01-01")]
    public void An_instant_belongs_to_its_tunisia_day(int month, int day, int hour, int minute, int second, string expected) =>
        Assert.Equal(expected, EarningsDays.DayKey(Utc(month, day, hour, minute, second)));

    [Theory]
    [InlineData(11, 30, 22, 59, "2026-11")] // 23:59 on 30 November in Tunisia
    [InlineData(11, 30, 23, 0, "2026-12")] // 00:00 on 1 December in Tunisia
    [InlineData(12, 31, 22, 59, "2026-12")]
    [InlineData(2, 28, 23, 0, "2026-03")]
    public void An_instant_belongs_to_its_tunisia_month(int month, int day, int hour, int minute, string expected) =>
        Assert.Equal(expected, EarningsDays.MonthKey(Utc(month, day, hour, minute)));

    [Fact]
    public void A_refund_on_another_day_than_its_payment_falls_in_another_bucket()
    {
        var paid = Utc(11, 30, 12, 0);
        var refunded = Utc(11, 30, 23, 30); // already 1 December in Tunisia

        Assert.Equal("2026-11-30", EarningsDays.Key(paid, perDay: true));
        Assert.Equal("2026-12-01", EarningsDays.Key(refunded, perDay: true));
        Assert.Equal("2026-11", EarningsDays.Key(paid, perDay: false));
        Assert.Equal("2026-12", EarningsDays.Key(refunded, perDay: false));
    }

    [Fact]
    public void A_month_runs_from_its_first_midnight_to_the_next_months_in_tunisia_time()
    {
        var (from, to) = EarningsDays.Range(2026, 12);

        Assert.Equal(new DateTime(2026, 11, 30, 23, 0, 0, DateTimeKind.Utc), from);
        Assert.Equal(new DateTime(2026, 12, 31, 23, 0, 0, DateTimeKind.Utc), to);
    }

    [Fact]
    public void A_year_runs_from_the_first_of_january_to_the_next_one()
    {
        var (from, to) = EarningsDays.Range(2026, null);

        Assert.Equal(new DateTime(2025, 12, 31, 23, 0, 0, DateTimeKind.Utc), from);
        Assert.Equal(new DateTime(2026, 12, 31, 23, 0, 0, DateTimeKind.Utc), to);
    }

    [Fact]
    public void February_has_its_leap_day()
    {
        Assert.Equal(new DateTime(2028, 2, 29, 23, 0, 0, DateTimeKind.Utc), EarningsDays.Range(2028, 2).ToUtc);
        Assert.Equal(new DateTime(2027, 2, 28, 23, 0, 0, DateTimeKind.Utc), EarningsDays.Range(2027, 2).ToUtc);
    }

    [Theory]
    [InlineData(2026, null, true)]
    [InlineData(2026, 1, true)]
    [InlineData(2026, 12, true)]
    [InlineData(2026, 0, false)]
    [InlineData(2026, 13, false)]
    [InlineData(1999, null, false)]
    [InlineData(2101, 5, false)]
    [InlineData(2000, 1, true)]
    [InlineData(2100, 12, true)]
    public void Only_a_sensible_year_and_month_can_be_asked_for(int year, int? month, bool valid) =>
        Assert.Equal(valid, EarningsDays.IsValid(year, month));
}
