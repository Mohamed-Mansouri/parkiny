using Parkiny.Shared.Core;

namespace Parkiny.Client.Modules.Core;

/// <summary>A quick link on the home page.</summary>
public sealed record Shortcut(string Title, string Description, string Href);

/// <summary>
/// Home page shortcuts (T039): one per role held, in menu order (Driver, Parking Owner,
/// Administration; contracts/navigation.md), then the profile, which every user has.
/// </summary>
public static class Shortcuts
{
    private static readonly (Role Role, Shortcut Shortcut)[] ByRole =
    [
        (Role.Driver, new("My vehicles", "Add the vehicles you park.", "/vehicles")),
        (Role.ParkingOwner, new("My parkings", "Manage the parkings you rent out.", "/owner")),
        (Role.Administrator, new("Users", "Find users, change roles, suspend accounts.", "/admin/users")),
    ];

    private static readonly Shortcut Profile = new("My profile", "Your name, phone and roles.", "/profile");

    public static IReadOnlyList<Shortcut> For(IEnumerable<Role> roles)
    {
        var held = roles.ToHashSet();
        return [.. ByRole.Where(r => held.Contains(r.Role)).Select(r => r.Shortcut), Profile];
    }
}
