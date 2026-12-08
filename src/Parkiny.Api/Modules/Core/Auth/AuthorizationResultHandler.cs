using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Auth;

/// <summary>
/// A request whose session no longer maps to a user (e.g. a cookie for a deleted account, emptied by
/// <see cref="CoreClaimsTransformation"/>) is anonymous: answer 401 (sign in again), not 403.
/// A signed-in caller who is refused gets a <c>403</c> problem of type <c>forbidden</c> (contracts/api.md).
/// </summary>
public sealed class AuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden)
        {
            if (context.User.Identity?.IsAuthenticated != true)
            {
                authorizeResult = PolicyAuthorizationResult.Challenge();
            }
            else
            {
                await Results.Problem(statusCode: StatusCodes.Status403Forbidden, type: ProblemTypes.Forbidden)
                    .ExecuteAsync(context);
                return;
            }
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }
}
