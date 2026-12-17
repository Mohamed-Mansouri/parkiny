using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Shared.Bookings;

/// <summary>A space as « Choisir pour moi » sees it: its level's position, code, type and service state.</summary>
public readonly record struct PickCandidate(Guid Id, int LevelPosition, string Code, SpaceType Type, bool OutOfService);

/// <summary>
/// Booking rules shared by the server and the booking page (004 spec FR-004, FR-008, FR-010, FR-011;
/// research.md R6, R7), so the summary names the same space the server tries first.
/// </summary>
public static class BookingRules
{
    /// <summary>The most upcoming or current bookings a Driver may hold (FR-009a).</summary>
    public const int MaxActiveBookings = 3;

    /// <summary>Two slots overlap when each starts before the other ends: touching ends don't overlap.</summary>
    public static bool Overlaps(DateTime startA, DateTime endA, DateTime startB, DateTime endB) =>
        startA < endB && startB < endA;

    /// <summary>
    /// « Choisir pour moi »: free, in-service spaces in level order then code order; PMR spaces only when
    /// <paramref name="pmr"/> is on, and then only PMR spaces (FR-008). Electric spaces are open to all.
    /// </summary>
    public static IReadOnlyList<PickCandidate> PickOrder(IEnumerable<PickCandidate> spaces, IReadOnlySet<Guid> taken, bool pmr) =>
        spaces
            .Where(s => !s.OutOfService && !taken.Contains(s.Id) && (s.Type == SpaceType.Pmr) == pmr)
            .OrderBy(s => s.LevelPosition)
            .ThenBy(s => s.Code, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// What a booking is at <paramref name="nowUtc"/> (R7): cancelled; checked in until its end, then
    /// ended; otherwise upcoming, current, or no-show once it is over. Checked in wins over current.
    /// 005: awaiting payment until paid or expired, even after its start (spec edge case, P-0126 M7); expired.
    /// </summary>
    public static BookingStatus StatusAt(BookingState state, DateTime startUtc, DateTime endUtc, DateTime nowUtc) => state switch
    {
        BookingState.Cancelled => BookingStatus.Cancelled,
        BookingState.Pending => BookingStatus.AwaitingPayment,
        BookingState.Expired => BookingStatus.Expired,
        BookingState.CheckedIn => nowUtc < endUtc ? BookingStatus.CheckedIn : BookingStatus.Ended,
        _ when nowUtc < startUtc => BookingStatus.Upcoming,
        _ when nowUtc < endUtc => BookingStatus.Current,
        _ => BookingStatus.NoShow,
    };

    /// <summary>The group of « Mes réservations » (spec US3): checked in during its slot counts as current.</summary>
    public static MyBookingsGroup GroupOf(BookingStatus status) => status switch
    {
        BookingStatus.Upcoming or BookingStatus.AwaitingPayment => MyBookingsGroup.Upcoming,
        BookingStatus.Current or BookingStatus.CheckedIn => MyBookingsGroup.Current,
        _ => MyBookingsGroup.Past,
    };

    /// <summary>
    /// Only an upcoming booking, or one still awaiting payment (005 FR-012), can be cancelled (FR-017, FR-021a).
    /// </summary>
    public static bool CanCancel(BookingStatus status) => status is BookingStatus.Upcoming or BookingStatus.AwaitingPayment;
}

/// <summary>The three groups of « Mes réservations ».</summary>
public enum MyBookingsGroup
{
    Upcoming,
    Current,
    Past,
}
