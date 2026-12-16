extern alias client;

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using client::Parkiny.Client.Auth;
using client::Parkiny.Client.Modules.Core;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Unit.Core;

/// <summary>contracts/navigation.md route rules (T040) and home shortcuts (T039).</summary>
public sealed class RouteGuardTests
{
    private static ClaimsPrincipal Anonymous => new(new ClaimsIdentity());

    private static ClaimsPrincipal Session(SessionState state, params Role[] roles)
    {
        var claims = new List<Claim> { new(BffAuthenticationStateProvider.StateClaim, state.ToString()) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r.ToString())));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "bff", ClaimTypes.Name, ClaimTypes.Role));
    }

    [Theory]
    [InlineData("vehicles", "/bff/login?returnUrl=%2Fvehicles")]
    [InlineData("admin/users?q=ann", "/bff/login?returnUrl=%2Fadmin%2Fusers%3Fq%3Dann")]
    [InlineData("", "/bff/login?returnUrl=%2F")]
    public void Anonymous_on_a_protected_route_goes_to_sign_in_and_back(string path, string expected)
    {
        Assert.Equal(expected, RouteGuard.ForRefusal(Anonymous, path));
        Assert.True(RouteGuard.NeedsPageLoad(expected));
    }

    [Theory]
    [InlineData("")]
    [InlineData("home")]
    [InlineData("denied")]
    [InlineData("vehicles?x=1")]
    public void Onboarding_session_is_kept_on_welcome(string path)
    {
        var user = Session(SessionState.Onboarding);
        Assert.Equal(RouteGuard.WelcomePath, RouteGuard.ForSession(user, path));
        Assert.Equal(RouteGuard.WelcomePath, RouteGuard.ForRefusal(user, path));
    }

    [Theory]
    [InlineData("welcome")]
    [InlineData("Welcome/")]
    [InlineData("welcome?x=1")]
    public void Onboarding_session_on_welcome_stays(string path) =>
        Assert.Null(RouteGuard.ForSession(Session(SessionState.Onboarding), path));

    [Theory]
    [InlineData("")]
    [InlineData("home")]
    [InlineData("welcome")]
    public void Suspended_session_is_kept_on_suspended(string path)
    {
        var user = Session(SessionState.Suspended);
        Assert.Equal(RouteGuard.SuspendedPath, RouteGuard.ForSession(user, path));
        Assert.Equal(RouteGuard.SuspendedPath, RouteGuard.ForRefusal(user, path));
        Assert.Null(RouteGuard.ForSession(user, "suspended"));
    }

    [Fact]
    public void Signed_in_user_is_not_moved_by_the_session_rules() =>
        Assert.Null(RouteGuard.ForSession(Session(SessionState.SignedIn, Role.Driver), "home"));

    [Fact]
    public void Signed_in_user_refused_by_a_role_page_goes_to_denied() =>
        Assert.Equal(RouteGuard.DeniedPath, RouteGuard.ForRefusal(Session(SessionState.SignedIn, Role.Driver), "admin/users"));

    [Fact]
    public void Signed_in_user_back_on_welcome_goes_home() =>
        Assert.Equal(RouteGuard.HomePath, RouteGuard.ForRefusal(Session(SessionState.SignedIn, Role.Driver), "welcome"));

    [Theory]
    [InlineData("suspended")]
    [InlineData("Suspended/")]
    [InlineData("suspended?x=1")]
    public void Active_user_on_suspended_goes_home(string path)
    {
        var user = Session(SessionState.SignedIn, Role.Driver);
        Assert.Null(RouteGuard.ForSession(user, path));
        Assert.Equal(RouteGuard.HomePath, RouteGuard.ForRefusal(user, path));
    }

    [Theory]
    [InlineData(SessionState.SignedIn, ClientPolicies.SignedIn)]
    [InlineData(SessionState.Onboarding, ClientPolicies.Onboarding)]
    [InlineData(SessionState.Suspended, ClientPolicies.Suspended)]
    public async Task Each_policy_admits_only_its_session_state(SessionState state, string policy)
    {
        var services = new ServiceCollection().AddLogging().AddAuthorizationCore(ClientPolicies.Configure).BuildServiceProvider();
        var authorization = services.GetRequiredService<IAuthorizationService>();

        foreach (var other in Enum.GetValues<SessionState>())
        {
            var user = other == SessionState.Anonymous ? Anonymous : Session(other);
            var result = await authorization.AuthorizeAsync(user, policy);
            Assert.Equal(other == state, result.Succeeded);
        }
    }

    [Fact]
    public void Home_shortcuts_follow_the_roles_in_menu_order_then_profile()
    {
        Assert.Equal(
            ["/search", "/bookings", "/vehicles", "/parkings", "/owner/bookings", "/owner/scanner", "/admin/users", "/profile"],
            Shortcuts.For([Role.Administrator, Role.ParkingOwner, Role.Driver]).Select(s => s.Href));
        Assert.Equal(["/search", "/bookings", "/vehicles", "/profile"], Shortcuts.For([Role.Driver]).Select(s => s.Href));
        Assert.Equal(["/profile"], Shortcuts.For([]).Select(s => s.Href));
        Assert.Equal(
            ["HomeGroup_Driver", "HomeGroup_General"],
            Shortcuts.GroupsFor([Role.Driver]).Select(g => g.TitleKey)); // the Driver's three pages share one group
    }
}
