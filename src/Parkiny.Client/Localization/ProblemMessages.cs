using System.Net;
using Parkiny.Shared.Core;

namespace Parkiny.Client.Localization;

/// <summary>
/// The API sends problem type codes (contracts/api.md), never UI text; the client shows the localized
/// message of each code from <c>UiText</c> (key <c>Problem_&lt;code&gt;</c>).
/// </summary>
public static class ProblemMessages
{
    public const string KeyPrefix = "Problem_";
    public const string UnknownKey = KeyPrefix + "unknown";

    /// <summary>Every problem type the API can send (<see cref="ProblemTypes"/>).</summary>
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
    ];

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
