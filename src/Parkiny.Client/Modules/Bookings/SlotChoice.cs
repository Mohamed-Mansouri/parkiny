using System.Globalization;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Client.Modules.Bookings;

/// <summary>
/// The slot of the search form (US1, research.md R4, D6): a start date, start and end times on 15-minute
/// steps, and an explicit end date. Changing the start date or a time sets the end date with
/// <see cref="SlotRules.EndDateFor"/> (the next day when the end time is earlier, 23:00 → 01:30); the
/// Driver can still change the end date by hand afterwards. The client only checks that the end is
/// after the start; past, 30-day and 24-hour limits are the server's (its "now" is the reference).
/// </summary>
public sealed class SlotChoice
{
    public const string DateFormat = "yyyy-MM-dd";

    public const string TimeFormat = "HH:mm";

    /// <summary>The 96 times of a day on 15-minute steps, "00:00" to "23:45".</summary>
    public static readonly IReadOnlyList<string> Times =
        [.. Enumerable.Range(0, 24 * 60 / SlotRules.StepMinutes)
            .Select(i => new TimeOnly(0, 0).AddMinutes(i * SlotRules.StepMinutes).ToString(TimeFormat, CultureInfo.InvariantCulture))];

    public DateOnly StartDate { get; private set; }

    public TimeOnly Start { get; private set; }

    public DateOnly EndDate { get; private set; }

    public TimeOnly End { get; private set; }

    /// <summary>
    /// A default slot from the given local time: the next quarter hour plus 15 minutes, for 2 hours.
    /// </summary>
    public static SlotChoice Default(DateTime localNow)
    {
        var rounded = new DateTime(localNow.Year, localNow.Month, localNow.Day, localNow.Hour, 0, 0, DateTimeKind.Unspecified)
            .AddMinutes((localNow.Minute / SlotRules.StepMinutes + 2) * SlotRules.StepMinutes);
        var end = rounded.AddHours(2);
        return new SlotChoice
        {
            StartDate = DateOnly.FromDateTime(rounded),
            Start = TimeOnly.FromDateTime(rounded),
            EndDate = DateOnly.FromDateTime(end),
            End = TimeOnly.FromDateTime(end),
        };
    }

    /// <summary>A slot from the app's URL (same four strings as the API); null when any is unreadable.</summary>
    public static SlotChoice? FromQuery(string? startDate, string? start, string? endDate, string? end) =>
        SlotRules.TryParse(startDate, start, endDate, end, out var slot)
            ? new SlotChoice { StartDate = slot.StartDate, Start = slot.Start, EndDate = slot.EndDate, End = slot.End }
            : null;

    public string StartDateText => StartDate.ToString(DateFormat, CultureInfo.InvariantCulture);

    public string StartText => Start.ToString(TimeFormat, CultureInfo.InvariantCulture);

    public string EndDateText => EndDate.ToString(DateFormat, CultureInfo.InvariantCulture);

    public string EndText => End.ToString(TimeFormat, CultureInfo.InvariantCulture);

    public SlotDto ToDto() => new(StartDateText, StartText, EndDateText, EndText);

    /// <summary>True when the end is after the start (an equal end is refused, D6).</summary>
    public bool EndsAfterStart => EndDate.ToDateTime(End) > StartDate.ToDateTime(Start);

    public void SetStartDate(string? text)
    {
        if (TunisTime.ParseDate(text) is { } date)
        {
            StartDate = date;
            EndDate = SlotRules.EndDateFor(StartDate, Start, End);
        }
    }

    public void SetStart(string? text)
    {
        if (OpeningHours.ParseTime(text) is { } time)
        {
            Start = time;
            EndDate = SlotRules.EndDateFor(StartDate, Start, End);
        }
    }

    public void SetEnd(string? text)
    {
        if (OpeningHours.ParseTime(text) is { } time)
        {
            End = time;
            EndDate = SlotRules.EndDateFor(StartDate, Start, End);
        }
    }

    /// <summary>
    /// 007: the fields of an assistant suggestion, each only when given (<c>yyyy-MM-dd</c> / <c>HH:mm</c>):
    /// start date, start, end time, then an explicit end date last, so a slot across midnight keeps the
    /// suggested end date. Fields not given keep their value.
    /// </summary>
    public void Apply(string? startDate, string? start, string? endDate, string? end)
    {
        SetStartDate(startDate);
        SetStart(start);
        SetEnd(end);
        SetEndDate(endDate);
    }

    /// <summary>The end date by hand (e.g. the next day for an end time equal to the start time, a 24 h booking).</summary>
    public void SetEndDate(string? text)
    {
        if (TunisTime.ParseDate(text) is { } date)
        {
            EndDate = date;
        }
    }
}

/// <summary>How M2's pages write dates, times, distances and opening hours in the current culture.</summary>
public static class BookingText
{
    /// <summary>"lun. 15 déc. 2026, 10:00 – 12:00", or both dates when the slot crosses midnight.</summary>
    public static string Slot(DateOnly startDate, TimeOnly start, DateOnly endDate, TimeOnly end)
    {
        var culture = CultureInfo.CurrentCulture;
        var first = startDate.ToString("ddd d MMM yyyy", culture);
        var startTime = start.ToString(SlotChoice.TimeFormat, CultureInfo.InvariantCulture);
        var endTime = end.ToString(SlotChoice.TimeFormat, CultureInfo.InvariantCulture);
        return startDate == endDate
            ? $"{first}, {startTime} – {endTime}"
            : $"{first}, {startTime} → {endDate.ToString("ddd d MMM", culture)}, {endTime}";
    }

    public static string Slot(SlotChoice slot) => Slot(slot.StartDate, slot.Start, slot.EndDate, slot.End);

    /// <summary>A booking's local times (<c>yyyy-MM-ddTHH:mm</c>, research.md R4).</summary>
    public static string Slot(string startLocal, string endLocal)
    {
        if (!DateTime.TryParseExact(startLocal, TunisTime.LocalFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var s)
            || !DateTime.TryParseExact(endLocal, TunisTime.LocalFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var e))
        {
            return $"{startLocal} – {endLocal}";
        }

        return Slot(DateOnly.FromDateTime(s), TimeOnly.FromDateTime(s), DateOnly.FromDateTime(e), TimeOnly.FromDateTime(e));
    }

    /// <summary>"1,2 km" / "1.2 km" (one decimal under 10 km).</summary>
    public static string Distance(double km) =>
        km < 10 ? km.ToString("0.0", CultureInfo.CurrentCulture) + " km" : km.ToString("0", CultureInfo.CurrentCulture) + " km";

    /// <summary>
    /// Opening hours, one line per period ("Lundi 08:00–20:00"); <paramref name="dayName"/> gives a day's
    /// name from its API name (Monday…).
    /// </summary>
    public static IReadOnlyList<string> Hours(IReadOnlyList<OpeningPeriodDto> periods, Func<string, string> dayName) =>
        [.. periods.Select(p => $"{dayName(p.Day ?? "")} {p.Opens}–{p.Closes}")];
}
