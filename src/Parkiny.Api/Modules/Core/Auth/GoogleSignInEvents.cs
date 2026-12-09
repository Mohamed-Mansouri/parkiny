using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace Parkiny.Api.Modules.Core.Auth;

/// <summary>
/// Google OIDC events (research.md R3, tasks.md T034): turn Google's claims into a
/// <see cref="GoogleIdentity"/>, let <see cref="ISignInHandler"/> decide, and issue only the session it
/// returns. Google tokens and other claims are dropped (FR-008).
/// </summary>
public sealed class GoogleSignInEvents(ISignInHandler signIn) : OpenIdConnectEvents
{
    public override async Task TicketReceived(TicketReceivedContext context)
    {
        var identity = ReadIdentity(context.Principal);
        if (identity is null)
        {
            Fail(context, "Google did not return a subject and an email.");
            return;
        }

        var result = await signIn.SignInAsync(identity, context.HttpContext.RequestAborted);
        if (result.Outcome == SignInOutcome.Failed || result.Principal is null)
        {
            Redirect(context, result.RedirectPath ?? SignInHandler.ErrorRedirectPath);
            return;
        }

        // Back to the login's returnUrl (context.ReturnUri), with the Parkiny session only.
        context.Principal = result.Principal;
    }

    public override Task AccessDenied(AccessDeniedContext context)
    {
        Fail(context, "access_denied");
        return Task.CompletedTask;
    }

    public override Task RemoteFailure(RemoteFailureContext context)
    {
        Fail(context, context.Failure?.Message);
        return Task.CompletedTask;
    }

    /// <summary>Reads sub, email, email_verified and name (claim names kept as sent: MapInboundClaims = false).</summary>
    public static GoogleIdentity? ReadIdentity(ClaimsPrincipal? principal)
    {
        if (principal is null)
        {
            return null;
        }

        var subject = principal.FindFirstValue("sub");
        var email = principal.FindFirstValue("email");
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        // Google sends a JSON boolean; anything but "true" (missing, "false", garbage) is unverified.
        var verified = string.Equals(principal.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase);
        var name = principal.FindFirstValue("name");
        return new GoogleIdentity(subject, email, verified, string.IsNullOrWhiteSpace(name) ? email : name);
    }

    private void Fail(HandleRequestContext<RemoteAuthenticationOptions> context, string? reason) =>
        Redirect(context, signIn.Failed(reason).RedirectPath ?? SignInHandler.ErrorRedirectPath);

    private static void Redirect(HandleRequestContext<RemoteAuthenticationOptions> context, string path)
    {
        context.Response.Redirect(path);
        context.HandleResponse(); // nothing is signed in
    }
}
