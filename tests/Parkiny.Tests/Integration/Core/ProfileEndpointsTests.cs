using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Integration.Core;

/// <summary>
/// <c>GET/PUT /api/core/me</c> and <c>POST /api/core/me/roles</c> (tasks.md T050, contracts/api.md
/// "My profile and roles", FR-018, FR-019, FR-030).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ProfileEndpointsTests(SqlServerFixture sql) : IDisposable
{
    private const string MePath = "/api/core/me";
    private const string RolesPath = "/api/core/me/roles";

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Get_returns_the_callers_profile()
    {
        var userId = await _api.SeedUserAsync([Role.ParkingOwner, Role.Driver], email: $"me-{Guid.NewGuid():N}@example.com");

        var response = await _api.CreateUserClient(userId).GetAsync(MePath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = (await response.Content.ReadFromJsonAsync<Profile>())!;
        await using var db = sql.CreateDbContext();
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        Assert.Equal(userId, profile.Id);
        Assert.Equal(user.Email, profile.Email);
        Assert.Equal("Test User", profile.DisplayName);
        Assert.Null(profile.Phone);
        Assert.Equal([Role.Driver, Role.ParkingOwner], profile.Roles);
        Assert.Equal(user.CreatedAt, profile.CreatedAt);
    }

    [Fact]
    public async Task Get_uses_the_contract_json_shape()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);

        using var doc = JsonDocument.Parse(await _api.CreateUserClient(userId).GetStringAsync(MePath));

        Assert.Equal(
            ["createdAt", "displayName", "email", "id", "phone", "roles"],
            doc.RootElement.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Driver", doc.RootElement.GetProperty("roles")[0].GetString());
    }

    [Fact]
    public async Task Put_saves_trimmed_name_and_phone_without_spaces()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);
        var before = await UpdatedAtAsync(userId);

        var response = await _api.CreateUserClient(userId).PutAsJsonAsync(MePath, new { displayName = "  Nouveau Nom ", phone = "+33 6 12 34 56 78" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = (await response.Content.ReadFromJsonAsync<Profile>())!;
        Assert.Equal("Nouveau Nom", profile.DisplayName);
        Assert.Equal("+33612345678", profile.Phone);

        await using var db = sql.CreateDbContext();
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        Assert.Equal("Nouveau Nom", user.DisplayName);
        Assert.Equal("+33612345678", user.Phone);
        Assert.True(user.UpdatedAt > before);
    }

    [Fact]
    public async Task Put_with_empty_phone_clears_it()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(userId);
        await client.PutAsJsonAsync(MePath, new { displayName = "Name", phone = "+33612345678" });

        var response = await client.PutAsJsonAsync(MePath, new { displayName = "Name", phone = "" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = sql.CreateDbContext();
        Assert.Null(await db.Users.Where(u => u.Id == userId).Select(u => u.Phone).SingleAsync());
    }

    [Theory]
    [InlineData("", null, "displayName")]
    [InlineData(" A ", null, "displayName")]
    [InlineData("Valid Name", "0612345678", "phone")]
    [InlineData("Valid Name", "+1234567", "phone")]
    public async Task Put_with_invalid_values_returns_400_and_saves_nothing(string name, string? phone, string field)
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);

        var response = await _api.CreateUserClient(userId).PutAsJsonAsync(MePath, new { displayName = name, phone });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal([field], doc.RootElement.GetProperty("errors").EnumerateObject().Select(p => p.Name));
        await using var db = sql.CreateDbContext();
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        Assert.Equal("Test User", user.DisplayName);
        Assert.Null(user.Phone);
    }

    [Fact]
    public async Task Put_cannot_change_email_or_roles()
    {
        var userId = await _api.SeedUserAsync([Role.Driver], email: $"fixed-{Guid.NewGuid():N}@example.com");

        var response = await _api.CreateUserClient(userId).PutAsJsonAsync(
            MePath, new { displayName = "Name", phone = (string?)null, email = "other@example.com", roles = new[] { "Administrator" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = sql.CreateDbContext();
        var user = await db.Users.Include(u => u.Roles).SingleAsync(u => u.Id == userId);
        Assert.StartsWith("fixed-", user.Email);
        Assert.Equal([Role.Driver], user.Roles.Select(r => r.Role));
    }

    [Theory]
    [InlineData(Role.Driver, "ParkingOwner")]
    [InlineData(Role.ParkingOwner, "Driver")]
    public async Task Adding_the_other_role_keeps_the_first_and_logs_role_added(Role held, string added)
    {
        var userId = await _api.SeedUserAsync([held]);
        var before = await UpdatedAtAsync(userId);

        var response = await _api.CreateUserClient(userId).PostAsJsonAsync(RolesPath, new { role = added });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var expected = new[] { held, Enum.Parse<Role>(added) }.Order().ToList();
        var profile = (await response.Content.ReadFromJsonAsync<Profile>())!;
        Assert.Equal(expected, profile.Roles);

        await using var db = sql.CreateDbContext();
        Assert.Equal(expected, await db.UserRoles.Where(r => r.UserId == userId).Select(r => r.Role).OrderBy(r => r).ToListAsync());
        Assert.True(await UpdatedAtAsync(userId) > before);
        var action = await db.AccountActions.SingleAsync(a => a.TargetUserId == userId);
        Assert.Equal(AccountActionType.RoleAdded, action.Action);
        Assert.Equal(userId, action.ActorUserId);
        Assert.Equal(added, action.Detail);
    }

    [Fact]
    public async Task Added_role_is_in_the_session_right_away()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);
        var client = _api.CreateUserClient(userId);

        await client.PostAsJsonAsync(RolesPath, new { role = "ParkingOwner" });
        var session = await client.GetFromJsonAsync<SessionInfo>("/bff/user");

        Assert.Equal([Role.Driver, Role.ParkingOwner], session!.Roles.Order());
    }

    [Theory]
    [InlineData("Administrator")]
    [InlineData("Driver")] // already held
    [InlineData("Foo")]
    public async Task Administrator_held_or_unknown_role_returns_400_and_changes_nothing(string role)
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);

        var response = await _api.CreateUserClient(userId).PostAsJsonAsync(RolesPath, new { role });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
        Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("role", out _));
        await using var db = sql.CreateDbContext();
        Assert.Equal([Role.Driver], await db.UserRoles.Where(r => r.UserId == userId).Select(r => r.Role).ToListAsync());
        Assert.False(await db.AccountActions.AnyAsync(a => a.TargetUserId == userId));
    }

    [Fact]
    public async Task Anonymous_gets_401_and_suspended_gets_403()
    {
        var suspended = await _api.SeedUserAsync([Role.Driver], UserStatus.Suspended);

        var anonymous = await _api.CreateAnonymousClient().GetAsync(MePath);
        var blocked = await _api.CreateUserClient(suspended).PutAsJsonAsync(MePath, new { displayName = "Name", phone = (string?)null });

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        using var doc = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.AccountSuspended, doc.RootElement.GetProperty("type").GetString());
    }

    private async Task<DateTimeOffset> UpdatedAtAsync(Guid userId)
    {
        await using var db = sql.CreateDbContext();
        return await db.Users.Where(u => u.Id == userId).Select(u => u.UpdatedAt).SingleAsync();
    }
}
