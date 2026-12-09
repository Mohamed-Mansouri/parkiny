namespace Parkiny.Shared.Core;

/// <summary>
/// Body of <c>POST /api/core/onboarding</c> (contracts/api.md "Onboarding"). Roles are read as strings
/// so an unknown value becomes a validation error, not a deserialization error.
/// </summary>
public sealed record OnboardingRequest(IReadOnlyList<string>? Roles);

/// <summary>Onboarding rules (FR-003, R9), shared by the role choice page and the API.</summary>
public static class OnboardingValidator
{
    public const string RolesField = "roles";
    public const int MaxRoles = 2;

    public const string RequiredMessage = "Choose at least one role.";
    public const string TooManyMessage = "Choose at most two roles.";
    public const string DuplicateMessage = "Each role can be chosen only once.";
    public const string AdministratorMessage = "Administrator cannot be chosen; only an Administrator can grant it.";

    private static readonly Role[] Choosable = [Role.Driver, Role.ParkingOwner];

    /// <summary>
    /// Empty = valid. Keys are camelCase field names (<c>roles</c>), ready for the problem's <c>errors</c>.
    /// Rules: roles present, 1–2 items, each a role name (case-insensitive; numbers are unknown),
    /// distinct, only Driver / ParkingOwner.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> Validate(OnboardingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new List<string>();
        var values = request.Roles ?? [];

        if (values.Count == 0)
        {
            errors.Add(RequiredMessage);
        }
        else if (values.Count > MaxRoles)
        {
            errors.Add(TooManyMessage);
        }

        var parsed = new List<Role>();
        foreach (var value in values)
        {
            if (!TryParse(value, out var role))
            {
                errors.Add(UnknownMessage(value));
            }
            else if (!Choosable.Contains(role))
            {
                errors.Add(AdministratorMessage);
            }
            else
            {
                parsed.Add(role);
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

    /// <summary>The chosen roles of a request that passed <see cref="Validate"/>.</summary>
    /// <exception cref="InvalidOperationException">The request is not valid.</exception>
    public static IReadOnlyList<Role> Roles(OnboardingRequest request)
    {
        if (Validate(request).Count != 0)
        {
            throw new InvalidOperationException("The onboarding request is not valid; call Validate first.");
        }

        return request.Roles!.Select(v => { TryParse(v, out var role); return role; }).ToList();
    }

    /// <summary>Message for a value that is not a role name.</summary>
    public static string UnknownMessage(string? value) => $"Unknown role '{value}'.";

    // Names only (case-insensitive), as JsonStringEnumConverter reads them: no numbers, no
    // comma-separated combinations, which Enum.TryParse would accept.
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
