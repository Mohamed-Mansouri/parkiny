using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Data;

namespace Parkiny.Api.Modules.Core.Auth;

/// <summary>
/// Loads the user's status and roles from the database on every request, so role and status
/// changes apply on the next request without sign-out (research.md R4, FR-010).
/// </summary>
public sealed class CoreClaimsTransformation(CoreDbContext db) : IClaimsTransformation
{
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            return principal;
        }

        // TransformAsync can run several times per request; load only once.
        if (principal.Identities.Any(i => i.AuthenticationType == CoreClaims.DatabaseIdentity))
        {
            return principal;
        }

        var userIdValue = principal.FindFirstValue(CoreClaims.UserId);
        if (userIdValue is null)
        {
            // Onboarding session (or a foreign identity): no Parkiny roles.
            return principal;
        }

        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return new ClaimsPrincipal(new ClaimsIdentity());
        }

        var user = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Status, u.DisplayName, u.Email, Roles = u.Roles.Select(r => r.Role).ToList() })
            .FirstOrDefaultAsync();

        if (user is null)
        {
            // Account no longer exists: treat the cookie as anonymous.
            return new ClaimsPrincipal(new ClaimsIdentity());
        }

        // Role claims are never taken from the cookie: drop any that might be there.
        var result = new ClaimsPrincipal();
        foreach (var identity in principal.Identities)
        {
            var copy = new ClaimsIdentity(
                identity.Claims.Where(c => c.Type != ClaimTypes.Role && c.Type != CoreClaims.Status),
                identity.AuthenticationType,
                identity.NameClaimType,
                identity.RoleClaimType);
            result.AddIdentity(copy);
        }

        var loaded = new ClaimsIdentity(CoreClaims.DatabaseIdentity, ClaimTypes.Name, ClaimTypes.Role);
        loaded.AddClaim(new Claim(CoreClaims.Status, user.Status.ToString()));
        loaded.AddClaim(new Claim(ClaimTypes.Name, user.DisplayName));
        loaded.AddClaim(new Claim(ClaimTypes.Email, user.Email));
        foreach (var role in user.Roles)
        {
            loaded.AddClaim(new Claim(ClaimTypes.Role, role.ToString()));
        }

        result.AddIdentity(loaded);
        return result;
    }
}
