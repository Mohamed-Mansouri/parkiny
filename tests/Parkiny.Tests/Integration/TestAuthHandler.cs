using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Core.Auth;

namespace Parkiny.Tests.Integration;

/// <summary>
/// Replaces the cookie in tests. Builds the same identity claims the real sign-in puts in the
/// cookie, from request headers; roles and status still come from the database
/// (<see cref="CoreClaimsTransformation"/>), exactly as in production.
/// </summary>
public sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";

    /// <summary>Signed-in session: the Parkiny user id.</summary>
    public const string UserHeader = "X-Test-User";

    /// <summary>Onboarding session: <c>sub|email|name</c> of a Google identity with no account.</summary>
    public const string OnboardingHeader = "X-Test-Onboarding";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = new List<Claim>();

        if (Request.Headers.TryGetValue(UserHeader, out var userId))
        {
            claims.Add(new Claim(CoreClaims.UserId, userId.ToString()));
        }
        else if (Request.Headers.TryGetValue(OnboardingHeader, out var onboarding))
        {
            var parts = onboarding.ToString().Split('|');
            claims.Add(new Claim(CoreClaims.Onboarding, "true"));
            claims.Add(new Claim(CoreClaims.GoogleSubject, parts[0]));
            claims.Add(new Claim(CoreClaims.Email, parts.ElementAtOrDefault(1) ?? ""));
            claims.Add(new Claim(CoreClaims.Name, parts.ElementAtOrDefault(2) ?? ""));
        }
        else
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
