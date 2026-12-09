using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Integration.Core;

/// <summary>
/// <c>POST /api/core/onboarding</c> (tasks.md T031, contracts/api.md "Onboarding", FR-002, FR-003,
/// FR-030). Written before T036; its skips were removed when T036 was done.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class OnboardingTests(SqlServerFixture sql) : IDisposable
{
    private const string Path = "/api/core/onboarding";

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    [Theory]
    [InlineData("Driver")]
    [InlineData("ParkingOwner")]
    [InlineData("Driver,ParkingOwner")]
    public async Task Chosen_roles_create_the_account_and_log_role_added(string roleList)
    {
        var roles = Split(roleList);
        var subject = NewSubject();
        var client = _api.CreateOnboardingClient(subject, "new.user@example.com", "New User");

        var response = await client.PostAsJsonAsync(Path, new { roles });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = (await response.Content.ReadFromJsonAsync<SessionInfo>())!;
        var expected = roles.Select(Enum.Parse<Role>).Order().ToList();
        Assert.Equal(SessionState.SignedIn, session.State);
        Assert.Equal(expected, session.Roles.Order());
        Assert.Equal("new.user@example.com", session.Email);
        Assert.Equal("New User", session.DisplayName);

        await using var db = sql.CreateDbContext();
        var user = await db.Users.Include(u => u.Roles).SingleAsync(u => u.GoogleSubject == subject);
        Assert.Equal(session.UserId, user.Id);
        Assert.Equal("new.user@example.com", user.Email);
        Assert.Equal("New User", user.DisplayName);
        Assert.Equal(UserStatus.Active, user.Status);
        Assert.Equal(expected, user.Roles.Select(r => r.Role).Order());

        var actions = await db.AccountActions.Where(a => a.TargetUserId == user.Id).ToListAsync();
        Assert.Equal(roles.Order(), actions.Select(a => a.Detail).Order());
        Assert.All(actions, a =>
        {
            Assert.Equal(AccountActionType.RoleAdded, a.Action);
            Assert.Equal(user.Id, a.ActorUserId);
        });
    }

    [Theory]
    [InlineData("""{ "roles": [1] }""", "roles")] // wrong type: a number where a role name is expected
    [InlineData("""{ "roles": [""", "roles")]       // malformed JSON inside a property: JsonException.Path names it
    [InlineData("""{ "roles": [1,] }""", "roles")]  // malformed JSON (trailing comma) inside a property
    [InlineData("""not json""", "body")]            // malformed at the root: no property to name
    [InlineData("", "body")]                        // missing body
    public async Task Unreadable_body_is_a_validation_problem_and_creates_nothing(string body, string errorKey)
    {
        // contracts/api.md common rules: an unreadable body is 400 validation, never a deserialization error.
        var subject = NewSubject();
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        var response = await _api.CreateOnboardingClient(subject).PostAsync(Path, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
        var errors = doc.RootElement.GetProperty("errors");
        Assert.Equal([errorKey], errors.EnumerateObject().Select(p => p.Name));
        Assert.NotEmpty(errors.GetProperty(errorKey).EnumerateArray());
        Assert.Equal(0, await CountUsersAsync(subject));
    }

    [Theory]
    [InlineData("Administrator")]
    [InlineData("Driver,Administrator")]
    [InlineData("")]
    public async Task Administrator_or_empty_list_is_rejected_and_creates_nothing(string roleList)
    {
        var roles = Split(roleList);
        var subject = NewSubject();

        var response = await _api.CreateOnboardingClient(subject).PostAsJsonAsync(Path, new { roles });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ProblemTypes.Validation, await ProblemTypeAsync(response));
        Assert.Equal(0, await CountUsersAsync(subject));
    }

    [Fact]
    public async Task Double_submit_from_the_same_onboarding_session_returns_409()
    {
        var subject = NewSubject();
        var client = _api.CreateOnboardingClient(subject);

        var first = await client.PostAsJsonAsync(Path, new { roles = new[] { "Driver" } });
        var second = await client.PostAsJsonAsync(Path, new { roles = new[] { "ParkingOwner" } });

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(ProblemTypes.AlreadyOnboarded, await ProblemTypeAsync(second));
        await using var db = sql.CreateDbContext();
        var user = await db.Users.Include(u => u.Roles).SingleAsync(u => u.GoogleSubject == subject);
        Assert.Equal([Role.Driver], user.Roles.Select(r => r.Role));
    }

    [Fact]
    public async Task Onboarding_session_whose_google_account_already_has_an_account_returns_409()
    {
        // Role choice already completed in another tab: the account exists, this session is still onboarding.
        var userId = await _api.SeedUserAsync([Role.ParkingOwner]);
        string subject;
        await using (var db = sql.CreateDbContext())
        {
            subject = await db.Users.Where(u => u.Id == userId).Select(u => u.GoogleSubject).SingleAsync();
        }

        var response = await _api.CreateOnboardingClient(subject).PostAsJsonAsync(Path, new { roles = new[] { "Driver" } });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ProblemTypes.AlreadyOnboarded, await ProblemTypeAsync(response));
        await using var after = sql.CreateDbContext();
        Assert.Equal([Role.ParkingOwner], await after.UserRoles.Where(r => r.UserId == userId).Select(r => r.Role).ToListAsync());
    }

    [Fact]
    public async Task Signed_in_session_gets_403()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);

        var response = await _api.CreateUserClient(userId).PostAsJsonAsync(Path, new { roles = new[] { "ParkingOwner" } });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ProblemTypes.Forbidden, await ProblemTypeAsync(response));
    }

    [Fact]
    public async Task Anonymous_session_gets_401()
    {
        var response = await _api.CreateAnonymousClient().PostAsJsonAsync(Path, new { roles = new[] { "Driver" } });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string[] Split(string roleList) => roleList.Split(',', StringSplitOptions.RemoveEmptyEntries);

    private static string NewSubject() => "google-onboarding-" + Guid.NewGuid().ToString("N");

    private async Task<int> CountUsersAsync(string googleSubject)
    {
        await using var db = sql.CreateDbContext();
        return await db.Users.CountAsync(u => u.GoogleSubject == googleSubject);
    }

    private static async Task<string?> ProblemTypeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("type", out var type) ? type.GetString() : null;
    }
}
