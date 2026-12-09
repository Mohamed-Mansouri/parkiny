using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Data;

/// <summary>A Parkiny account (data-model.md, table <c>core.Users</c>).</summary>
public sealed class User
{
    public Guid Id { get; set; }

    /// <summary>Google <c>sub</c> claim; unique identity link (FR-002).</summary>
    public required string GoogleSubject { get; set; }

    /// <summary>Copied from Google at each sign-in; read-only for the user.</summary>
    public required string Email { get; set; }

    public required string DisplayName { get; set; }

    /// <summary>Optional, E.164.</summary>
    public string? Phone { get; set; }

    public UserStatus Status { get; set; } = UserStatus.Active;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<UserRole> Roles { get; set; } = [];
}
