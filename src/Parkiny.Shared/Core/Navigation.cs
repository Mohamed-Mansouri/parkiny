namespace Parkiny.Shared.Core;

/// <summary>
/// A menu entry (contracts/navigation.md). <paramref name="Roles"/> lists the roles allowed to see it;
/// empty = every signed-in user (common entry).
/// </summary>
public sealed record NavItem(string Title, string Href, IReadOnlyList<Role> Roles);

/// <summary>A group of the menu. <paramref name="Title"/> is null for the common entries (shown first, untitled).</summary>
public sealed record NavGroup(string? Title, IReadOnlyList<NavItem> Items);

/// <summary>
/// The signed-in menu (research.md R10, contracts/navigation.md, tasks.md T042): one list of entries
/// tagged with the roles allowed to see them; <see cref="BuildMenu"/> groups them by role and
/// de-duplicates. Kept in Shared so it is unit-testable. Only decides what the menu shows; the API
/// checks every call (principle II).
/// </summary>
public static class Navigation
{
    /// <summary>Every menu entry, in display order within its group.</summary>
    public static readonly IReadOnlyList<NavItem> Items =
    [
        new("Home", "/home", []),
        new("Profile", "/profile", []),
        new("My vehicles", "/vehicles", [Role.Driver]),
        new("My parkings", "/owner", [Role.ParkingOwner]),
        new("Users", "/admin/users", [Role.Administrator]),
    ];

    /// <summary>Role groups in menu order, with their titles (contracts/navigation.md "Menu groups").</summary>
    public static readonly IReadOnlyList<(Role Role, string Title)> RoleGroups =
    [
        (Role.Driver, "Driver"),
        (Role.ParkingOwner, "Parking Owner"),
        (Role.Administrator, "Administration"),
    ];

    /// <summary>
    /// The menu for a set of roles: common entries first (untitled group), then one group per role held,
    /// in the order Driver, Parking Owner, Administration. An entry appears once, in the first group
    /// that may show it, even if several held roles allow it. Groups left empty are dropped.
    /// </summary>
    public static IReadOnlyList<NavGroup> BuildMenu(IEnumerable<Role> roles) => BuildMenu(roles, Items);

    /// <summary>Same as <see cref="BuildMenu(IEnumerable{Role})"/> over a given entry list (tests, later modules).</summary>
    public static IReadOnlyList<NavGroup> BuildMenu(IEnumerable<Role> roles, IReadOnlyList<NavItem> items)
    {
        var held = roles.ToHashSet();
        var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var menu = new List<NavGroup>();

        AddGroup(menu, shown, null, items.Where(i => i.Roles.Count == 0));
        foreach (var (role, title) in RoleGroups.Where(g => held.Contains(g.Role)))
        {
            AddGroup(menu, shown, title, items.Where(i => i.Roles.Contains(role)));
        }

        return menu;
    }

    private static void AddGroup(List<NavGroup> menu, HashSet<string> shown, string? title, IEnumerable<NavItem> candidates)
    {
        var items = candidates.Where(i => shown.Add(i.Href)).ToList();
        if (items.Count > 0)
        {
            menu.Add(new NavGroup(title, items));
        }
    }
}
