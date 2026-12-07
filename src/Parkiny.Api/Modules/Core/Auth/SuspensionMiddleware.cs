using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Auth;

/// <summary>
/// Blocks every API and BFF call of a suspended user with <c>403 account_suspended</c>, except
/// <c>GET /bff/user</c> and <c>POST /bff/logout</c> (research.md R4, FR-011). Static files and the
/// client shell are still served so the client can show the "account suspended" page.
/// </summary>
public sealed class SuspensionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (IsSuspended(context) && AuthSetup.IsApiRequest(context.Request) && !IsAllowed(context.Request))
        {
            await Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    type: ProblemTypes.AccountSuspended,
                    title: "Your account is suspended.")
                .ExecuteAsync(context);
            return;
        }

        await next(context);
    }

    private static bool IsSuspended(HttpContext context) =>
        context.User.HasClaim(CoreClaims.Status, nameof(UserStatus.Suspended));

    private static bool IsAllowed(HttpRequest request) =>
        (HttpMethods.IsGet(request.Method) && request.Path.Equals("/bff/user", StringComparison.OrdinalIgnoreCase))
        || (HttpMethods.IsPost(request.Method) && request.Path.Equals("/bff/logout", StringComparison.OrdinalIgnoreCase));
}
