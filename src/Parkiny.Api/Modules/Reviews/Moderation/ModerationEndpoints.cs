using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Moderation;

/// <summary>Moderation endpoints (006 contracts/api.md #16–#19) on the Administrator group; writes carry the <c>feedback-write</c> limiter.</summary>
public static class ModerationEndpoints
{
    public static RouteGroupBuilder MapModerationEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/reviews", async (Guid? parkingId, bool? hidden, bool? aiFlagged, int? page, ModerationService moderation, CancellationToken ct) =>
            Results.Ok(await moderation.ListAsync(parkingId, hidden, page ?? 1, ct, aiFlagged)));
        group.MapPost("/reviews/{id:guid}/hide", async (Guid id, HideReviewRequest? request, ICurrentUser user, ModerationService moderation, CancellationToken ct) =>
            FeedbackProblems.Ok(await moderation.HideAsync(user.UserId!.Value, id, request?.Reason, ct))).RequireRateLimiting(ReviewsModule.WriteLimit);
        group.MapPost("/reviews/{id:guid}/restore", async (Guid id, ICurrentUser user, ModerationService moderation, CancellationToken ct) =>
            FeedbackProblems.Ok(await moderation.RestoreAsync(user.UserId!.Value, id, ct))).RequireRateLimiting(ReviewsModule.WriteLimit);
        group.MapGet("/reviews/{id:guid}/history", async (Guid id, ModerationService moderation, CancellationToken ct) =>
            FeedbackProblems.Ok(await moderation.HistoryAsync(id, ct)));
        return group;
    }
}
