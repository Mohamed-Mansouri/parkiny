using Parkiny.Api.Modules.Core.Users;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Unit.Core;

/// <summary>
/// Administration rules (tasks.md T061, research.md R6, FR-004, FR-026, FR-028, FR-029): at least one
/// role; no self-suspension; no self-removal of Administrator; an Administrator may change their own
/// Driver / ParkingOwner roles; the last active Administrator is protected.
/// </summary>
public sealed class AdminRulesTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private static HashSet<Role> Roles(params Role[] roles) => [.. roles];

    [Fact]
    public void A_user_must_keep_at_least_one_role()
    {
        Assert.Equal(AdminRefusal.NoRole, AdminRules.CheckSetRoles(Actor, Other, Roles(Role.Driver), Roles(), UserStatus.Active, 2));
    }

    [Theory]
    [InlineData(new[] { Role.Driver }, new[] { Role.ParkingOwner })]
    [InlineData(new[] { Role.Driver }, new[] { Role.Driver, Role.ParkingOwner, Role.Administrator })]
    [InlineData(new[] { Role.ParkingOwner, Role.Driver }, new[] { Role.Driver })]
    public void Roles_of_another_user_can_be_changed(Role[] current, Role[] next)
    {
        Assert.Equal(AdminRefusal.None, AdminRules.CheckSetRoles(Actor, Other, Roles(current), Roles(next), UserStatus.Active, 1));
    }

    [Fact]
    public void Administrator_cannot_remove_their_own_administrator_role()
    {
        var refusal = AdminRules.CheckSetRoles(
            Actor, Actor, Roles(Role.Administrator, Role.Driver), Roles(Role.Driver), UserStatus.Active, 5);

        Assert.Equal(AdminRefusal.SelfAction, refusal);
    }

    [Theory]
    [InlineData(new[] { Role.Administrator }, new[] { Role.Administrator, Role.Driver })]
    [InlineData(new[] { Role.Administrator, Role.Driver }, new[] { Role.Administrator, Role.ParkingOwner })]
    [InlineData(new[] { Role.Administrator, Role.Driver, Role.ParkingOwner }, new[] { Role.Administrator })]
    public void Administrator_may_add_or_remove_their_own_driver_and_parking_owner_roles(Role[] current, Role[] next)
    {
        // Even as the only active Administrator: they keep Administrator.
        Assert.Equal(AdminRefusal.None, AdminRules.CheckSetRoles(Actor, Actor, Roles(current), Roles(next), UserStatus.Active, 1));
    }

    [Fact]
    public void Removing_administrator_from_the_last_active_administrator_is_refused()
    {
        var refusal = AdminRules.CheckSetRoles(Actor, Other, Roles(Role.Administrator), Roles(Role.Driver), UserStatus.Active, 1);

        Assert.Equal(AdminRefusal.LastAdmin, refusal);
    }

    [Fact]
    public void Removing_administrator_when_another_active_administrator_remains_is_allowed()
    {
        Assert.Equal(
            AdminRefusal.None,
            AdminRules.CheckSetRoles(Actor, Other, Roles(Role.Administrator), Roles(Role.Driver), UserStatus.Active, 2));
    }

    [Fact]
    public void Removing_administrator_from_a_suspended_administrator_is_allowed()
    {
        // A suspended Administrator does not count as active, so the count is not reduced.
        Assert.Equal(
            AdminRefusal.None,
            AdminRules.CheckSetRoles(Actor, Other, Roles(Role.Administrator), Roles(Role.Driver), UserStatus.Suspended, 1));
    }

    [Fact]
    public void Administrator_cannot_suspend_themselves()
    {
        Assert.Equal(AdminRefusal.SelfAction, AdminRules.CheckSuspend(Actor, Actor, Roles(Role.Administrator), UserStatus.Active, 5));
    }

    [Fact]
    public void Suspending_the_last_active_administrator_is_refused()
    {
        Assert.Equal(AdminRefusal.LastAdmin, AdminRules.CheckSuspend(Actor, Other, Roles(Role.Administrator), UserStatus.Active, 1));
    }

    [Theory]
    [InlineData(new[] { Role.Driver }, 1)]
    [InlineData(new[] { Role.Administrator }, 2)]
    public void Suspending_another_user_is_allowed_when_an_active_administrator_remains(Role[] roles, int activeAdministrators)
    {
        Assert.Equal(AdminRefusal.None, AdminRules.CheckSuspend(Actor, Other, Roles(roles), UserStatus.Active, activeAdministrators));
    }

    [Theory]
    [InlineData(new[] { "Driver" }, true)]
    [InlineData(new[] { "driver", "Administrator" }, true)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "Driver", "Driver" }, false)]
    [InlineData(new[] { "Foo" }, false)]
    [InlineData(new[] { "1" }, false)]
    public void Role_list_needs_one_or_more_distinct_role_names(string[] roles, bool valid)
    {
        Assert.Equal(valid, SetRolesValidator.Validate(new SetRolesRequest(roles)).Count == 0);
    }
}
