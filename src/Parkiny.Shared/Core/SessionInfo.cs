using System.Text.Json.Serialization;

namespace Parkiny.Shared.Core;

/// <summary>State of the browser session as seen by the server (contracts/api.md).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SessionState>))]
public enum SessionState
{
    /// <summary>Not signed in.</summary>
    Anonymous,

    /// <summary>Signed in with Google, no Parkiny account yet: must choose roles.</summary>
    Onboarding,

    /// <summary>Signed in with an active Parkiny account.</summary>
    SignedIn,

    /// <summary>Signed in, but the account is suspended.</summary>
    Suspended,
}

/// <summary>Returned by <c>GET /bff/user</c>; the only identity data the client ever sees.</summary>
public sealed record SessionInfo(
    SessionState State,
    Guid? UserId,
    string? DisplayName,
    string? Email,
    IReadOnlyList<Role> Roles)
{
    public static SessionInfo Anonymous { get; } = new(SessionState.Anonymous, null, null, null, []);
}
