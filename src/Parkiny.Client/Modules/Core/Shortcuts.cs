using Parkiny.Shared.Core;

namespace Parkiny.Client.Modules.Core;

/// <summary>A quick link on the home page; title and description are UI resource keys.</summary>
public sealed record Shortcut(string TitleKey, string TextKey, string Href);

/// <summary>A titled group of home page shortcuts (mockup 3); <paramref name="TitleKey"/> is a UI resource key.</summary>
public sealed record ShortcutGroup(string TitleKey, IReadOnlyList<Shortcut> Shortcuts);

/// <summary>
/// Home page shortcuts (T039): the pages of each role held (Driver: find a space, my bookings,
/// vehicles; 004 adds the first two), in menu order (Driver, Parking Owner,
/// Administration; contracts/navigation.md), then the profile, which every user has. Like the menu, only
/// pages that exist; later modules add theirs.
/// </summary>
public static class Shortcuts
{
    private static readonly (Role Role, string GroupKey, Shortcut Shortcut)[] ByRole =
    [
        (Role.Driver, "HomeGroup_Driver", new("Shortcut_FindSpace_Title", "Shortcut_FindSpace_Text", "/search")),
        (Role.Driver, "HomeGroup_Driver", new("Shortcut_MyBookings_Title", "Shortcut_MyBookings_Text", "/bookings")),
        (Role.Driver, "HomeGroup_Driver", new("Shortcut_Vehicles_Title", "Shortcut_Vehicles_Text", "/vehicles")),
        (Role.ParkingOwner, "HomeGroup_Owner", new("Shortcut_Parkings_Title", "Shortcut_Parkings_Text", "/parkings")),
        (Role.ParkingOwner, "HomeGroup_Owner", new("Shortcut_OwnerBookings_Title", "Shortcut_OwnerBookings_Text", "/owner/bookings")),
        (Role.ParkingOwner, "HomeGroup_Owner", new("Shortcut_Scanner_Title", "Shortcut_Scanner_Text", "/owner/scanner")),
        (Role.Administrator, "HomeGroup_Admin", new("Shortcut_Users_Title", "Shortcut_Users_Text", "/admin/users")),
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
            .. ByRole.Where(r => held.Contains(r.Role))
                .GroupBy(r => r.GroupKey)
                .Select(g => new ShortcutGroup(g.Key, [.. g.Select(r => r.Shortcut)])),
            new ShortcutGroup(GeneralGroupKey, [Profile]),
        ];
    }

    /// <summary>Every resource key used here (checked against the resource files by UiTextTests).</summary>
    public static IEnumerable<string> ResourceKeys =>
        ByRole.SelectMany(r => new[] { r.GroupKey, r.Shortcut.TitleKey, r.Shortcut.TextKey }).Distinct()
            .Concat([GeneralGroupKey, Profile.TitleKey, Profile.TextKey]);
}
