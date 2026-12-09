using Parkiny.Shared.Core;

namespace Parkiny.Tests.Unit.Core;

/// <summary>
/// Role-based menu (tasks.md T041, contracts/navigation.md "Menu groups", FR-013): common entries first
/// (group "General"), then one group per role held in the order Driver, Parking Owner, Administration;
/// each entry once. Titles are UI resource keys (their FR / EN text is checked by UiTextTests).
/// Done after T042 so it tests the real <see cref="Navigation.BuildMenu(IEnumerable{Role})"/>.
/// </summary>
public sealed class NavigationTests
{
    private const string General = "NavGroup_General: Nav_Home /home, Nav_Profile /profile";

    public static TheoryData<Role[], string[]> RoleSets => new()
    {
        {
            [Role.Driver],
            [General, "NavGroup_Driver: Nav_Vehicles /vehicles"]
        },
        {
            [Role.ParkingOwner],
            [General, "NavGroup_Owner: Nav_Parkings /owner"]
        },
        {
            [Role.ParkingOwner, Role.Driver],
            [General, "NavGroup_Driver: Nav_Vehicles /vehicles", "NavGroup_Owner: Nav_Parkings /owner"]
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
        var menu = Navigation.BuildMenu(roles);

        Assert.Equal(expected, Describe(menu));
    }

    [Theory]
    [MemberData(nameof(RoleSets))]
    public void Each_entry_appears_once(Role[] roles, string[] _)
    {
        var hrefs = Navigation.BuildMenu(roles).SelectMany(g => g.Items).Select(i => i.Href).ToList();

        Assert.Equal(hrefs.Distinct().Count(), hrefs.Count);
    }

    [Fact]
    public void Repeated_roles_give_the_same_menu()
    {
        Assert.Equal(Describe(Navigation.BuildMenu([Role.Driver])), Describe(Navigation.BuildMenu([Role.Driver, Role.Driver])));
    }

    [Fact]
    public void No_role_gives_only_the_common_entries()
    {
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
            new("Parkings", "/owner", [Role.ParkingOwner]),
        ];

        var both = Navigation.BuildMenu([Role.Driver, Role.ParkingOwner], items);
        var ownerOnly = Navigation.BuildMenu([Role.ParkingOwner], items);

        Assert.Equal(
            ["NavGroup_General: Home /home", "NavGroup_Driver: Map /map, Vehicles /vehicles", "NavGroup_Owner: Parkings /owner"],
            Describe(both));
        Assert.Equal(["NavGroup_General: Home /home", "NavGroup_Owner: Map /map, Parkings /owner"], Describe(ownerOnly));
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
