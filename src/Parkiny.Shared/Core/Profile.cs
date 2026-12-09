using System.Text.RegularExpressions;

namespace Parkiny.Shared.Core;

/// <summary>The signed-in user's profile (contracts/api.md "My profile and roles").</summary>
public sealed record Profile(
    Guid Id,
    string DisplayName,
    string Email,
    string? Phone,
    IReadOnlyList<Role> Roles,
    DateTimeOffset CreatedAt);

/// <summary>Body of <c>PUT /api/core/me</c>. Email and roles are not editable here (FR-019).</summary>
public sealed record UpdateProfileRequest(string? DisplayName, string? Phone);

/// <summary>
/// Body of <c>POST /api/core/me/roles</c>. The role is read as a string so an unknown value becomes a
/// validation error, not a deserialization error; only Driver and ParkingOwner are accepted.
/// </summary>
public sealed record AddRoleRequest(string? Role);

/// <summary>
/// Profile rules (data-model.md <c>User.DisplayName</c>, <c>User.Phone</c>; research.md R9), shared by
/// the profile page and the API. Messages are English and for the API only; the page shows its own
/// FR / EN text per field (keys are camelCase field names, ready for the problem's <c>errors</c>).
/// </summary>
public static partial class ProfileValidator
{
    public const string DisplayNameField = "displayName";
    public const string PhoneField = "phone";
    public const string RoleField = "role";

    public const int DisplayNameMin = 2;
    public const int DisplayNameMax = 100;

    public const string DisplayNameMessage = "The display name must be 2 to 100 characters long.";
    public const string PhoneMessage = "The phone number must be in international form: + then 8 to 15 digits.";
    public const string RoleNotAllowedMessage = "Only Driver or ParkingOwner can be added.";
    public const string RoleAlreadyHeldMessage = "You already have this role.";

    private static readonly Role[] Addable = [Role.Driver, Role.ParkingOwner];

    /// <summary>The display name as stored: trimmed.</summary>
    public static string NormalizeDisplayName(string? displayName) => displayName?.Trim() ?? "";

    /// <summary>The phone as stored: spaces removed; null when empty (the phone is optional).</summary>
    public static string? NormalizePhone(string? phone)
    {
        var value = string.Concat((phone ?? "").Where(c => !char.IsWhiteSpace(c)));
        return value.Length == 0 ? null : value;
    }

    /// <summary>Empty = valid. Display name 2–100 characters after trim; phone empty or E.164 (+ and 8–15 digits).</summary>
    public static IReadOnlyDictionary<string, string[]> Validate(UpdateProfileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();

        var name = NormalizeDisplayName(request.DisplayName);
        if (name.Length is < DisplayNameMin or > DisplayNameMax)
        {
            errors[DisplayNameField] = [DisplayNameMessage];
        }

        var phone = NormalizePhone(request.Phone);
        if (phone is not null && !E164().IsMatch(phone))
        {
            errors[PhoneField] = [PhoneMessage];
        }

        return errors;
    }

    /// <summary>
    /// Empty = valid. The role must be Driver or ParkingOwner (case-insensitive name; Administrator,
    /// numbers and unknown values refused) and not already held.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> Validate(AddRoleRequest request, IEnumerable<Role> held)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryParseAddable(request.Role, out var role))
        {
            return new Dictionary<string, string[]> { [RoleField] = [RoleNotAllowedMessage] };
        }

        return held.Contains(role)
            ? new Dictionary<string, string[]> { [RoleField] = [RoleAlreadyHeldMessage] }
            : new Dictionary<string, string[]>();
    }

    /// <summary>The role of a request that passed <see cref="Validate(AddRoleRequest, IEnumerable{Role})"/>.</summary>
    /// <exception cref="InvalidOperationException">The value is not Driver or ParkingOwner.</exception>
    public static Role RoleOf(AddRoleRequest request) =>
        TryParseAddable(request.Role, out var role)
            ? role
            : throw new InvalidOperationException("The role request is not valid; call Validate first.");

    /// <summary>
    /// The role a user may add from their profile: the other of Driver / ParkingOwner when they hold
    /// exactly one of the two (spec US3); otherwise null.
    /// </summary>
    public static Role? OtherRoleToOffer(IEnumerable<Role> held)
    {
        var missing = Addable.Except(held).ToList();
        return missing.Count == 1 ? missing[0] : null;
    }

    private static bool TryParseAddable(string? value, out Role role)
    {
        foreach (var candidate in Addable)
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

    [GeneratedRegex(@"^\+[0-9]{8,15}$")]
    private static partial Regex E164();
}
