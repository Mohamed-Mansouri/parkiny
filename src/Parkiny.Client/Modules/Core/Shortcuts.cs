using Parkiny.Shared.Core;

namespace Parkiny.Client.Modules.Core;

/// <summary>A quick link on the home page; title and description are UI resource keys.</summary>
public sealed record Shortcut(string TitleKey, string TextKey, string Href);

/// <summary>A titled group of home page shortcuts (mockup 3); <paramref name="TitleKey"/> is a UI resource key.</summary>
public sealed record ShortcutGroup(string TitleKey, IReadOnlyList<Shortcut> Shortcuts);

/// <summary>
/// Home page shortcuts (T039): one per role held, in menu order (Driver, Parking Owner,
/// Administration; contracts/navigation.md), then the profile, which every user has. Like the menu, only
/// pages that exist: US4 adds the Driver shortcut (<c>/vehicles</c>, keys <c>HomeGroup_Driver</c>,
/// <c>Shortcut_Vehicles_*</c>) and US5 the Administration one (<c>/admin/users</c>, <c>HomeGroup_Admin</c>,
/// <c>Shortcut_Users_*</c>); their texts are already in the resource files.
/// </summary>
public static class Shortcuts
{
    private static readonly (Role Role, string GroupKey, Shortcut Shortcut)[] ByRole =
    [
        (Role.ParkingOwner, "HomeGroup_Owner", new("Shortcut_Parkings_Title", "Shortcut_Parkings_Text", "/owner")),
    ];

    private const string GeneralGroupKey = "HomeGroup_General";
    private static readonly Shortcut Profile = new("Shortcut_Profile_Title", "Shortcut_Profile_Text", "/profile");

    public static IReadOnlyList<Shortcut> For(IEnumerable<Role> roles) =>
        [.. GroupsFor(roles).SelectMany(g => g.Shortcuts)];

    /// <summary>The same shortcuts grouped as on the home page: one group per role held, then "General".</summary>
    public static IReadOnlyList<ShortcutGroup> GroupsFor(IEnumerable<Role> roles)
    {
        var held = roles.ToHashSet();
        return
        [
            .. ByRole.Where(r => held.Contains(r.Role)).Select(r => new ShortcutGroup(r.GroupKey, [r.Shortcut])),
            new ShortcutGroup(GeneralGroupKey, [Profile]),
        ];
    }

    /// <summary>Every resource key used here (checked against the resource files by UiTextTests).</summary>
    public static IEnumerable<string> ResourceKeys =>
        ByRole.SelectMany(r => new[] { r.GroupKey, r.Shortcut.TitleKey, r.Shortcut.TextKey })
            .Concat([GeneralGroupKey, Profile.TitleKey, Profile.TextKey]);
}
