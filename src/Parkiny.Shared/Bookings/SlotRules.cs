using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Shared.Bookings;

/// <summary>
/// A slot in Tunisia wall time with an explicit start and end date (004 research.md R4, D6).
/// </summary>
public readonly record struct LocalSlot(DateOnly StartDate, TimeOnly Start, DateOnly EndDate, TimeOnly End)
{
    public DateTime StartLocal => StartDate.ToDateTime(Start);

    public DateTime EndLocal => EndDate.ToDateTime(End);

    public TimeSpan Length => EndLocal - StartLocal;
}

/// <summary>Why a slot is refused (<see cref="SlotRules.Check"/>), in the order the checks run.</summary>
public enum SlotError
{
    None,

    /// <summary>Unreadable, not on 15-minute steps, or the end is not after the start (<c>validation</c>).</summary>
    Invalid,

    /// <summary>Starts now or in the past (<c>slot_past</c>).</summary>
    Past,

    /// <summary>Starts more than 30 days from now (<c>slot_too_far</c>).</summary>
    TooFar,

    /// <summary>Lasts more than 24 hours (<c>slot_too_long</c>).</summary>
    TooLong,
}

/// <summary>
/// Slot rules (spec FR-009, data-model.md <c>Booking.StartUtc</c> / <c>Booking.EndUtc</c>): 15-minute
/// steps; the end after the start (an end equal to the start is refused, like M1's opening hours); at
/// most 24 hours, a 24-hour booking having the next day as end date; a start in the future and at most
/// 30 days ahead. Shared by the search form and the server; "now" is always the server's.
/// </summary>
public static class SlotRules
{
    public const int StepMinutes = 15;

    public const int MaxHours = 24;

    public const int MaxDaysAhead = 30;

    /// <summary>Reads a slot from the API's four strings (<c>yyyy-MM-dd</c>, <c>HH:mm</c>); false when any is unreadable.</summary>
    public static bool TryParse(string? startDate, string? start, string? endDate, string? end, out LocalSlot slot)
    {
        slot = default;
        if (TunisTime.ParseDate(startDate) is not { } sd
            || OpeningHours.ParseTime(start) is not { } st
            || TunisTime.ParseDate(endDate) is not { } ed
            || OpeningHours.ParseTime(end) is not { } et)
        {
            return false;
        }

        slot = new LocalSlot(sd, st, ed, et);
        return true;
    }

    /// <summary>The first rule the slot breaks, given Tunisia's local "now"; <see cref="SlotError.None"/> when it is valid.</summary>
    public static SlotError Check(LocalSlot slot, DateTime localNow)
    {
        if (!OnStep(slot.Start) || !OnStep(slot.End) || slot.EndLocal <= slot.StartLocal)
        {
            return SlotError.Invalid;
        }

        if (slot.StartLocal <= localNow)
        {
            return SlotError.Past;
        }

        if (slot.StartLocal > localNow.AddDays(MaxDaysAhead))
        {
            return SlotError.TooFar;
        }

        return slot.Length > TimeSpan.FromHours(MaxHours) ? SlotError.TooLong : SlotError.None;
    }

    /// <summary>
    /// The form's end date: the start date, or the next day when the end time is earlier than the start
    /// time (23:00 → 01:30). An end time equal to the start time keeps the start date, so the slot is
    /// refused until the Driver picks the next day on purpose (D6).
    /// </summary>
    public static DateOnly EndDateFor(DateOnly startDate, TimeOnly start, TimeOnly end) =>
        end < start ? startDate.AddDays(1) : startDate;

    /// <summary>The API problem code of an error (<c>validation</c> for <see cref="SlotError.Invalid"/>); null for none.</summary>
    public static string? ProblemType(SlotError error) => error switch
    {
        SlotError.Invalid => Core.ProblemTypes.Validation,
        SlotError.Past => BookingProblemTypes.SlotPast,
        SlotError.TooFar => BookingProblemTypes.SlotTooFar,
        SlotError.TooLong => BookingProblemTypes.SlotTooLong,
        _ => null,
    };

    private static bool OnStep(TimeOnly time) => time.Second == 0 && time.Millisecond == 0 && time.Minute % StepMinutes == 0;
}
