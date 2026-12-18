using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews;

/// <summary>
/// What an M4 service answers: a value, or one problem (a conflict code, <c>not_found</c>, or <c>invalid</c> with its field
/// codes). The endpoints turn it into the reply of contracts/api.md; no service builds an HTTP answer.
/// </summary>
public sealed record FeedbackResult<T>(T? Value, string? Problem = null, IReadOnlyDictionary<string, string>? Fields = null)
{
    public bool Succeeded => Problem is null;

    public static FeedbackResult<T> Ok(T value) => new(value);

    /// <summary>Not found, or not the caller's: the same answer for both (404).</summary>
    public static FeedbackResult<T> NotFound() => new(default, ProblemTypes.NotFound);

    /// <summary>A rule refusal (409) with its code.</summary>
    public static FeedbackResult<T> Conflict(string code) => new(default, code);

    /// <summary>400 <c>invalid</c>: each wrong field with its code (<see cref="FeedbackProblemTypes.FieldCodes"/>).</summary>
    public static FeedbackResult<T> Invalid(IReadOnlyDictionary<string, string> fields) => new(default, FeedbackProblemTypes.Invalid, fields);
}

/// <summary>The replies of M4's endpoints: problems carry a code, never UI text.</summary>
public static class FeedbackProblems
{
    public static IResult NotFound() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);

    public static IResult Conflict(string code) =>
        Results.Problem(statusCode: StatusCodes.Status409Conflict, type: code);

    /// <summary>400 <c>invalid</c> with <c>errors</c>: field → code.</summary>
    public static IResult Invalid(IReadOnlyDictionary<string, string> fields) =>
        Results.ValidationProblem(fields.ToDictionary(f => f.Key, f => new[] { f.Value }), type: FeedbackProblemTypes.Invalid);

    /// <summary>The reply for a failed <see cref="FeedbackResult{T}"/>.</summary>
    public static IResult From<T>(FeedbackResult<T> failed) => failed.Problem switch
    {
        ProblemTypes.NotFound => NotFound(),
        FeedbackProblemTypes.Invalid => Invalid(failed.Fields ?? new Dictionary<string, string>()),
        { } code => Conflict(code),
        _ => throw new InvalidOperationException("A succeeded result has no problem."),
    };

    /// <summary>200 with the value, or the problem.</summary>
    public static IResult Ok<T>(FeedbackResult<T> result) => result.Succeeded ? Results.Ok(result.Value) : From(result);
}
