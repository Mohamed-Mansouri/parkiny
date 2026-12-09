using Microsoft.AspNetCore.Authorization;
using Parkiny.Shared.Core;

namespace Parkiny.Client.Auth;

/// <summary>
/// Page access in the client (contracts/navigation.md "Who can open it"). They only decide what to
/// show; the API checks every call with its own policies (principle II). Role pages use
/// <c>[Authorize(Roles = nameof(Role.Driver))]</c>: role claims exist only for a signed-in session.
/// </summary>
public static class ClientPolicies
{
    /// <summary>Signed in with an active account (any role).</summary>
    public const string SignedIn = "SignedIn";

    /// <summary>Signed in with Google, roles not chosen yet (<c>/welcome</c>).</summary>
    public const string Onboarding = "Onboarding";

    /// <summary>Signed in, account suspended (<c>/suspended</c>).</summary>
    public const string Suspended = "Suspended";

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(SignedIn, p => p.RequireClaim(BffAuthenticationStateProvider.StateClaim, nameof(SessionState.SignedIn)));
        options.AddPolicy(Onboarding, p => p.RequireClaim(BffAuthenticationStateProvider.StateClaim, nameof(SessionState.Onboarding)));
        options.AddPolicy(Suspended, p => p.RequireClaim(BffAuthenticationStateProvider.StateClaim, nameof(SessionState.Suspended)));
    }
}
