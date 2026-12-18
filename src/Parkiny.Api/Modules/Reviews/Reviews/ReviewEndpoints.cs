using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Reviews;

/// <summary>
/// Review endpoints (006 contracts/api.md): the public list (#1, any signed-in active user) and the Driver's calls #2–#6.
/// Writes carry the <c>feedback-write</c> limiter; the CSRF header is checked for every write by the app's middleware.
/// </summary>
public static class ReviewEndpoints
{
    /// <summary>#1: <c>GET /api/feedback/parkings/{parkingId}/reviews?stars=&amp;page=</c>.</summary>
    public static RouteGroupBuilder MapPublicReviewEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/parkings/{parkingId:guid}/reviews", GetPublicAsync);
        return group;
    }

    /// <summary>#2–#6 under <c>/api/feedback/driver</c> (policy <c>Driver</c>).</summary>
    public static RouteGroupBuilder MapDriverReviewEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/reviews", GetMineAsync);
        group.MapPost("/bookings/{bookingId:guid}/review", CreateAsync).RequireRateLimiting(ReviewsModule.WriteLimit);
        group.MapPut("/reviews/{id:guid}", EditAsync).RequireRateLimiting(ReviewsModule.WriteLimit);
        group.MapDelete("/reviews/{id:guid}", DeleteAsync).RequireRateLimiting(ReviewsModule.WriteLimit);
        group.MapGet("/booking-states", GetBookingStatesAsync);
        return group;
    }

    /// <summary>#11 and #12 under <c>/api/feedback/owner</c> (policy <c>ParkingOwner</c>).</summary>
    public static RouteGroupBuilder MapOwnerReviewEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/parkings", async (ICurrentUser user, ReviewService reviews, CancellationToken ct) =>
            Results.Ok(await reviews.GetOwnerParkingsAsync(user.UserId!.Value, ct)));
        group.MapPut("/reviews/{id:guid}/reply", ReplyAsync).RequireRateLimiting(ReviewsModule.WriteLimit);
        return group;
    }

    private static async Task<IResult> ReplyAsync(Guid id, ReplyRequest? request, ICurrentUser user, ReviewService reviews, CancellationToken ct) =>
        FeedbackProblems.Ok(await reviews.ReplyAsync(user.UserId!.Value, id, request ?? new ReplyRequest(null), ct));

    private static async Task<IResult> GetPublicAsync(Guid parkingId, int? stars, int? page, ReviewService reviews, CancellationToken ct) =>
        FeedbackProblems.Ok(await reviews.GetPublicAsync(parkingId, stars, page ?? 1, ct));

    private static async Task<IResult> GetMineAsync(ICurrentUser user, ReviewService reviews, CancellationToken ct) =>
        Results.Ok(await reviews.GetMineAsync(user.UserId!.Value, ct));

    private static async Task<IResult> CreateAsync(Guid bookingId, ReviewRequest? request, ICurrentUser user, ReviewService reviews, CancellationToken ct)
    {
        if (request is null)
        {
            return FeedbackProblems.Invalid(new Dictionary<string, string> { ["stars"] = FeedbackProblemTypes.StarsRange });
        }

        var result = await reviews.CreateAsync(user.UserId!.Value, bookingId, request, ct);
        return result.Succeeded ? Results.Created($"/api/feedback/driver/reviews/{result.Value!.Id}", result.Value) : FeedbackProblems.From(result);
    }

    private static async Task<IResult> EditAsync(Guid id, ReviewRequest? request, ICurrentUser user, ReviewService reviews, CancellationToken ct)
    {
        if (request is null)
        {
            return FeedbackProblems.Invalid(new Dictionary<string, string> { ["stars"] = FeedbackProblemTypes.StarsRange });
        }

        return FeedbackProblems.Ok(await reviews.EditAsync(user.UserId!.Value, id, request, ct));
    }

    private static async Task<IResult> DeleteAsync(Guid id, ICurrentUser user, ReviewService reviews, CancellationToken ct)
    {
        var result = await reviews.DeleteAsync(user.UserId!.Value, id, ct);
        return result.Succeeded ? Results.NoContent() : FeedbackProblems.From(result);
    }

    /// <summary>#6: <c>?ids=a,b,…</c> (at most 50); an id that is not a GUID is a 400.</summary>
    private static async Task<IResult> GetBookingStatesAsync(string? ids, ICurrentUser user, ReviewService reviews, CancellationToken ct)
    {
        var parts = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var parsed = new List<Guid>(parts.Length);
        foreach (var part in parts)
        {
            if (!Guid.TryParse(part, out var id))
            {
                return FeedbackProblems.Invalid(new Dictionary<string, string> { ["ids"] = FeedbackProblemTypes.Invalid });
            }

            parsed.Add(id);
        }

        return FeedbackProblems.Ok(await reviews.GetBookingStatesAsync(user.UserId!.Value, parsed, ct));
    }
}
