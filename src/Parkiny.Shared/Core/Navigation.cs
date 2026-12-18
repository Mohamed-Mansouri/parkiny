namespace Parkiny.Shared.Core;

/// <summary>
/// A menu entry (contracts/navigation.md). <paramref name="TitleKey"/> is the key of its text in the
/// client's UI resources (FR / EN); <paramref name="Roles"/> lists the roles allowed to see it, empty =
/// every signed-in user (common entry).
/// </summary>
public sealed record NavItem(string TitleKey, string Href, IReadOnlyList<Role> Roles);

/// <summary>A group of the menu; <paramref name="TitleKey"/> is the key of its title in the UI resources.</summary>
public sealed record NavGroup(string TitleKey, IReadOnlyList<NavItem> Items);

/// <summary>
/// The signed-in menu (research.md R10, contracts/navigation.md, tasks.md T042): one list of entries
/// tagged with the roles allowed to see them; <see cref="BuildMenu(IEnumerable{Role})"/> groups them by
/// role and de-duplicates. Kept in Shared so it is unit-testable. Only decides what the menu shows; the
/// API checks every call (principle II). Holds resource keys, not text (specs/design/design.md "Language").
/// </summary>
public static class Navigation
{
    /// <summary>Title key of the common group (shown first: "General").</summary>
    public const string GeneralGroupKey = "NavGroup_General";

    /// <summary>
    /// Every menu entry, in display order within its group. Only pages that exist are listed (no dead
    /// links, contracts/navigation.md): the task that builds a page adds its entry here (modules M1–M4
    /// theirs).
    /// </summary>
    public static readonly IReadOnlyList<NavItem> Items =
    [
        new("Nav_Home", "/home", []),
        new("Nav_Profile", "/profile", []),
        new("Nav_FindSpace", "/search", [Role.Driver]),
        new("Nav_MyBookings", "/bookings", [Role.Driver]),
        new("Nav_MyPayments", "/mes-paiements", [Role.Driver]),
        new("Nav_MyReviews", "/mes-avis", [Role.Driver]),
        new("Nav_MyComplaints", "/mes-reclamations", [Role.Driver]),
        new("Nav_Vehicles", "/vehicles", [Role.Driver]),
        new("Nav_Parkings", "/parkings", [Role.ParkingOwner]),
        new("Nav_OwnerBookings", "/owner/bookings", [Role.ParkingOwner]),
        new("Nav_Earnings", "/revenus", [Role.ParkingOwner]),
        new("Nav_OwnerFeedback", "/owner/avis", [Role.ParkingOwner]),
        new("Nav_Scanner", "/owner/scanner", [Role.ParkingOwner]),
        new("Nav_Users", "/admin/users", [Role.Administrator]),
        new("Nav_FailedRefunds", "/admin/remboursements", [Role.Administrator]),
        new("Nav_AdminComplaints", "/admin/reclamations", [Role.Administrator]),
        new("Nav_Moderation", "/admin/moderation", [Role.Administrator]),
    ];

    /// <summary>Role groups in menu order, with their title keys (contracts/navigation.md "Menu groups").</summary>
    public static readonly IReadOnlyList<(Role Role, string TitleKey)> RoleGroups =
    [
        (Role.Driver, "NavGroup_Driver"),
        (Role.ParkingOwner, "NavGroup_Owner"),
        (Role.Administrator, "NavGroup_Admin"),
    ];

    /// <summary>
    /// The menu for a set of roles: common entries first (group "General"), then one group per role held,
    /// in the order Driver, Parking Owner, Administration. An entry appears once, in the first group that
    /// may show it, even if several held roles allow it. Groups left empty are dropped.
    /// </summary>
    public static IReadOnlyList<NavGroup> BuildMenu(IEnumerable<Role> roles) => BuildMenu(roles, Items);

    /// <summary>Same as <see cref="BuildMenu(IEnumerable{Role})"/> over a given entry list (tests, later modules).</summary>
    public static IReadOnlyList<NavGroup> BuildMenu(IEnumerable<Role> roles, IReadOnlyList<NavItem> items)
    {
        var held = roles.ToHashSet();
        var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var menu = new List<NavGroup>();

        AddGroup(menu, shown, GeneralGroupKey, items.Where(i => i.Roles.Count == 0));
        foreach (var (role, titleKey) in RoleGroups.Where(g => held.Contains(g.Role)))
        {
            AddGroup(menu, shown, titleKey, items.Where(i => i.Roles.Contains(role)));
        }

        return menu;
    }

    private static void AddGroup(List<NavGroup> menu, HashSet<string> shown, string titleKey, IEnumerable<NavItem> candidates)
    {
        var items = candidates.Where(i => shown.Add(i.Href)).ToList();
        if (items.Count > 0)
        {
            menu.Add(new NavGroup(titleKey, items));
        }
    }
}
