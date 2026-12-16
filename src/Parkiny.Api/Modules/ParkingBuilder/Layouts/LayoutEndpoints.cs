using Parkiny.Api.Modules.ParkingBuilder.Parkings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Layouts;

/// <summary>
/// <c>GET/PUT /api/builder/parkings/{id}/levels/{levelId}/layout</c> (contracts/api.md "Layout of a
/// level"; US3). The group requires policy <c>ParkingOwner</c>; a level of another Owner's or an
/// archived parking, or a removed level, is <c>404 not_found</c> (B15).
/// </summary>
public static class LayoutEndpoints
{
    public const string Path = ParkingEndpoints.Path + "/{id:guid}/levels/{levelId:guid}/layout";

    public static RouteGroupBuilder MapLayoutEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet(Path, GetAsync);
        group.MapPut(Path, SaveAsync);
        return group;
    }

    private static async Task<IResult> GetAsync(Guid id, Guid levelId, LayoutService layouts, CancellationToken ct) =>
        await layouts.GetAsync(id, levelId, ct) is { } layout ? Results.Ok(layout) : ParkingAccess.NotFound();

    private static async Task<IResult> SaveAsync(Guid id, Guid levelId, LevelLayout request, LayoutService layouts, CancellationToken ct)
    {
        var result = await layouts.SaveAsync(id, levelId, request, ct);
        return result.Outcome switch
        {
            LayoutOutcome.Done => Results.Ok(result.Layout),
            LayoutOutcome.Invalid => Results.ValidationProblem(result.Errors!, type: ProblemTypes.Validation),
            LayoutOutcome.DuplicateCodes => Conflict(BuilderProblemTypes.DuplicateSpaceCode, result.Codes!),
            LayoutOutcome.SpacesBooked => Conflict(BuilderProblemTypes.SpacesBooked, result.Codes!),
            LayoutOutcome.SpacesBookedOutOfService => Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                type: Parkiny.Shared.Bookings.BookingProblemTypes.SpacesBookedOutOfService,
                extensions: new Dictionary<string, object?> { ["bookings"] = result.Booked }), // 004 FR-022a
            _ => ParkingAccess.NotFound(),
        };
    }

    /// <summary>A <c>409</c> problem with the space codes it is about (contracts/api.md).</summary>
    private static IResult Conflict(string type, IReadOnlyList<string> codes) =>
        Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            type: type,
            extensions: new Dictionary<string, object?> { ["codes"] = codes });
}
