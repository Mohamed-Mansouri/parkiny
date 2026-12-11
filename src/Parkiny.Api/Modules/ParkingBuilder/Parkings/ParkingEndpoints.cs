using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Parkings;

/// <summary>
/// <c>GET/POST /api/builder/parkings</c>, <c>GET/PUT /api/builder/parkings/{id}</c> and
/// <c>POST /api/builder/parkings/{id}/publish</c>, <c>/unpublish</c> and <c>DELETE /api/builder/parkings/{id}</c>
/// (contracts/api.md "Parkings"; US1, US2, US6, US8). The group requires policy <c>ParkingOwner</c>; another Owner's or an archived
/// parking is <c>404 not_found</c> (B15).
/// </summary>
public static class ParkingEndpoints
{
    public const string Path = "/parkings";

    public static RouteGroupBuilder MapParkingEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet(Path, ListAsync);
        group.MapPost(Path, CreateAsync);
        group.MapGet(Path + "/{id:guid}", GetAsync);
        group.MapPut(Path + "/{id:guid}", UpdateAsync);
        group.MapPost(Path + "/{id:guid}/publish", PublishAsync); // US6
        group.MapPost(Path + "/{id:guid}/unpublish", UnpublishAsync); // US8
        group.MapDelete(Path + "/{id:guid}", DeleteAsync); // US8
        return group;
    }

    private static async Task<IResult> UnpublishAsync(Guid id, ParkingService parkings, CancellationToken ct)
    {
        var result = await parkings.UnpublishAsync(id, ct);
        return result.Outcome == ParkingOutcome.Done ? Results.Ok(result.Parking) : ToProblem(result);
    }

    private static async Task<IResult> DeleteAsync(Guid id, ParkingService parkings, CancellationToken ct)
    {
        var outcome = await parkings.DeleteAsync(id, ct);
        return outcome == ParkingOutcome.Done ? Results.NoContent() : ToProblem(new ParkingResult(outcome));
    }

    private static async Task<IResult> PublishAsync(Guid id, ParkingService parkings, CancellationToken ct)
    {
        var result = await parkings.PublishAsync(id, ct);
        return result.Outcome == ParkingOutcome.Done ? Results.Ok(result.Parking) : ToProblem(result);
    }

    private static async Task<IResult> ListAsync(ParkingService parkings, CancellationToken ct) =>
        Results.Ok(await parkings.ListAsync(ct));

    private static async Task<IResult> CreateAsync(
        CreateParkingRequest request, ICurrentUser user, ParkingService parkings, CancellationToken ct)
    {
        var result = await parkings.CreateAsync(user.UserId!.Value, request, ct);
        return result.Outcome == ParkingOutcome.Done
            ? Results.Created($"{ParkingBuilderModule.BasePath}{Path}/{result.Parking!.Id}", result.Parking)
            : ToProblem(result);
    }

    private static async Task<IResult> GetAsync(Guid id, ParkingService parkings, CancellationToken ct) =>
        await parkings.GetAsync(id, ct) is { } parking ? Results.Ok(parking) : ParkingAccess.NotFound();

    private static async Task<IResult> UpdateAsync(Guid id, SaveParkingRequest request, ParkingService parkings, CancellationToken ct)
    {
        var result = await parkings.UpdateAsync(id, request, ct);
        return result.Outcome == ParkingOutcome.Done ? Results.Ok(result.Parking) : ToProblem(result);
    }

    private static IResult ToProblem(ParkingResult result) => result.Outcome switch
    {
        ParkingOutcome.Invalid => Results.ValidationProblem(result.Errors!, type: ProblemTypes.Validation),
        ParkingOutcome.Incomplete => Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            type: BuilderProblemTypes.PublishIncomplete,
            extensions: new Dictionary<string, object?> { ["missing"] = result.Missing }),
        ParkingOutcome.HasFutureBookings => Conflict(BuilderProblemTypes.HasFutureBookings),
        ParkingOutcome.NotPublished => Conflict(BuilderProblemTypes.NotPublished),
        ParkingOutcome.Published => Conflict(BuilderProblemTypes.ParkingPublished),
        _ => ParkingAccess.NotFound(),
    };

    private static IResult Conflict(string type) => Results.Problem(statusCode: StatusCodes.Status409Conflict, type: type);
}
