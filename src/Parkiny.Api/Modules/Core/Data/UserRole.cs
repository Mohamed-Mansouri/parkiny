using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Data;

/// <summary>One role held by a user (data-model.md, table <c>core.UserRoles</c>).</summary>
public sealed class UserRole
{
    public Guid UserId { get; set; }

    public Role Role { get; set; }

    public DateTimeOffset GrantedAt { get; set; }
}
