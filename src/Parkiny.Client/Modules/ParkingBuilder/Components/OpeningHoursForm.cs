using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Client.Modules.ParkingBuilder.Components;

/// <summary>One day of the opening hours form: closed, or open from <see cref="Opens"/> to <see cref="Closes"/> ("HH:mm").</summary>
public sealed class OpeningDay(int day)
{
    /// <summary>0–6, Monday = 0.</summary>
    public int Day { get; } = day;

    public bool Open { get; set; }

    public string? Opens { get; set; }

    public string? Closes { get; set; }

    /// <summary>Open with a close time equal to the open time, or a time that isn't "HH:mm" (FR-025).</summary>
    public bool IsInvalid =>
        Open && (OpeningHours.ParseTime(Opens) is not { } opens
                 || OpeningHours.ParseTime(Closes) is not { } closes
                 || opens == closes);

    /// <summary>Open with a close time earlier than the open time: the period ends the next day.</summary>
    public bool CrossesMidnight =>
        Open && OpeningHours.ParseTime(Opens) is { } opens && OpeningHours.ParseTime(Closes) is { } closes && closes < opens;
}

/// <summary>
/// The opening hours being edited (FR-025): "open 24/7", or per day closed or one period. A day's times
/// are kept while it is closed or while 24/7 is on, so switching back restores them; only open days are
/// sent (data-model.md OpeningPeriod: a day without a row is closed).
/// </summary>
public sealed class OpeningHoursForm
{
    /// <summary>Times proposed when a day is opened for the first time.</summary>
    public const string DefaultOpens = "08:00";
    public const string DefaultCloses = "20:00";

    public bool AlwaysOpen { get; set; }

    /// <summary>Monday first.</summary>
    public IReadOnlyList<OpeningDay> Days { get; } = Enumerable.Range(0, 7).Select(d => new OpeningDay(d)).ToList();

    /// <summary>True when an open day is invalid (ignored while 24/7 is on, but still sent, so still checked).</summary>
    public bool HasInvalidDay => Days.Any(d => d.IsInvalid);

    public static OpeningHoursForm From(bool alwaysOpen, IEnumerable<OpeningPeriodDto> periods)
    {
        var form = new OpeningHoursForm { AlwaysOpen = alwaysOpen };
        foreach (var period in periods)
        {
            if (OpeningHours.DayIndex(period.Day) is { } day)
            {
                var row = form.Days[day];
                row.Open = true;
                row.Opens = period.Opens;
                row.Closes = period.Closes;
            }
        }

        return form;
    }

    /// <summary>Opens or closes a day; a day opened for the first time gets <see cref="DefaultOpens"/>–<see cref="DefaultCloses"/>.</summary>
    public void SetOpen(OpeningDay day, bool open)
    {
        day.Open = open;
        if (open && string.IsNullOrWhiteSpace(day.Opens) && string.IsNullOrWhiteSpace(day.Closes))
        {
            day.Opens = DefaultOpens;
            day.Closes = DefaultCloses;
        }
    }

    /// <summary>The periods to send: one per open day, Monday first.</summary>
    public IReadOnlyList<OpeningPeriodDto> ToPeriods() =>
        Days.Where(d => d.Open)
            .Select(d => new OpeningPeriodDto(OpeningHours.DayNames[d.Day], d.Opens?.Trim(), d.Closes?.Trim()))
            .ToList();
}
