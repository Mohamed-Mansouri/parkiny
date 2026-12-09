using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Integration.Core;

/// <summary>
/// <c>/api/core/admin/users</c> (tasks.md T062, contracts/api.md "Administration", FR-025–FR-030,
/// SC-005). Each test resets the core tables so admin counts and search results are exact.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminEndpointsTests : IAsyncLifetime
{
    private const string Path = "/api/core/admin/users";

    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public AdminEndpointsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
    }

    public Task InitializeAsync() => _sql.ResetAsync();

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task List_shows_every_user_with_name_email_roles_status_and_sign_up_date()
    {
        var admin = await _api.SeedUserAsync([Role.Administrator], email: "admin@example.com");
        var driver = await _api.SeedUserAsync([Role.ParkingOwner, Role.Driver], UserStatus.Suspended, "driver@example.com");

        var page = await _api.CreateUserClient(admin).GetFromJsonAsync<Page<UserSummary>>(Path);

        Assert.Equal(2, page!.Total);
        Assert.Equal(1, page.PageNumber);
        Assert.Equal(25, page.PageSize);
        var listed = page.Items.Single(u => u.Id == driver);
        Assert.Equal("driver@example.com", listed.Email);
        Assert.Equal("Test User", listed.DisplayName);
        Assert.Equal([Role.Driver, Role.ParkingOwner], listed.Roles);
        Assert.Equal(UserStatus.Suspended, listed.Status);
        await using var db = _sql.CreateDbContext();
        Assert.Equal(await db.Users.Where(u => u.Id == driver).Select(u => u.CreatedAt).SingleAsync(), listed.CreatedAt);
    }

    [Fact]
    public async Task Page_json_has_the_contract_shape()
    {
        var admin = await _api.SeedUserAsync([Role.Administrator]);

        using var doc = JsonDocument.Parse(await _api.CreateUserClient(admin).GetStringAsync(Path));

        Assert.Equal(["items", "page", "pageSize", "total"], doc.RootElement.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(
            ["createdAt", "displayName", "email", "id", "roles", "status"],
            doc.RootElement.GetProperty("items")[0].EnumerateObject().Select(p => p.Name).Order());
    }

    [Theory]
    [InlineData("amira", 1)]       // name, any case
    [InlineData("BEN SALAH", 1)]
    [InlineData("example.tn", 2)]  // email
    [InlineData("nobody", 0)]
    [InlineData("", 4)]            // empty: everyone
    public async Task Search_matches_name_or_email(string search, int expected)
    {
        var admin = await _api.SeedUserAsync([Role.Administrator], email: "admin@example.com");
        await SeedNamedAsync("Amira Ben Salah", "amira@example.tn");
        await SeedNamedAsync("Youssef Trabelsi", "youssef@example.tn");
        await SeedNamedAsync("Med", "med@example.com");

        var page = await _api.CreateUserClient(admin).GetFromJsonAsync<Page<UserSummary>>($"{Path}?search={Uri.EscapeDataString(search)}");

        Assert.Equal(expected, page!.Total);
        Assert.Equal(expected, page.Items.Count);
    }

    [Fact]
    public async Task List_is_paged_25_by_default()
    {
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        for (var i = 0; i < 29; i++)
        {
            await _api.SeedUserAsync([Role.Driver]);
        }

        var client = _api.CreateUserClient(admin);
        var first = await client.GetFromJsonAsync<Page<UserSummary>>(Path);
        var second = await client.GetFromJsonAsync<Page<UserSummary>>($"{Path}?page=2");
        var small = await client.GetFromJsonAsync<Page<UserSummary>>($"{Path}?page=3&pageSize=10");

        Assert.Equal((30, 25, 25), (first!.Total, first.PageSize, first.Items.Count));
        Assert.Equal((2, 5), (second!.PageNumber, second.Items.Count));
        Assert.Empty(first.Items.Select(u => u.Id).Intersect(second.Items.Select(u => u.Id)));
        Assert.Equal((3, 10, 10), (small!.PageNumber, small.PageSize, small.Items.Count));
    }

    [Fact]
    public async Task Set_roles_replaces_them_logs_each_change_and_applies_on_the_next_request()
    {
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        var user = await _api.SeedUserAsync([Role.Driver]);
        var userClient = _api.CreateUserClient(user);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/core/me/vehicles")).StatusCode);

        var response = await _api.CreateUserClient(admin).PutAsJsonAsync($"{Path}/{user}/roles", new { roles = new[] { "ParkingOwner", "Administrator" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = (await response.Content.ReadFromJsonAsync<UserSummary>())!;
        Assert.Equal([Role.ParkingOwner, Role.Administrator], summary.Roles);

        // New roles on the user's very next request and in their session.
        Assert.Equal(HttpStatusCode.Forbidden, (await userClient.GetAsync("/api/core/me/vehicles")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync(Path)).StatusCode);
        var session = await userClient.GetFromJsonAsync<SessionInfo>("/bff/user");
        Assert.Equal([Role.ParkingOwner, Role.Administrator], session!.Roles.Order());

        await using var db = _sql.CreateDbContext();
        var actions = await db.AccountActions.Where(a => a.TargetUserId == user).OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(
            ["RoleRemoved Driver", "RoleAdded ParkingOwner", "RoleAdded Administrator"],
            actions.Select(a => $"{a.Action} {a.Detail}"));
        Assert.All(actions, a => Assert.Equal(admin, a.ActorUserId));
    }

    [Theory]
    [InlineData("""{ "roles": [] }""")]
    [InlineData("""{ "roles": ["Foo"] }""")]
    [InlineData("""{ "roles": ["Driver", "driver"] }""")]
    public async Task Set_roles_with_no_role_or_unknown_or_repeated_role_is_400(string body)
    {
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        var user = await _api.SeedUserAsync([Role.Driver]);
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        var response = await _api.CreateUserClient(admin).PutAsync($"{Path}/{user}/roles", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ProblemTypes.Validation, await ProblemTypeAsync(response));
        Assert.Equal([Role.Driver], await RolesAsync(user));
    }

    [Fact]
    public async Task Admin_removing_their_own_administrator_role_gets_self_action_forbidden()
    {
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        await _api.SeedUserAsync([Role.Administrator]); // not the last one: the self rule alone refuses

        var response = await _api.CreateUserClient(admin).PutAsJsonAsync($"{Path}/{admin}/roles", new { roles = new[] { "Driver" } });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ProblemTypes.SelfActionForbidden, await ProblemTypeAsync(response));
        Assert.Equal([Role.Administrator], await RolesAsync(admin));
    }

    [Fact]
    public async Task Admin_changing_their_own_driver_and_parking_owner_roles_gets_200()
    {
        var admin = await _api.SeedUserAsync([Role.Administrator]); // the only admin

        var add = await _api.CreateUserClient(admin).PutAsJsonAsync($"{Path}/{admin}/roles", new { roles = new[] { "Administrator", "Driver", "ParkingOwner" } });
        var remove = await _api.CreateUserClient(admin).PutAsJsonAsync($"{Path}/{admin}/roles", new { roles = new[] { "Administrator", "ParkingOwner" } });

        Assert.Equal(HttpStatusCode.OK, add.StatusCode);
        Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
        Assert.Equal([Role.ParkingOwner, Role.Administrator], await RolesAsync(admin));
    }

    [Fact]
    public async Task Removing_administrator_from_the_last_other_active_admin_is_allowed_but_not_from_the_last()
    {
        var first = await _api.SeedUserAsync([Role.Administrator]);
        var second = await _api.SeedUserAsync([Role.Administrator]);

        // first demotes second: one active admin left (first).
        var demote = await _api.CreateUserClient(first).PutAsJsonAsync($"{Path}/{second}/roles", new { roles = new[] { "Driver" } });
        // second is no longer an Administrator, so it can't demote first.
        var back = await _api.CreateUserClient(second).PutAsJsonAsync($"{Path}/{first}/roles", new { roles = new[] { "Driver" } });

        Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, back.StatusCode);
        Assert.Equal(ProblemTypes.Forbidden, await ProblemTypeAsync(back));
        Assert.Equal([Role.Administrator], await RolesAsync(first));
    }

    [Fact]
    public async Task Service_refuses_to_remove_or_suspend_the_last_active_admin_and_counts_only_active_ones()
    {
        // Through the API the caller is always another active admin, so last_admin only happens in a race
        // (tests below). Here the service is called directly with an actor that holds no role.
        var last = await _api.SeedUserAsync([Role.Administrator]);
        await _api.SeedUserAsync([Role.Administrator], UserStatus.Suspended); // does not count
        var actor = Guid.NewGuid();

        await using var scope = _api.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<Parkiny.Api.Modules.Core.Users.IAdminUserService>();
        var demote = await service.SetRolesAsync(actor, last, new SetRolesRequest(["Driver"]));
        var suspend = await service.SuspendAsync(actor, last);

        Assert.Equal(Parkiny.Api.Modules.Core.Users.AdminOutcome.LastAdmin, demote.Outcome);
        Assert.Equal(Parkiny.Api.Modules.Core.Users.AdminOutcome.LastAdmin, suspend.Outcome);
        Assert.Equal([Role.Administrator], await RolesAsync(last));
        Assert.Equal(UserStatus.Active, await StatusAsync(last));
    }

    [Fact]
    public async Task Two_admins_demoting_each_other_at_the_same_moment_leave_one_admin()
    {
        for (var run = 0; run < 5; run++)
        {
            await _sql.ResetAsync();
            var a = await _api.SeedUserAsync([Role.Administrator]);
            var b = await _api.SeedUserAsync([Role.Administrator]);

            var results = await Task.WhenAll(
                _api.CreateUserClient(a).PutAsJsonAsync($"{Path}/{b}/roles", new { roles = new[] { "Driver" } }),
                _api.CreateUserClient(b).PutAsJsonAsync($"{Path}/{a}/roles", new { roles = new[] { "Driver" } }));

            // One wins; the other is refused: last_admin, or 403 if it was checked after the first committed.
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
            var refused = results.Single(r => r.StatusCode != HttpStatusCode.OK);
            Assert.Contains(refused.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.Forbidden });
            await using var db = _sql.CreateDbContext();
            Assert.Equal(1, await db.UserRoles.CountAsync(r => r.Role == Role.Administrator));
        }
    }

    [Fact]
    public async Task Two_admins_suspending_each_other_at_the_same_moment_leave_one_active_admin()
    {
        for (var run = 0; run < 5; run++)
        {
            await _sql.ResetAsync();
            var a = await _api.SeedUserAsync([Role.Administrator]);
            var b = await _api.SeedUserAsync([Role.Administrator]);

            var results = await Task.WhenAll(
                _api.CreateUserClient(a).PostAsync($"{Path}/{b}/suspend", null),
                _api.CreateUserClient(b).PostAsync($"{Path}/{a}/suspend", null));

            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
            await using var db = _sql.CreateDbContext();
            Assert.Equal(1, await db.Users.CountAsync(u => u.Status == UserStatus.Active));
        }
    }

    [Fact]
    public async Task Suspend_blocks_the_user_on_their_next_request_and_reactivate_gives_access_back()
    {
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        var user = await _api.SeedUserAsync([Role.Driver]);
        var adminClient = _api.CreateUserClient(admin);
        var userClient = _api.CreateUserClient(user);
        await userClient.PostAsJsonAsync("/api/core/me/vehicles", new { plate = "123 TU 4567", type = "Car" });

        var suspend = await adminClient.PostAsync($"{Path}/{user}/suspend", null);

        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);
        Assert.Equal(UserStatus.Suspended, (await suspend.Content.ReadFromJsonAsync<UserSummary>())!.Status);
        var blocked = await userClient.GetAsync("/api/core/me");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal(ProblemTypes.AccountSuspended, await ProblemTypeAsync(blocked));
        Assert.Equal(SessionState.Suspended, (await userClient.GetFromJsonAsync<SessionInfo>("/bff/user"))!.State);

        var reactivate = await adminClient.PostAsync($"{Path}/{user}/reactivate", null);

        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        var session = await userClient.GetFromJsonAsync<SessionInfo>("/bff/user");
        Assert.Equal(SessionState.SignedIn, session!.State);
        Assert.Equal([Role.Driver], session.Roles);
        var vehicles = await userClient.GetFromJsonAsync<List<VehicleDto>>("/api/core/me/vehicles");
        Assert.Equal(["123TU4567"], vehicles!.Select(v => v.Plate));

        await using var db = _sql.CreateDbContext();
        var actions = await db.AccountActions.Where(a => a.TargetUserId == user).OrderBy(a => a.Id).ToListAsync();
        Assert.Equal([AccountActionType.Suspended, AccountActionType.Reactivated], actions.Select(a => a.Action));
        Assert.All(actions, a => Assert.Equal((admin, ""), (a.ActorUserId!.Value, a.Detail)));
    }

    [Fact]
    public async Task Admin_suspending_themselves_gets_self_action_forbidden()
    {
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        await _api.SeedUserAsync([Role.Administrator]);

        var response = await _api.CreateUserClient(admin).PostAsync($"{Path}/{admin}/suspend", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ProblemTypes.SelfActionForbidden, await ProblemTypeAsync(response));
        Assert.Equal(UserStatus.Active, await StatusAsync(admin));
    }

    [Fact]
    public async Task Suspending_or_reactivating_twice_changes_nothing_the_second_time()
    {
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        var user = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(admin);

        await client.PostAsync($"{Path}/{user}/suspend", null);
        var again = await client.PostAsync($"{Path}/{user}/suspend", null);
        await client.PostAsync($"{Path}/{user}/reactivate", null);
        var reactivateAgain = await client.PostAsync($"{Path}/{user}/reactivate", null);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reactivateAgain.StatusCode);
        await using var db = _sql.CreateDbContext();
        Assert.Equal(2, await db.AccountActions.CountAsync(a => a.TargetUserId == user));
    }

    [Fact]
    public async Task Unknown_user_is_404()
    {
        var admin = await _api.SeedUserAsync([Role.Administrator]);
        var client = _api.CreateUserClient(admin);
        var unknown = Guid.NewGuid();

        var roles = await client.PutAsJsonAsync($"{Path}/{unknown}/roles", new { roles = new[] { "Driver" } });
        var suspend = await client.PostAsync($"{Path}/{unknown}/suspend", null);
        var reactivate = await client.PostAsync($"{Path}/{unknown}/reactivate", null);

        Assert.All([roles, suspend, reactivate], r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
    }

    [Theory]
    [InlineData(Role.Driver)]
    [InlineData(Role.ParkingOwner)]
    public async Task Non_admin_gets_403_on_every_admin_endpoint(Role role)
    {
        var user = await _api.SeedUserAsync([role]);
        var target = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(user);

        var responses = new[]
        {
            await client.GetAsync(Path),
            await client.PutAsJsonAsync($"{Path}/{target}/roles", new { roles = new[] { "Administrator" } }),
            await client.PostAsync($"{Path}/{target}/suspend", null),
            await client.PostAsync($"{Path}/{target}/reactivate", null),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal(UserStatus.Active, await StatusAsync(target));
        Assert.Equal([Role.Driver], await RolesAsync(target));
    }

    [Fact]
    public async Task Suspended_admin_and_anonymous_are_refused()
    {
        var suspended = await _api.SeedUserAsync([Role.Administrator], UserStatus.Suspended);

        var blocked = await _api.CreateUserClient(suspended).GetAsync(Path);
        var anonymous = await _api.CreateAnonymousClient().GetAsync(Path);

        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal(ProblemTypes.AccountSuspended, await ProblemTypeAsync(blocked));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    private async Task SeedNamedAsync(string name, string email)
    {
        var id = await _api.SeedUserAsync([Role.Driver], email: email);
        await using var db = _sql.CreateDbContext();
        await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, name));
    }

    private async Task<List<Role>> RolesAsync(Guid userId)
    {
        await using var db = _sql.CreateDbContext();
        var roles = await db.UserRoles.Where(r => r.UserId == userId).Select(r => r.Role).ToListAsync();
        return [.. roles.Order()];
    }

    private async Task<UserStatus> StatusAsync(Guid userId)
    {
        await using var db = _sql.CreateDbContext();
        return await db.Users.Where(u => u.Id == userId).Select(u => u.Status).SingleAsync();
    }

    private static async Task<string?> ProblemTypeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("type", out var type) ? type.GetString() : null;
    }
}
