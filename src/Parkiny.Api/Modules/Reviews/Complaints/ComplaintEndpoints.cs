using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Complaints;

/// <summary>
/// Complaint endpoints (006 contracts/api.md): the Driver's #7–#10, the Owner's #13–#15 and the Administrator's #20–#23. The role
/// of a message is the group's, never the body's. Writes carry the <c>feedback-write</c> limiter.
/// </summary>
public static class ComplaintEndpoints
{
    public static RouteGroupBuilder MapDriverComplaintEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/complaints", async (ICurrentUser user, ComplaintService complaints, CancellationToken ct) =>
            Results.Ok(await complaints.ListMineAsync(user.UserId!.Value, ct)));
        group.MapPost("/bookings/{bookingId:guid}/complaints", async (Guid bookingId, ComplaintRequest? request, ICurrentUser user, ComplaintService complaints, CancellationToken ct) =>
        {
            if (request is null)
            {
                return FeedbackProblems.Invalid(new Dictionary<string, string> { ["description"] = FeedbackProblemTypes.DescriptionLength });
            }

            var result = await complaints.FileAsync(user.UserId!.Value, bookingId, request, ct);
            return result.Succeeded ? Results.Created($"/api/feedback/driver/complaints/{result.Value!.Id}", result.Value) : FeedbackProblems.From(result);
        }).RequireRateLimiting(ReviewsModule.WriteLimit);
        MapShared(group, AuthorRole.Driver);
        return group;
    }

    public static RouteGroupBuilder MapOwnerComplaintEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/parkings/{parkingId:guid}/complaints", async (Guid parkingId, ComplaintStatus? status, int? page, ICurrentUser user, ComplaintService complaints, CancellationToken ct) =>
            FeedbackProblems.Ok(await complaints.ListForParkingAsync(user.UserId!.Value, parkingId, status, page ?? 1, ct)));
        MapShared(group, AuthorRole.Owner);
        return group;
    }

    public static RouteGroupBuilder MapAdminComplaintEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/complaints", async (ComplaintStatus? status, Guid? parkingId, int? page, ComplaintService complaints, CancellationToken ct) =>
            Results.Ok(await complaints.ListAllAsync(status, parkingId, page ?? 1, ct)));
        group.MapPost("/complaints/{id:guid}/status", async (Guid id, SetComplaintStatusRequest? request, ICurrentUser user, ComplaintService complaints, CancellationToken ct) =>
            request is null
                ? FeedbackProblems.Conflict(FeedbackProblemTypes.InvalidTransition)
                : FeedbackProblems.Ok(await complaints.SetStatusAsync(user.UserId!.Value, id, request.Status, ct))).RequireRateLimiting(ReviewsModule.WriteLimit);
        MapShared(group, AuthorRole.Administrator);
        return group;
    }

    /// <summary>The detail and the message call, the same for the three roles (#9/#14/#21 and #10/#15/#22).</summary>
    private static void MapShared(RouteGroupBuilder group, AuthorRole role)
    {
        group.MapGet("/complaints/{id:guid}", async (Guid id, ICurrentUser user, ComplaintService complaints, CancellationToken ct) =>
            FeedbackProblems.Ok(await complaints.GetAsync(new ComplaintViewer(user.UserId!.Value, role), id, ct)));
        group.MapPost("/complaints/{id:guid}/messages", async (Guid id, ComplaintMessageRequest? request, ICurrentUser user, ComplaintService complaints, CancellationToken ct) =>
        {
            var result = await complaints.AddMessageAsync(new ComplaintViewer(user.UserId!.Value, role), id, request ?? new ComplaintMessageRequest(null), ct);
            return result.Succeeded ? Results.Created((string?)null, result.Value) : FeedbackProblems.From(result);
        }).RequireRateLimiting(ReviewsModule.WriteLimit);
    }
}
