namespace Parkiny.Shared.Bookings;

/// <summary>
/// M2's problem type codes (004 contracts/api.md). The client shows <c>Problem_&lt;code&gt;</c> from
/// <c>UiText</c>; the shared codes (<c>validation</c>, <c>not_found</c>…) are in <see cref="Core.ProblemTypes"/>.
/// </summary>
public static class BookingProblemTypes
{
    public const string SlotPast = "slot_past";
    public const string SlotTooFar = "slot_too_far";
    public const string SlotTooLong = "slot_too_long";
    public const string OutsideOpeningHours = "outside_opening_hours";
    public const string ParkingUnavailable = "parking_unavailable";
    public const string SpaceTaken = "space_taken";
    public const string SpaceUnavailable = "space_unavailable";
    public const string VehicleBusy = "vehicle_busy";
    public const string BookingLimit = "booking_limit";
    public const string NoSpaceFits = "no_space_fits";
    public const string PmrCardRequired = "pmr_card_required";
    public const string NotCancellable = "not_cancellable";
    public const string CheckInNotOpen = "checkin_not_open";
    public const string CheckInClosed = "checkin_closed";
    public const string AlreadyCheckedIn = "already_checked_in";
    public const string BookingCancelled = "booking_cancelled";
    public const string DriverSuspended = "driver_suspended";
    public const string TooManyRequests = "too_many_requests";

    /// <summary>M1's refusal when a save sets « Hors service » on spaces with future bookings (FR-022a).</summary>
    public const string SpacesBookedOutOfService = "spaces_booked_out_of_service";

    /// <summary>007: this Driver already has an analysis running (409).</summary>
    public const string AssistRunning = "assist_running";

    /// <summary>007: the assistant's answer gave nothing usable (422).</summary>
    public const string AssistNotUnderstood = "assist_not_understood";

    /// <summary>007: the assistant is off, failed, or busy for everyone (503).</summary>
    public const string AssistUnavailable = "assist_unavailable";

    /// <summary>007: no answer within the server limit (504).</summary>
    public const string AssistTimeout = "assist_timeout";

    public static readonly IReadOnlyList<string> All =
    [
        SlotPast, SlotTooFar, SlotTooLong, OutsideOpeningHours, ParkingUnavailable, SpaceTaken, SpaceUnavailable,
        VehicleBusy, BookingLimit, NoSpaceFits, PmrCardRequired, NotCancellable, CheckInNotOpen, CheckInClosed,
        AlreadyCheckedIn, BookingCancelled, DriverSuspended, TooManyRequests, SpacesBookedOutOfService,
        AssistRunning, AssistNotUnderstood, AssistUnavailable, AssistTimeout,
    ];
}
