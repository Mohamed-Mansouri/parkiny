using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Bookings;

/// <summary>M2's problem replies: a code, never UI text (004 contracts/api.md).</summary>
public static class BookingProblems
{
    public static IResult NotFound() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);

    public static IResult Validation(params string[] fields) =>
        Results.ValidationProblem(fields.ToDictionary(f => f, f => new[] { "invalid" }), type: ProblemTypes.Validation);

    /// <summary>A refused slot: <c>validation</c> on the slot fields, or <c>slot_past</c> / <c>slot_too_far</c> / <c>slot_too_long</c>.</summary>
    public static IResult Slot(SlotError error) => error == SlotError.Invalid
        ? Validation("startDate", "start", "endDate", "end")
        : Conflict(SlotRules.ProblemType(error)!, StatusCodes.Status400BadRequest);

    /// <summary>A rule refusal with its code (409 unless told otherwise).</summary>
    public static IResult Conflict(string type, int status = StatusCodes.Status409Conflict) =>
        Results.Problem(statusCode: status, type: type);

    /// <summary>The slot of a query string or body, checked against the server's "now".</summary>
    public static (LocalSlot Slot, SlotError Error) ReadSlot(string? startDate, string? start, string? endDate, string? end, TimeProvider time) =>
        SlotRules.TryParse(startDate, start, endDate, end, out var slot)
            ? (slot, SlotRules.Check(slot, TunisTime.LocalNow(time)))
            : (default, SlotError.Invalid);
}
