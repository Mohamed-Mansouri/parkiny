using System.Globalization;

namespace Parkiny.Shared.ParkingBuilder;

/// <summary>
/// One opening period, parsed: <paramref name="Day"/> is 0–6 with Monday = 0 (data-model.md
/// <c>OpeningPeriod.DayOfWeek</c>). <paramref name="Closes"/> earlier than <paramref name="Opens"/> means the
/// period ends the next day.
/// </summary>
public readonly record struct DayPeriod(int Day, TimeOnly Opens, TimeOnly Closes)
{
    /// <summary>True when the period ends after midnight (18:00–02:00).</summary>
    public bool CrossesMidnight => Closes < Opens;
}

/// <summary>
/// Opening hours (FR-025, research.md B10): "open 24/7", or per day of the week one period or closed. A
/// period may cross midnight; a close time equal to the open time is invalid. Shared by the details form,
/// the API and M2 (contracts/services.md), so the midnight rule is applied the same way everywhere.
/// </summary>
public static class OpeningHours
{
    /// <summary>Day names used in the API, Monday first (index = <see cref="DayPeriod.Day"/>).</summary>
    public static readonly IReadOnlyList<string> DayNames =
        ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    /// <summary>Time format of <c>opens</c> and <c>closes</c> in the API.</summary>
    public const string TimeFormat = "HH:mm";

    /// <summary>
    /// Parses the periods of a request. False when a day name or time is unreadable, a close time equals
    /// its open time, or a day has more than one period. A null list means no period (closed every day).
    /// </summary>
    public static bool TryParse(IReadOnlyList<OpeningPeriodDto>? periods, out IReadOnlyList<DayPeriod> parsed)
    {
        var result = new List<DayPeriod>();
        parsed = result;
        foreach (var period in periods ?? [])
        {
            if (period is null
                || DayIndex(period.Day) is not { } day
                || ParseTime(period.Opens) is not { } opens
                || ParseTime(period.Closes) is not { } closes
                || opens == closes
                || result.Any(p => p.Day == day))
            {
                parsed = [];
                return false;
            }

            result.Add(new DayPeriod(day, opens, closes));
        }

        result.Sort((a, b) => a.Day.CompareTo(b.Day));
        return true;
    }

    /// <summary>True when the periods are valid (see <see cref="TryParse"/>).</summary>
    public static bool IsValid(IReadOnlyList<OpeningPeriodDto>? periods) => TryParse(periods, out _);

    /// <summary>The API form of a parsed period.</summary>
    public static OpeningPeriodDto ToDto(DayPeriod period) =>
        new(DayNames[period.Day], FormatTime(period.Opens), FormatTime(period.Closes));

    /// <summary>"HH:mm", as the API and the time inputs use it.</summary>
    public static string FormatTime(TimeOnly time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>0–6 (Monday = 0) for an English day name, case-insensitive; null otherwise.</summary>
    public static int? DayIndex(string? name)
    {
        for (var i = 0; i < DayNames.Count; i++)
        {
            if (string.Equals(DayNames[i], name?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>A time written "HH:mm" (00:00–23:59); null otherwise.</summary>
    public static TimeOnly? ParseTime(string? value) =>
        TimeOnly.TryParseExact(value?.Trim(), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;

    /// <summary>Monday = 0 … Sunday = 6, from .NET's <see cref="DayOfWeek"/> (where Sunday = 0).</summary>
    public static int DayIndex(DayOfWeek day) => ((int)day + 6) % 7;

    /// <summary>
    /// Whether the parking is open at a local date and time. A period that crosses midnight covers the
    /// next morning until its close time, whatever the next day's own hours say (confirmed by Med):
    /// Friday 18:00–02:00 means open on Saturday until 02:00.
    /// </summary>
    public static bool IsOpen(bool alwaysOpen, IEnumerable<DayPeriod> periods, DateTime at)
    {
        if (alwaysOpen)
        {
            return true;
        }

        var day = DayIndex(at.DayOfWeek);
        var previous = (day + 6) % 7;
        var time = TimeOnly.FromDateTime(at);

        foreach (var period in periods)
        {
            if (period.Day == day && time >= period.Opens && (period.CrossesMidnight || time < period.Closes))
            {
                return true;
            }

            if (period.Day == previous && period.CrossesMidnight && time < period.Closes)
            {
                return true;
            }
        }

        return false;
    }
}
