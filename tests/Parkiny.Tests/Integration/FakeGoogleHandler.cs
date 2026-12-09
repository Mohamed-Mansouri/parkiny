using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Parkiny.Tests.Integration;

/// <summary>
/// Stands in for the Google OpenID Connect scheme (<c>AuthSetup.GoogleScheme</c>), which is not
/// registered in tests. A challenge redirects to <see cref="AuthorizeUrl"/> with the challenge's
/// <c>RedirectUri</c> in the query, so tests can check where the user goes back after sign-in.
/// </summary>
public sealed class FakeGoogleHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string AuthorizeUrl = "https://accounts.google.test/authorize";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Redirect($"{AuthorizeUrl}?redirect_uri={Uri.EscapeDataString(properties.RedirectUri ?? "")}");
        return Task.CompletedTask;
    }
}
