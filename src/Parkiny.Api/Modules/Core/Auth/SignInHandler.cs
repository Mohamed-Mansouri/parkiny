using System.Security.Claims;

namespace Parkiny.Api.Modules.Core.Auth;

// Contract from contracts/api.md "Sign-in handling". The implementation (SignInHandler) and its use
// from the Google OIDC events come with T034 (PARK-58).

/// <summary>The identity Google returned (claims sub, email, name).</summary>
public sealed record GoogleIdentity(string Subject, string Email, string Name);

public enum SignInOutcome
{
    /// <summary>A Parkiny account exists (or was just created for a bootstrap admin).</summary>
    SignedIn,

    /// <summary>No account yet: the user must choose roles (POST /api/core/onboarding).</summary>
    Onboarding,

    /// <summary>Google sign-in was cancelled or failed; nothing was created.</summary>
    Failed,
}

/// <summary>What to do after Google returns.</summary>
/// <param name="Outcome">Signed in, onboarding or failed.</param>
/// <param name="Principal">Session to issue in the cookie; null when Failed.
///   SignedIn: claim <c>parkiny:uid</c> only (roles and status come from the database, R4).
///   Onboarding: claims <c>parkiny:onboarding</c>, <c>parkiny:gsub</c>, <c>parkiny:email</c>, <c>parkiny:name</c>.</param>
/// <param name="UserId">The Parkiny user id when SignedIn, else null.</param>
/// <param name="RedirectPath">Where to send the browser when Failed (<c>/?error=signin</c>); null otherwise
///   (the OIDC handler goes back to the login's <c>returnUrl</c>).</param>
public sealed record SignInResult(SignInOutcome Outcome, ClaimsPrincipal? Principal, Guid? UserId, string? RedirectPath);

public interface ISignInHandler
{
    /// <summary>
    /// Google returned an identity. Known <c>User.GoogleSubject</c> → SignedIn (email refreshed;
    /// bootstrap admin without Administrator → role added, <c>RoleAdded</c> logged with System actor).
    /// Unknown subject with a <c>Parkiny:BootstrapAdmins</c> email (case-insensitive) → account created
    /// with Administrator, <c>RoleAdded</c> logged with System actor, SignedIn. Unknown otherwise → Onboarding,
    /// no row created.
    /// </summary>
    Task<SignInResult> SignInAsync(GoogleIdentity identity, CancellationToken cancellationToken = default);

    /// <summary>Google sign-in was cancelled or failed → Failed, RedirectPath <c>/?error=signin</c>, nothing created.</summary>
    SignInResult Failed(string? reason);
}
