extern alias client;

using System.Reflection;
using Microsoft.AspNetCore.Components;
using client::Parkiny.Client.Modules.Core;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Unit.Core;

/// <summary>
/// Role-based menu (tasks.md T041, contracts/navigation.md "Menu groups", FR-013): common entries first
/// (group "General"), then one group per role held in the order Driver, Parking Owner, Administration;
/// each entry once. Titles are UI resource keys (their FR / EN text is checked by UiTextTests).
/// The grouping rules run on the full menu of contracts/navigation.md; the real menu lists only pages
/// that exist (no dead links), checked against the client's <c>@page</c> routes.
/// </summary>
public sealed class NavigationTests
{
    private const string General = "NavGroup_General: Nav_Home /home, Nav_Profile /profile";

    /// <summary>Every entry of contracts/navigation.md, once US4 and US5 have added theirs.</summary>
    private static readonly NavItem[] ContractItems =
    [
        new("Nav_Home", "/home", []),
        new("Nav_Profile", "/profile", []),
        new("Nav_Vehicles", "/vehicles", [Role.Driver]),
        new("Nav_Parkings", "/parkings", [Role.ParkingOwner]),
        new("Nav_Users", "/admin/users", [Role.Administrator]),
    ];

    public static TheoryData<Role[], string[]> RealMenus => new()
    {
        { [Role.Driver], [General, "NavGroup_Driver: Nav_FindSpace /search, Nav_MyBookings /bookings, Nav_MyPayments /mes-paiements, Nav_MyReviews /mes-avis, Nav_MyComplaints /mes-reclamations, Nav_Vehicles /vehicles"] },
        { [Role.ParkingOwner], [General, "NavGroup_Owner: Nav_Parkings /parkings, Nav_OwnerBookings /owner/bookings, Nav_Earnings /revenus, Nav_OwnerFeedback /owner/avis, Nav_Scanner /owner/scanner"] },
        { [Role.Administrator], [General, "NavGroup_Admin: Nav_Users /admin/users, Nav_FailedRefunds /admin/remboursements, Nav_AdminComplaints /admin/reclamations, Nav_Moderation /admin/moderation"] },
        {
            [Role.Administrator, Role.ParkingOwner, Role.Driver],
            [General, "NavGroup_Driver: Nav_FindSpace /search, Nav_MyBookings /bookings, Nav_MyPayments /mes-paiements, Nav_MyReviews /mes-avis, Nav_MyComplaints /mes-reclamations, Nav_Vehicles /vehicles", "NavGroup_Owner: Nav_Parkings /parkings, Nav_OwnerBookings /owner/bookings, Nav_Earnings /revenus, Nav_OwnerFeedback /owner/avis, Nav_Scanner /owner/scanner", "NavGroup_Admin: Nav_Users /admin/users, Nav_FailedRefunds /admin/remboursements, Nav_AdminComplaints /admin/reclamations, Nav_Moderation /admin/moderation"]
        },
    };

    [Theory]
    [MemberData(nameof(RealMenus))]
    public void Real_menu_lists_only_the_pages_built_so_far(Role[] roles, string[] expected)
    {
        Assert.Equal(expected, Describe(Navigation.BuildMenu(roles)));
    }

    [Fact]
    public void Every_menu_entry_and_home_shortcut_points_to_an_existing_page()
    {
        var routes = typeof(Shortcuts).Assembly.GetTypes()
            .SelectMany(t => t.GetCustomAttributes<RouteAttribute>())
            .Select(r => r.Template)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var links = Navigation.Items.Select(i => i.Href)
            .Concat(Shortcuts.For([Role.Driver, Role.ParkingOwner, Role.Administrator]).Select(s => s.Href));

        Assert.All(links, href => Assert.True(routes.Contains(href), $"No page has the route {href}."));
    }

    public static TheoryData<Role[], string[]> RoleSets => new()
    {
        {
            [Role.Driver],
            [General, "NavGroup_Driver: Nav_Vehicles /vehicles"]
        },
        {
            [Role.ParkingOwner],
            [General, "NavGroup_Owner: Nav_Parkings /parkings"]
        },
        {
            [Role.ParkingOwner, Role.Driver],
            [General, "NavGroup_Driver: Nav_Vehicles /vehicles", "NavGroup_Owner: Nav_Parkings /parkings"]
        },
        {
            [Role.Administrator],
            [General, "NavGroup_Admin: Nav_Users /admin/users"]
        },
        {
            [Role.Administrator, Role.Driver],
            [General, "NavGroup_Driver: Nav_Vehicles /vehicles", "NavGroup_Admin: Nav_Users /admin/users"]
        },
    };

    [Theory]
    [MemberData(nameof(RoleSets))]
    public void Menu_has_the_expected_groups_and_entries_in_order(Role[] roles, string[] expected)
    {
        var menu = Navigation.BuildMenu(roles, ContractItems);

        Assert.Equal(expected, Describe(menu));
    }

    [Theory]
    [MemberData(nameof(RoleSets))]
    public void Each_entry_appears_once(Role[] roles, string[] _)
    {
        var hrefs = Navigation.BuildMenu(roles, ContractItems).SelectMany(g => g.Items).Select(i => i.Href).ToList();

        Assert.Equal(hrefs.Distinct().Count(), hrefs.Count);
    }

    [Fact]
    public void Repeated_roles_give_the_same_menu()
    {
        Assert.Equal(
            Describe(Navigation.BuildMenu([Role.Driver], ContractItems)),
            Describe(Navigation.BuildMenu([Role.Driver, Role.Driver], ContractItems)));
    }

    [Fact]
    public void No_role_gives_only_the_common_entries()
    {
        Assert.Equal([General], Describe(Navigation.BuildMenu([], ContractItems)));
        Assert.Equal([General], Describe(Navigation.BuildMenu([])));
    }

    [Fact]
    public void Entry_allowed_to_several_held_roles_appears_once_in_the_first_group()
    {
        NavItem[] items =
        [
            new("Home", "/home", []),
            new("Map", "/map", [Role.Driver, Role.ParkingOwner]),
            new("Vehicles", "/vehicles", [Role.Driver]),
            new("Parkings", "/parkings", [Role.ParkingOwner]),
        ];

        var both = Navigation.BuildMenu([Role.Driver, Role.ParkingOwner], items);
        var ownerOnly = Navigation.BuildMenu([Role.ParkingOwner], items);

        Assert.Equal(
            ["NavGroup_General: Home /home", "NavGroup_Driver: Map /map, Vehicles /vehicles", "NavGroup_Owner: Parkings /parkings"],
            Describe(both));
        Assert.Equal(["NavGroup_General: Home /home", "NavGroup_Owner: Map /map, Parkings /parkings"], Describe(ownerOnly));
    }

    [Fact]
    public void Role_group_with_nothing_left_is_dropped()
    {
        NavItem[] items =
        [
            new("Home", "/home", []),
            new("Map", "/map", [Role.Driver, Role.ParkingOwner]),
        ];

        var menu = Navigation.BuildMenu([Role.Driver, Role.ParkingOwner], items);

        Assert.Equal(["NavGroup_General: Home /home", "NavGroup_Driver: Map /map"], Describe(menu));
    }

    /// <summary>"GroupKey: TitleKey href, TitleKey href" per group, so a failure shows the whole menu.</summary>
    private static List<string> Describe(IEnumerable<NavGroup> menu) =>
        menu.Select(g => $"{g.TitleKey}: {string.Join(", ", g.Items.Select(i => $"{i.TitleKey} {i.Href}"))}").ToList();
}
