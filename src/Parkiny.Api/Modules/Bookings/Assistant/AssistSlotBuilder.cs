using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>
/// Days said in the sentence → dates, from the server's clock in Tunisia (007 FR-005, clarification 1,
/// research.md R6).
/// </summary>
public static class DayResolver
{
    public const string Today = "today";
    public const string Tomorrow = "tomorrow";
    public const string AfterTomorrow = "after_tomorrow";

    /// <summary>
    /// <c>today</c>, <c>tomorrow</c>, <c>after_tomorrow</c>; a weekday is the next such day <b>after</b> today
    /// (1–7 days ahead); a date <c>yyyy-MM-dd</c> already past moves to the next year. Null otherwise.
    /// </summary>
    public static DateOnly? Resolve(string? day, DateOnly today)
    {
        switch (day?.Trim().ToLowerInvariant())
        {
            case null:
                return null;
            case Today:
                return today;
            case Tomorrow:
                return today.AddDays(1);
            case AfterTomorrow:
                return today.AddDays(2);
        }

        if (Enum.TryParse<DayOfWeek>(day.Trim(), ignoreCase: true, out var weekday) && !int.TryParse(day, out _))
        {
            var ahead = ((int)weekday - (int)today.DayOfWeek + 7) % 7;
            return today.AddDays(ahead == 0 ? 7 : ahead);
        }

        if (TunisTime.ParseDate(day) is { } date)
        {
            return date < today ? date.AddYears(1) : date;
        }

        return null;
    }
}

/// <summary>The slot fields of a suggestion, each null when left empty, and the hints of the empty ones.</summary>
public sealed record AssistSlot(DateOnly? StartDate, TimeOnly? Start, DateOnly? EndDate, TimeOnly? End, IReadOnlyDictionary<string, string> Hints)
{
    public bool HasAny => StartDate is not null || Start is not null || EndDate is not null || End is not null;
}

/// <summary>
/// Builds the slot of a suggestion (007 FR-006, FR-007, research.md R6): times rounded to 15 minutes, the
/// end from the end time or the duration (the next day when earlier than the start), and 004's limits
/// (<see cref="SlotRules"/>): a field that breaks one is left empty with its hint.
/// </summary>
public static class AssistSlotBuilder
{
    public static AssistSlot Build(AssistantAnswer answer, DateTime localNow)
    {
        var today = DateOnly.FromDateTime(localNow);
        var hints = new Dictionary<string, string>();
        var start = Round(answer.Start);
        var endTime = Round(answer.End);
        var date = DayResolver.Resolve(answer.Day, today);

        // No day said but a time: today when that time is still ahead, else tomorrow.
        if (date is null && answer.Day is null && start is { } s)
        {
            date = today.ToDateTime(s) > localNow ? today : today.AddDays(1);
        }

        // The end needs a full start; an end time alone is kept as a time.
        DateTime? startLocal = date is { } d && start is { } st ? d.ToDateTime(st) : null;
        DateTime? endLocal = null;
        TimeOnly? endOnly = null;
        if (startLocal is { } from)
        {
            if (endTime is { } et)
            {
                var end = SlotRules.EndDateFor(date!.Value, start!.Value, et).ToDateTime(et);
                endLocal = end > from ? end : null; // an end equal to the start is not understood
            }
            else if (answer.DurationMinutes is { } minutes)
            {
                endLocal = from.AddMinutes(Math.Max(SlotRules.StepMinutes, RoundMinutes(minutes)));
            }
        }
        else
        {
            endOnly = endTime;
        }

        // 004's limits (SlotRules): a start already past, more than 30 days ahead, longer than 24 h.
        if (startLocal is { } begin && begin <= localNow)
        {
            hints[AssistRules.StartField] = AssistRules.SlotPast;
            (start, startLocal, endLocal, endOnly) = (null, null, null, null);
        }

        if (startLocal is { } b && endLocal is { } e && e - b > TimeSpan.FromHours(SlotRules.MaxHours))
        {
            hints[AssistRules.EndField] = AssistRules.SlotTooLong;
            endLocal = null;
        }

        if (date is { } day && day.ToDateTime(start ?? TimeOnly.MinValue) > localNow.AddDays(SlotRules.MaxDaysAhead))
        {
            hints[AssistRules.DateField] = AssistRules.SlotTooFar;
            date = null; // the times are kept
        }

        var slot = new AssistSlot(
            StartDate: date,
            Start: start,
            EndDate: date is not null && endLocal is { } ed ? DateOnly.FromDateTime(ed) : null,
            End: endLocal is { } el ? TimeOnly.FromDateTime(el) : endOnly,
            Hints: hints);

        if (slot.StartDate is null)
        {
            hints.TryAdd(AssistRules.DateField, AssistRules.DayMissing);
        }

        if (slot.Start is null)
        {
            hints.TryAdd(AssistRules.StartField, AssistRules.StartMissing);
        }

        if (slot.End is null)
        {
            hints.TryAdd(AssistRules.EndField, AssistRules.EndMissing);
        }

        return slot;
    }

    /// <summary>A time rounded to the nearest 15 minutes (23:53 → 00:00).</summary>
    public static TimeOnly? Round(TimeOnly? time) =>
        time is { } t ? new TimeOnly(0, 0).AddMinutes(RoundMinutes((t.Hour * 60) + t.Minute)) : null;

    private static int RoundMinutes(int minutes) =>
        (int)Math.Round(minutes / (double)SlotRules.StepMinutes, MidpointRounding.AwayFromZero) * SlotRules.StepMinutes;
}
