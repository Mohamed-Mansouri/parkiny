using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Bff;

/// <summary>
/// <c>GET /bff/login</c>, <c>POST /bff/logout</c>, <c>GET /bff/user</c> (contracts/api.md "BFF endpoints",
/// research.md R1, tasks.md T035).
/// </summary>
public static class BffEndpoints
{
    public const string ReturnUrlField = "returnUrl";

    public static IEndpointRouteBuilder MapBffEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var bff = endpoints.MapGroup("/bff").AllowAnonymous();
        bff.MapGet("/login", LoginAsync);
        bff.MapPost("/logout", (Delegate)LogoutAsync); // Delegate: as a RequestDelegate the 204 would be dropped (ASP0016)
        bff.MapGet("/user", (ClaimsPrincipal user) => Results.Ok(SessionOf(user)));
        return endpoints;
    }

    /// <summary>Challenge on Google; local <c>returnUrl</c> only (default <c>/</c>), else 400 validation.</summary>
    private static async Task<IResult> LoginAsync(string? returnUrl, IAuthenticationSchemeProvider schemes)
    {
        returnUrl = string.IsNullOrEmpty(returnUrl) ? "/" : returnUrl;
        if (!IsLocalUrl(returnUrl))
        {
            return Results.ValidationProblem(
                new Dictionary<string, string[]> { [ReturnUrlField] = ["Only a path on this site is allowed."] },
                type: ProblemTypes.Validation);
        }

        if (await schemes.GetSchemeAsync(AuthSetup.GoogleScheme) is null)
        {
            // Development without Google settings (AuthSetup): say so instead of failing with 500.
            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Google sign-in is not configured on this server.");
        }

        return Results.Challenge(new AuthenticationProperties { RedirectUri = returnUrl }, [AuthSetup.GoogleScheme]);
    }

    private static async Task<IResult> LogoutAsync(HttpContext context)
    {
        await context.SignOutAsync(AuthSetup.CookieScheme);
        return Results.NoContent();
    }

    /// <summary>
    /// The session as the client sees it. Roles, status, name and email come from the database
    /// (CoreClaimsTransformation); onboarding data from the Google claims in the cookie.
    /// </summary>
    public static SessionInfo SessionOf(ClaimsPrincipal user)
    {
        if (Policies.IsOnboarding(user))
        {
            return new SessionInfo(
                SessionState.Onboarding, null, user.FindFirstValue(CoreClaims.Name), user.FindFirstValue(CoreClaims.Email), []);
        }

        var status = user.FindFirstValue(CoreClaims.Status);
        if (!Guid.TryParse(user.FindFirstValue(CoreClaims.UserId), out var userId) || status is null)
        {
            return SessionInfo.Anonymous;
        }

        var roles = user.FindAll(ClaimTypes.Role)
            .Select(c => Enum.TryParse<Role>(c.Value, out var r) ? r : (Role?)null)
            .OfType<Role>()
            .Distinct()
            .Order()
            .ToList();
        var state = status == nameof(UserStatus.Suspended) ? SessionState.Suspended : SessionState.SignedIn;
        return new SessionInfo(state, userId, user.FindFirstValue(ClaimTypes.Name), user.FindFirstValue(ClaimTypes.Email), roles);
    }

    /// <summary>A path on this site: starts with one '/', not '//' or '/\' (as Url.IsLocalUrl).</summary>
    public static bool IsLocalUrl(string url) =>
        url.Length > 0
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
        && !url.Any(char.IsControl);
}
