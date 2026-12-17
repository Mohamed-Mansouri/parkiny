using System.Net;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;

namespace Parkiny.Client.Localization;

/// <summary>
/// The API sends problem type codes (contracts/api.md), never UI text; the client shows the localized
/// message of each code from <c>UiText</c> (key <c>Problem_&lt;code&gt;</c>).
/// </summary>
public static class ProblemMessages
{
    public const string KeyPrefix = "Problem_";
    public const string UnknownKey = KeyPrefix + "unknown";

    /// <summary>Key prefix of one missing item of a <c>publish_incomplete</c> problem (<see cref="PublishMissing"/>).</summary>
    public const string PublishMissingPrefix = "PublishMissing_";

    /// <summary>Every problem type the API can send (<see cref="ProblemTypes"/>, <see cref="BuilderProblemTypes"/>, <see cref="BookingProblemTypes"/>, <see cref="PaymentProblemTypes"/>).</summary>
    public static readonly IReadOnlyList<string> Codes =
    [
        ProblemTypes.Validation,
        ProblemTypes.Forbidden,
        ProblemTypes.NotFound,
        ProblemTypes.AccountSuspended,
        ProblemTypes.AlreadyOnboarded,
        ProblemTypes.DuplicatePlate,
        ProblemTypes.SelfActionForbidden,
        ProblemTypes.LastAdmin,
        .. BuilderProblemTypes.All,
        .. BookingProblemTypes.All,
        .. PaymentProblemTypes.All,
    ];

    /// <summary>Resource key of one item listed in a <c>publish_incomplete</c> problem's <c>missing</c>.</summary>
    public static string MissingKeyFor(string missingCode) => PublishMissingPrefix + missingCode;

    /// <summary>
    /// The lines shown under a problem's message: for <c>publish_incomplete</c>, one localized line per
    /// known <c>missing</c> item (unknown items are skipped: never show server text); for
    /// <c>spaces_booked</c> and <c>duplicate_space_code</c>, the space codes; for 004's
    /// <c>spaces_booked_out_of_service</c>, each booking (space, date, times). Empty for any other problem.
    /// </summary>
    public static IReadOnlyList<string> ListItems(
        string? problemType,
        IEnumerable<string>? missing,
        IEnumerable<string>? codes,
        Func<string, string> localize,
        IEnumerable<BookedSlotDto>? bookings = null) =>
        problemType switch
        {
            // 004 FR-022a: one line per future booking of the spaces set « Hors service »: space, date and times.
            BookingProblemTypes.SpacesBookedOutOfService => (bookings ?? [])
                .Select(b => $"{b.SpaceCode} · {Modules.Bookings.BookingText.Slot(b.StartLocal, b.EndLocal)}")
                .ToList(),
            BuilderProblemTypes.PublishIncomplete => (missing ?? [])
                .Where(PublishMissing.All.Contains)
                .Select(m => localize(MissingKeyFor(m)))
                .ToList(),
            BuilderProblemTypes.SpacesBooked or BuilderProblemTypes.DuplicateSpaceCode => (codes ?? []).ToList(),
            _ => [],
        };

    /// <summary>Resource key for a problem: its code if known, else from the status, else the generic one.</summary>
    public static string KeyFor(string? problemType, HttpStatusCode status)
    {
        if (problemType is not null && Codes.Contains(problemType))
        {
            return KeyPrefix + problemType;
        }

        return status switch
        {
            HttpStatusCode.BadRequest => KeyPrefix + ProblemTypes.Validation,
            HttpStatusCode.Forbidden => KeyPrefix + ProblemTypes.Forbidden,
            HttpStatusCode.NotFound => KeyPrefix + ProblemTypes.NotFound,
            _ => UnknownKey,
        };
    }
}
