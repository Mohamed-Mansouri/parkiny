using Parkiny.Shared.Core;

namespace Parkiny.Shared.Bookings;

/// <summary>Body of <c>POST /api/bookings/assist</c> (007 data-model.md <c>AssistRequest.sentence</c>).</summary>
public sealed record AssistRequest(string? Sentence);

/// <summary>Reply of <c>GET /api/bookings/assist</c>: false when the assistant is off on the server.</summary>
public sealed record AssistInfo(bool Available);

/// <summary>
/// A suggested place (007 data-model.md <c>AssistSuggestion.place</c>): a published parking (its id, name
/// and position), or the Driver's own position (<see cref="AssistRules.MyPosition"/>, asked by the browser).
/// </summary>
public sealed record AssistPlace(string Kind, Guid? ParkingId = null, string? Name = null, decimal? Lat = null, decimal? Lng = null);

/// <summary>
/// The fields the assistant understood (007 data-model.md <c>AssistSuggestion</c>). Dates <c>yyyy-MM-dd</c>
/// and times <c>HH:mm</c> in Tunisia time; <see cref="Hints"/> holds the fields left empty and why (keys
/// <c>place</c>, <c>date</c>, <c>start</c>, <c>end</c>; codes in <see cref="AssistRules"/>). Only a
/// suggestion: nothing is searched or booked from it.
/// </summary>
public sealed record AssistSuggestion(
    AssistPlace? Place,
    string? StartDate,
    string? Start,
    string? EndDate,
    string? End,
    bool Pmr,
    VehicleType? Vehicle,
    IReadOnlyDictionary<string, string> Hints);

/// <summary>
/// The search's « Recommandé » parking (007 research.md R11): <see cref="Reason"/> is
/// <see cref="AssistRules.ReasonNearest"/> or <see cref="AssistRules.ReasonMostFree"/>; <see cref="PmrFree"/>
/// when « Place PMR » was asked and it has a free PMR space.
/// </summary>
public sealed record Recommendation(Guid ParkingId, string Reason, bool PmrFree);

/// <summary>Codes and limits of the search assistant (007). The client shows <c>Assist_Hint_&lt;code&gt;</c>.</summary>
public static class AssistRules
{
    public const int MaxSentenceLength = 300;

    public const string MyPosition = "myPosition";

    public const string ParkingPlace = "parking";

    // Hint keys (the form's fields).
    public const string PlaceField = "place";
    public const string DateField = "date";
    public const string StartField = "start";
    public const string EndField = "end";

    // Hint codes.
    public const string PlaceUnknown = "place_unknown";
    public const string DayMissing = "day_missing";
    public const string StartMissing = "start_missing";
    public const string EndMissing = "end_missing";
    public const string SlotPast = "slot_past";
    public const string SlotTooFar = "slot_too_far";
    public const string SlotTooLong = "slot_too_long";

    public static readonly IReadOnlyList<string> HintCodes =
        [PlaceUnknown, DayMissing, StartMissing, EndMissing, SlotPast, SlotTooFar, SlotTooLong];

    // Recommendation reasons.
    public const string ReasonNearest = "nearest";
    public const string ReasonMostFree = "most_free";
}
