using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Integration.Core;

/// <summary>
/// BFF endpoints <c>GET /bff/user</c>, <c>GET /bff/login</c>, <c>POST /bff/logout</c> (tasks.md T030,
/// contracts/api.md "BFF endpoints"). Written before T035; skipped until it exists.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BffEndpointsTests(SqlServerFixture sql) : IDisposable
{
    private const string WaitsForT035 = "Waits for T035 (PARK-59)";

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    [Fact(Skip = WaitsForT035)]
    public async Task User_for_anonymous_session_is_anonymous()
    {
        var session = await GetSessionAsync(_api.CreateAnonymousClient());

        Assert.Equal(SessionState.Anonymous, session.State);
        Assert.Null(session.UserId);
        Assert.Empty(session.Roles);
    }

    [Fact(Skip = WaitsForT035)]
    public async Task User_for_onboarding_session_shows_google_identity_and_no_roles()
    {
        var client = _api.CreateOnboardingClient("google-bff-1", "new.driver@example.com", "New Driver");

        var session = await GetSessionAsync(client);

        Assert.Equal(SessionState.Onboarding, session.State);
        Assert.Null(session.UserId);
        Assert.Equal("new.driver@example.com", session.Email);
        Assert.Equal("New Driver", session.DisplayName);
        Assert.Empty(session.Roles);
    }

    [Fact(Skip = WaitsForT035)]
    public async Task User_for_signed_in_session_shows_account_and_roles()
    {
        var userId = await _api.SeedUserAsync([Role.Driver, Role.ParkingOwner], email: "ann@example.com");

        var session = await GetSessionAsync(_api.CreateUserClient(userId));

        Assert.Equal(SessionState.SignedIn, session.State);
        Assert.Equal(userId, session.UserId);
        Assert.Equal("ann@example.com", session.Email);
        Assert.Equal("Test User", session.DisplayName);
        Assert.Equal([Role.Driver, Role.ParkingOwner], session.Roles.Order());
    }

    [Fact(Skip = WaitsForT035)]
    public async Task User_for_suspended_session_answers_200_with_state_suspended()
    {
        var userId = await _api.SeedUserAsync([Role.Driver], UserStatus.Suspended);

        var session = await GetSessionAsync(_api.CreateUserClient(userId));

        Assert.Equal(SessionState.Suspended, session.State);
        Assert.Equal(userId, session.UserId);
    }

    [Fact(Skip = WaitsForT035)]
    public async Task Login_challenges_google_and_comes_back_to_local_return_url()
    {
        var response = await _api.CreateAnonymousClient().GetAsync("/bff/login?returnUrl=%2Fhome");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.ToString();
        Assert.StartsWith(FakeGoogleHandler.AuthorizeUrl, location);
        Assert.Contains("redirect_uri=%2Fhome", location);
    }

    [Theory(Skip = WaitsForT035)]
    [InlineData("https%3A%2F%2Fevil.example%2F")]
    [InlineData("%2F%2Fevil.example")]
    public async Task Login_rejects_non_local_return_url(string returnUrl)
    {
        var response = await _api.CreateAnonymousClient().GetAsync($"/bff/login?returnUrl={returnUrl}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ProblemTypes.Validation, await ProblemTypeAsync(response));
    }

    [Fact(Skip = WaitsForT035)]
    public async Task Logout_returns_204()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);

        var response = await _api.CreateUserClient(userId).PostAsync("/bff/logout", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<SessionInfo> GetSessionAsync(HttpClient client)
    {
        var response = await client.GetAsync("/bff/user");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SessionInfo>())!;
    }

    private static async Task<string?> ProblemTypeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("type", out var type) ? type.GetString() : null;
    }
}
