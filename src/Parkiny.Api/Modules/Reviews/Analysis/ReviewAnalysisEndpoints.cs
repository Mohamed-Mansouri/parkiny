using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>
/// Calls #24 and #25 of 009 (contracts/api.md) on the Owner group (policy <c>ParkingOwner</c>, so a suspended Owner is refused).
/// The POST carries the <c>feedback-analyze</c> limiter (5 a minute per user); the CSRF header is checked by the app's middleware.
/// Problems carry a code, never UI text.
/// </summary>
public static class ReviewAnalysisEndpoints
{
    public static RouteGroupBuilder MapOwnerAnalysisEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/parkings/{parkingId:guid}/analysis", GetAsync);
        group.MapPost("/parkings/{parkingId:guid}/analysis", RunAsync).RequireRateLimiting(ReviewsModule.AnalyzeLimit);
        return group;
    }

    private static async Task<IResult> GetAsync(Guid parkingId, ReviewAnalysisService analysis, CancellationToken ct) =>
        await analysis.GetStateAsync(parkingId, ct) is { } state ? Results.Ok(state) : FeedbackProblems.NotFound();

    private static async Task<IResult> RunAsync(Guid parkingId, ReviewAnalysisService analysis, CancellationToken ct)
    {
        var result = await analysis.RunAsync(parkingId, ct);
        return result.Outcome switch
        {
            AnalysisOutcome.Done => Results.Ok(result.State),
            AnalysisOutcome.NotFound => FeedbackProblems.NotFound(),
            AnalysisOutcome.Running => FeedbackProblems.Conflict(ReviewAnalysisRules.AnalysisRunning),
            _ => Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, type: ReviewAnalysisRules.NotEnoughReviews),
        };
    }
}
