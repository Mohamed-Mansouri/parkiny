using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Auth;

/// <summary>Authorization policies (research.md R5). Every endpoint is checked on the server.</summary>
public static class Policies
{
    public const string Driver = nameof(Role.Driver);
    public const string ParkingOwner = nameof(Role.ParkingOwner);
    public const string Administrator = nameof(Role.Administrator);

    /// <summary>Onboarding session only: Google identity, no Parkiny account yet.</summary>
    public const string Onboarding = "Onboarding";

    public static IServiceCollection AddParkinyAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(Driver, p => ActiveUser(p).RequireRole(nameof(Role.Driver)))
            .AddPolicy(ParkingOwner, p => ActiveUser(p).RequireRole(nameof(Role.ParkingOwner)))
            .AddPolicy(Administrator, p => ActiveUser(p).RequireRole(nameof(Role.Administrator)))
            .AddPolicy(Onboarding, p => p
                .RequireAuthenticatedUser()
                .RequireAssertion(ctx => IsOnboarding(ctx.User)))
            // Fallback: any endpoint without its own policy needs a signed-in, onboarded, active user.
            .SetFallbackPolicy(ActiveUser(new AuthorizationPolicyBuilder()).Build());
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AuthorizationResultHandler>();

        return services;
    }

    public static bool IsOnboarding(ClaimsPrincipal user) =>
        user.HasClaim(c => c.Type == CoreClaims.Onboarding) && !user.HasClaim(c => c.Type == CoreClaims.UserId);

    private static AuthorizationPolicyBuilder ActiveUser(AuthorizationPolicyBuilder p) =>
        p.RequireAuthenticatedUser()
            .RequireClaim(CoreClaims.UserId)
            .RequireClaim(CoreClaims.Status, nameof(UserStatus.Active));
}
