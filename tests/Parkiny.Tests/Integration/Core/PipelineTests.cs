using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Integration.Core;

/// <summary>
/// The shared request pipeline (tasks.md T029): authentication, CSRF header, suspension,
/// roles loaded from the database on every request, and the policies of research.md R5.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PipelineTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Anonymous_api_call_returns_401()
    {
        var response = await _api.CreateAnonymousClient().GetAsync("/api/test/whoami");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Api_call_without_csrf_header_returns_403()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);

        var response = await _api.CreateUserClient(userId, csrf: false).GetAsync("/api/test/whoami");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ProblemTypes.Forbidden, await ProblemTypeAsync(response));
    }

    [Fact]
    public async Task Active_user_passes_and_gets_roles_from_database()
    {
        var userId = await _api.SeedUserAsync([Role.Driver, Role.ParkingOwner]);

        var response = await _api.CreateUserClient(userId).GetAsync("/api/test/whoami");

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<WhoAmI>();
        Assert.Equal(userId, body!.UserId);
        Assert.Equal([Role.Driver, Role.ParkingOwner], body.Roles.Order());
    }

    [Fact]
    public async Task Suspended_user_gets_403_account_suspended()
    {
        var userId = await _api.SeedUserAsync([Role.Driver], UserStatus.Suspended);

        var response = await _api.CreateUserClient(userId).GetAsync("/api/test/whoami");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ProblemTypes.AccountSuspended, await ProblemTypeAsync(response));
    }

    [Fact]
    public async Task Suspension_and_reactivation_apply_on_next_request()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(userId);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/test/whoami")).StatusCode);

        await _api.SetStatusAsync(userId, UserStatus.Suspended);
        var blocked = await client.GetAsync("/api/test/whoami");
        Assert.Equal(ProblemTypes.AccountSuspended, await ProblemTypeAsync(blocked));

        await _api.SetStatusAsync(userId, UserStatus.Active);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/test/whoami")).StatusCode);
    }

    [Fact]
    public async Task Role_change_in_database_is_visible_on_next_request()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(userId);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/test/driver")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/test/admin")).StatusCode);

        await _api.SetRolesAsync(userId, [Role.ParkingOwner, Role.Administrator]);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/test/driver")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/test/admin")).StatusCode);
    }

    [Fact]
    public async Task Cookie_for_deleted_account_is_treated_as_anonymous()
    {
        var response = await _api.CreateUserClient(Guid.NewGuid()).GetAsync("/api/test/whoami");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Onboarding_session_cannot_use_regular_endpoints()
    {
        var response = await _api.CreateOnboardingClient("google-new-1").GetAsync("/api/test/whoami");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Onboarding_policy_allows_only_onboarding_sessions()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);

        var onboarding = await _api.CreateOnboardingClient("google-new-2").PostAsync("/api/test/onboarding", null);
        var signedIn = await _api.CreateUserClient(userId).PostAsync("/api/test/onboarding", null);
        var anonymous = await _api.CreateAnonymousClient().PostAsync("/api/test/onboarding", null);

        Assert.Equal(HttpStatusCode.OK, onboarding.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, signedIn.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task Unknown_api_route_returns_404_problem_not_client_page()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);

        var response = await _api.CreateUserClient(userId).GetAsync("/api/core/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ProblemTypes.NotFound, await ProblemTypeAsync(response));
    }

    [Fact]
    public async Task Unknown_bff_route_returns_404_problem_for_anonymous_caller()
    {
        var response = await _api.CreateAnonymousClient().GetAsync("/bff/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ProblemTypes.NotFound, await ProblemTypeAsync(response));
    }

    [Fact]
    public async Task Unknown_bff_route_returns_404_problem_for_signed_in_user()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);

        var response = await _api.CreateUserClient(userId).GetAsync("/bff/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ProblemTypes.NotFound, await ProblemTypeAsync(response));
    }

    private static async Task<string?> ProblemTypeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("type", out var type) ? type.GetString() : null;
    }

    private sealed record WhoAmI(Guid? UserId, List<Role> Roles);
}
