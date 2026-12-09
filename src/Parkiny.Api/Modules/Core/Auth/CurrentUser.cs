using System.Security.Claims;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Auth;

/// <summary>The caller of the current request (contracts/api.md "Services for other modules").</summary>
public interface ICurrentUser
{
    /// <summary>Parkiny user id, or <c>null</c> when anonymous or onboarding.</summary>
    Guid? UserId { get; }

    IReadOnlyList<Role> Roles { get; }

    /// <summary>Signed in with Google but no Parkiny account yet.</summary>
    bool IsOnboarding { get; }

    bool IsSuspended { get; }

    bool IsInRole(Role role);
}

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal Principal => accessor.HttpContext?.User ?? new ClaimsPrincipal();

    public Guid? UserId =>
        Guid.TryParse(Principal.FindFirstValue(CoreClaims.UserId), out var id) ? id : null;

    public IReadOnlyList<Role> Roles =>
        Principal.FindAll(ClaimTypes.Role)
            .Select(c => Enum.TryParse<Role>(c.Value, out var r) ? r : (Role?)null)
            .OfType<Role>()
            .Distinct()
            .ToList();

    public bool IsOnboarding => Policies.IsOnboarding(Principal);

    public bool IsSuspended => Principal.HasClaim(CoreClaims.Status, nameof(UserStatus.Suspended));

    public bool IsInRole(Role role) => Principal.IsInRole(role.ToString());
}
