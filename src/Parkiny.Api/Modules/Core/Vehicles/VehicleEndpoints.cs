using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Vehicles;

/// <summary>
/// <c>GET/POST /api/core/me/vehicles</c>, <c>PUT/DELETE /api/core/me/vehicles/{id}</c> (contracts/api.md
/// "My vehicles", tasks.md T059). Policy <c>Driver</c>: an active user holding the Driver role, and only
/// their own vehicles (FR-024).
/// </summary>
public static class VehicleEndpoints
{
    public const string BasePath = "/api/core/me/vehicles";

    public static IEndpointRouteBuilder MapVehicleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(BasePath).RequireAuthorization(Policies.Driver);
        group.MapGet("", ListAsync);
        group.MapPost("", CreateAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);
        return endpoints;
    }

    private static async Task<IResult> ListAsync(ICurrentUser user, IVehicleService vehicles, CancellationToken cancellationToken) =>
        Results.Ok(await vehicles.GetForDriverAsync(user.UserId!.Value, cancellationToken));

    private static async Task<IResult> CreateAsync(
        SaveVehicleRequest request, ICurrentUser user, IVehicleService vehicles, CancellationToken cancellationToken)
    {
        var result = await vehicles.CreateAsync(user.UserId!.Value, request, cancellationToken);
        return result.Outcome == VehicleOutcome.Saved
            ? Results.Created($"{BasePath}/{result.Vehicle!.Id}", result.Vehicle)
            : ToProblem(result);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id, SaveVehicleRequest request, ICurrentUser user, IVehicleService vehicles, CancellationToken cancellationToken)
    {
        var result = await vehicles.UpdateAsync(user.UserId!.Value, id, request, cancellationToken);
        return result.Outcome == VehicleOutcome.Saved ? Results.Ok(result.Vehicle) : ToProblem(result);
    }

    private static async Task<IResult> DeleteAsync(Guid id, ICurrentUser user, IVehicleService vehicles, CancellationToken cancellationToken) =>
        await vehicles.DeleteAsync(user.UserId!.Value, id, cancellationToken) ? Results.NoContent() : NotFound();

    private static IResult ToProblem(VehicleResult result) => result.Outcome switch
    {
        VehicleOutcome.Invalid => Results.ValidationProblem(result.Errors!, type: ProblemTypes.Validation),
        VehicleOutcome.DuplicatePlate => Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            type: ProblemTypes.DuplicatePlate,
            title: "This licence plate is already in your list."),
        _ => NotFound(),
    };

    // Also for a vehicle of another user: never tell whether it exists (contracts/api.md).
    private static IResult NotFound() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound);
}
