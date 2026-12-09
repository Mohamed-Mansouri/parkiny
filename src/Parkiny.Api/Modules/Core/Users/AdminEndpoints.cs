using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Users;

/// <summary>
/// <c>GET /api/core/admin/users</c>, <c>PUT …/{id}/roles</c>, <c>POST …/{id}/suspend</c>,
/// <c>POST …/{id}/reactivate</c> (contracts/api.md "Administration", tasks.md T066). Policy
/// <c>Administrator</c>: an active user holding the Administrator role.
/// </summary>
public static class AdminEndpoints
{
    public const string UsersPath = "/api/core/admin/users";

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(UsersPath).RequireAuthorization(Policies.Administrator);
        group.MapGet("", SearchAsync);
        group.MapPut("/{id:guid}/roles", SetRolesAsync);
        group.MapPost("/{id:guid}/suspend", SuspendAsync);
        group.MapPost("/{id:guid}/reactivate", ReactivateAsync);
        return endpoints;
    }

    private static async Task<IResult> SearchAsync(
        IAdminUserService admin, CancellationToken cancellationToken, string? search = null, int page = 1, int pageSize = AdminUserService.DefaultPageSize) =>
        Results.Ok(await admin.SearchAsync(search, page, pageSize, cancellationToken));

    private static async Task<IResult> SetRolesAsync(
        Guid id, SetRolesRequest request, ICurrentUser user, IAdminUserService admin, CancellationToken cancellationToken) =>
        ToResult(await admin.SetRolesAsync(user.UserId!.Value, id, request, cancellationToken));

    private static async Task<IResult> SuspendAsync(Guid id, ICurrentUser user, IAdminUserService admin, CancellationToken cancellationToken) =>
        ToResult(await admin.SuspendAsync(user.UserId!.Value, id, cancellationToken));

    private static async Task<IResult> ReactivateAsync(Guid id, ICurrentUser user, IAdminUserService admin, CancellationToken cancellationToken) =>
        ToResult(await admin.ReactivateAsync(user.UserId!.Value, id, cancellationToken));

    private static IResult ToResult(AdminResult result) => result.Outcome switch
    {
        AdminOutcome.Done => Results.Ok(result.User),
        AdminOutcome.Invalid => Results.ValidationProblem(result.Errors!, type: ProblemTypes.Validation),
        AdminOutcome.SelfActionForbidden => Results.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            type: ProblemTypes.SelfActionForbidden,
            title: "You can't suspend yourself or remove your own Administrator role."),
        AdminOutcome.LastAdmin => Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            type: ProblemTypes.LastAdmin,
            title: "There must always be at least one active Administrator."),
        _ => Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound),
    };
}
