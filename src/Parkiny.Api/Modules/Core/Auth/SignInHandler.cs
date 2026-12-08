using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Auth;

// Contract from contracts/api.md "Sign-in handling"; called from the Google OIDC events
// (GoogleSignInEvents) and directly by the tests.

/// <summary>The identity Google returned (claims sub, email, email_verified, name).</summary>
/// <param name="EmailVerified">Google's <c>email_verified</c> claim; false when missing or not "true".
///   The bootstrap admin rules apply only when it is true.</param>
public sealed record GoogleIdentity(string Subject, string Email, bool EmailVerified, string Name);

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
    /// no row created. Both bootstrap admin rules need <c>EmailVerified</c> true; when it is false the user is
    /// handled like anyone else (known → SignedIn without promotion, unknown → Onboarding), nothing logged.
    /// </summary>
    Task<SignInResult> SignInAsync(GoogleIdentity identity, CancellationToken cancellationToken = default);

    /// <summary>Google sign-in was cancelled or failed → Failed, RedirectPath <c>/?error=signin</c>, nothing created.</summary>
    SignInResult Failed(string? reason);
}

/// <summary>Sign-in rules of research.md R3 (tasks.md T034).</summary>
public sealed class SignInHandler(CoreDbContext db, IConfiguration config, ILogger<SignInHandler> logger) : ISignInHandler
{
    public const string BootstrapAdminsKey = "Parkiny:BootstrapAdmins";
    public const string ErrorRedirectPath = "/?error=signin";

    private const int DisplayNameMin = 2;
    private const int DisplayNameMax = 100;

    public async Task<SignInResult> SignInAsync(GoogleIdentity identity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var bootstrapAdmin = identity.EmailVerified && IsBootstrapAdmin(identity.Email);

        var user = await db.Users.Include(u => u.Roles)
            .SingleOrDefaultAsync(u => u.GoogleSubject == identity.Subject, cancellationToken);

        if (user is not null)
        {
            await RefreshAsync(user, identity, bootstrapAdmin, cancellationToken);
            return SignedIn(user.Id);
        }

        if (!bootstrapAdmin)
        {
            return new SignInResult(SignInOutcome.Onboarding, OnboardingPrincipal(identity), null, null);
        }

        try
        {
            var created = await CreateAdministratorAsync(identity, cancellationToken);
            return SignedIn(created);
        }
        catch (DbUpdateException)
        {
            // Two sign-ins of the same new admin at once: if the other one created the account, use it.
            db.ChangeTracker.Clear();
            if (!await db.Users.AnyAsync(u => u.GoogleSubject == identity.Subject, cancellationToken))
            {
                throw;
            }

            return await SignInAsync(identity, cancellationToken);
        }
    }

    public SignInResult Failed(string? reason)
    {
        logger.LogWarning("Google sign-in failed or was cancelled: {Reason}", reason ?? "(no reason)");
        return new SignInResult(SignInOutcome.Failed, null, null, ErrorRedirectPath);
    }

    private async Task RefreshAsync(User user, GoogleIdentity identity, bool bootstrapAdmin, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var changed = false;

        if (!string.IsNullOrWhiteSpace(identity.Email) && user.Email != identity.Email)
        {
            user.Email = identity.Email;
            changed = true;
        }

        if (bootstrapAdmin && user.Roles.All(r => r.Role != Role.Administrator))
        {
            user.Roles.Add(new UserRole { UserId = user.Id, Role = Role.Administrator, GrantedAt = now });
            db.AccountActions.Add(SystemRoleAdded(user.Id, now));
            changed = true;
        }

        if (changed)
        {
            user.UpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<Guid> CreateAdministratorAsync(GoogleIdentity identity, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        db.Users.Add(new User
        {
            Id = id,
            GoogleSubject = identity.Subject,
            Email = identity.Email,
            DisplayName = InitialDisplayName(identity),
            Status = UserStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
            Roles = [new UserRole { UserId = id, Role = Role.Administrator, GrantedAt = now }],
        });
        db.AccountActions.Add(SystemRoleAdded(id, now));
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Bootstrap Administrator account {UserId} created at first sign-in.", id);
        return id;
    }

    private bool IsBootstrapAdmin(string email) =>
        !string.IsNullOrWhiteSpace(email)
        && (config.GetSection(BootstrapAdminsKey).Get<string[]>() ?? [])
            .Any(a => string.Equals(a?.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase));

    private static AccountAction SystemRoleAdded(Guid userId, DateTimeOffset at) => new()
    {
        ActorUserId = null, // System (data-model.md AccountAction.ActorUserId)
        TargetUserId = userId,
        Action = AccountActionType.RoleAdded,
        Detail = nameof(Role.Administrator),
        At = at,
    };

    /// <summary>
    /// Google name pre-fills User.DisplayName (data-model.md: 2–100 chars after trim): trimmed and cut to
    /// 100; if shorter than 2, the part of the email before '@' is used instead.
    /// </summary>
    private static string InitialDisplayName(GoogleIdentity identity)
    {
        var name = identity.Name?.Trim() ?? "";
        if (name.Length < DisplayNameMin)
        {
            var local = identity.Email.Split('@')[0].Trim();
            name = local.Length >= DisplayNameMin ? local : "Administrator";
        }

        return name.Length > DisplayNameMax ? name[..DisplayNameMax].TrimEnd() : name;
    }

    private static SignInResult SignedIn(Guid userId)
    {
        var identity = new ClaimsIdentity([new Claim(CoreClaims.UserId, userId.ToString())], AuthSetup.CookieScheme);
        return new SignInResult(SignInOutcome.SignedIn, new ClaimsPrincipal(identity), userId, null);
    }

    private static ClaimsPrincipal OnboardingPrincipal(GoogleIdentity identity) =>
        new(new ClaimsIdentity(
            [
                new Claim(CoreClaims.Onboarding, "true"),
                new Claim(CoreClaims.GoogleSubject, identity.Subject),
                new Claim(CoreClaims.Email, identity.Email),
                new Claim(CoreClaims.Name, identity.Name ?? ""),
            ],
            AuthSetup.CookieScheme));
}
