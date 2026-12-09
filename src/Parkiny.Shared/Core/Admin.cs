namespace Parkiny.Shared.Core;

/// <summary>A user as the Users page lists it (contracts/api.md "Administration", FR-025).</summary>
public sealed record UserSummary(
    Guid Id,
    string DisplayName,
    string Email,
    IReadOnlyList<Role> Roles,
    UserStatus Status,
    DateTimeOffset CreatedAt);

/// <summary>
/// One page of a list; <paramref name="Total"/> counts every matching item. <paramref name="PageNumber"/>
/// (1-based) is sent as <c>page</c> (a member can't be named like its type).
/// </summary>
public sealed record Page<T>(
    IReadOnlyList<T> Items,
    [property: System.Text.Json.Serialization.JsonPropertyName("page")] int PageNumber,
    int PageSize,
    int Total)
{
    /// <summary>Number of pages (not sent: the contract has items, page, pageSize, total).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int PageCount => PageSize <= 0 ? 0 : (Total + PageSize - 1) / PageSize;
}

/// <summary>
/// Body of <c>PUT /api/core/admin/users/{id}/roles</c>: the user's full new role list. Roles are read as
/// strings so an unknown value becomes a validation error, not a deserialization error.
/// </summary>
public sealed record SetRolesRequest(IReadOnlyList<string>? Roles);

/// <summary>Role list rules for the Users page and the API (FR-004, FR-026).</summary>
public static class SetRolesValidator
{
    public const string RolesField = "roles";

    public const string RequiredMessage = "A user must keep at least one role.";
    public const string DuplicateMessage = "Each role can be given only once.";

    /// <summary>Empty = valid: at least one value, each a role name (case-insensitive; numbers are unknown), distinct.</summary>
    public static IReadOnlyDictionary<string, string[]> Validate(SetRolesRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var values = request.Roles ?? [];
        var errors = new List<string>();

        if (values.Count == 0)
        {
            errors.Add(RequiredMessage);
        }

        var parsed = new List<Role>();
        foreach (var value in values)
        {
            if (TryParse(value, out var role))
            {
                parsed.Add(role);
            }
            else
            {
                errors.Add(UnknownMessage(value));
            }
        }

        if (parsed.Count != parsed.Distinct().Count())
        {
            errors.Add(DuplicateMessage);
        }

        return errors.Count == 0
            ? new Dictionary<string, string[]>()
            : new Dictionary<string, string[]> { [RolesField] = errors.Distinct().ToArray() };
    }

    /// <summary>The roles of a request that passed <see cref="Validate"/>.</summary>
    /// <exception cref="InvalidOperationException">The request is not valid.</exception>
    public static IReadOnlySet<Role> Roles(SetRolesRequest request)
    {
        if (Validate(request).Count != 0)
        {
            throw new InvalidOperationException("The role request is not valid; call Validate first.");
        }

        return request.Roles!.Select(v => { TryParse(v, out var role); return role; }).ToHashSet();
    }

    public static string UnknownMessage(string? value) => $"Unknown role '{value}'.";

    private static bool TryParse(string? value, out Role role)
    {
        foreach (var candidate in Enum.GetValues<Role>())
        {
            if (string.Equals(candidate.ToString(), value, StringComparison.OrdinalIgnoreCase))
            {
                role = candidate;
                return true;
            }
        }

        role = default;
        return false;
    }
}
