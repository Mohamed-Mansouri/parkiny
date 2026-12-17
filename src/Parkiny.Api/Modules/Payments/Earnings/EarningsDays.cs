using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Payments.Earnings;

/// <summary>
/// The day and month buckets of « Revenus » (005 FR-035, clarification Q4), pure so they are unit-tested apart from
/// the database: an instant belongs to the Tunisia local day (UTC+1, no daylight saving) it falls in, so 23:59 and
/// 00:00 local are two different days, and a month is the days from its 1st 00:00 to the next month's 1st 00:00,
/// local time. Keys are <c>yyyy-MM-dd</c> (a day) and <c>yyyy-MM</c> (a month), so they sort as text.
/// </summary>
public static class EarningsDays
{
    public const int MinYear = 2000;
    public const int MaxYear = 2100;

    /// <summary>The Tunisia day of an instant, as <c>yyyy-MM-dd</c>.</summary>
    public static string DayKey(DateTimeOffset at) => TunisTime.ToLocal(at.UtcDateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The Tunisia month of an instant, as <c>yyyy-MM</c>.</summary>
    public static string MonthKey(DateTimeOffset at) => DayKey(at)[..7];

    /// <summary>The bucket of an instant: its day when a month was chosen, else its month.</summary>
    public static string Key(DateTimeOffset at, bool perDay) => perDay ? DayKey(at) : MonthKey(at);

    /// <summary>True when the year (and the month, if any) can be asked for.</summary>
    public static bool IsValid(int year, int? month) =>
        year is >= MinYear and <= MaxYear && (month is null || month is >= 1 and <= 12);

    /// <summary>The UTC range [from, to) of the chosen month, or of the whole year when no month is given.</summary>
    public static (DateTime FromUtc, DateTime ToUtc) Range(int year, int? month)
    {
        var first = new DateOnly(year, month ?? 1, 1);
        var next = month is null ? first.AddYears(1) : first.AddMonths(1);
        return (TunisTime.DayToUtc(first).FromUtc, TunisTime.DayToUtc(next).FromUtc);
    }
}
