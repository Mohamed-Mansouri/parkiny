using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Parkings;

/// <summary>
/// <c>POST …/levels</c>, <c>PUT …/levels/{levelId}</c>, <c>PUT …/levels/order</c> and
/// <c>DELETE …/levels/{levelId}</c> (contracts/api.md "Levels"; US5). The group requires policy
/// <c>ParkingOwner</c>; another Owner's or an archived parking, or a removed level, is <c>404 not_found</c>.
/// </summary>
public static class LevelEndpoints
{
    public const string Path = ParkingEndpoints.Path + "/{id:guid}/levels";

    public static RouteGroupBuilder MapLevelEndpoints(this RouteGroupBuilder group)
    {
        group.MapPost(Path, AddAsync);
        group.MapPut(Path + "/order", ReorderAsync);
        group.MapPut(Path + "/{levelId:guid}", RenameAsync);
        group.MapDelete(Path + "/{levelId:guid}", DeleteAsync);
        return group;
    }

    private static async Task<IResult> AddAsync(Guid id, LevelNameRequest request, LevelService levels, CancellationToken ct)
    {
        var result = await levels.AddAsync(id, request, ct);
        return result.Outcome == LevelOutcome.Done
            ? Results.Created($"{ParkingBuilderModule.BasePath}{ParkingEndpoints.Path}/{id}", result.Levels![0])
            : ToProblem(result);
    }

    private static async Task<IResult> RenameAsync(Guid id, Guid levelId, LevelNameRequest request, LevelService levels, CancellationToken ct)
    {
        var result = await levels.RenameAsync(id, levelId, request, ct);
        return result.Outcome == LevelOutcome.Done ? Results.Ok(result.Levels![0]) : ToProblem(result);
    }

    private static async Task<IResult> ReorderAsync(Guid id, LevelOrderRequest request, LevelService levels, CancellationToken ct)
    {
        var result = await levels.ReorderAsync(id, request, ct);
        return result.Outcome == LevelOutcome.Done ? Results.Ok(result.Levels) : ToProblem(result);
    }

    private static async Task<IResult> DeleteAsync(Guid id, Guid levelId, LevelService levels, CancellationToken ct)
    {
        var result = await levels.DeleteAsync(id, levelId, ct);
        return result.Outcome == LevelOutcome.Done ? Results.NoContent() : ToProblem(result);
    }

    private static IResult ToProblem(LevelResult result) => result.Outcome switch
    {
        LevelOutcome.Invalid => Results.ValidationProblem(result.Errors!, type: ProblemTypes.Validation),
        LevelOutcome.SpacesBooked => Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            type: BuilderProblemTypes.SpacesBooked,
            extensions: new Dictionary<string, object?> { ["codes"] = result.Codes }),
        _ => ParkingAccess.NotFound(),
    };
}
