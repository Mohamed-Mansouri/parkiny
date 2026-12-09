using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Integration.Core;

/// <summary>
/// Sign-in rules (tasks.md T030, research.md R3), called on <see cref="ISignInHandler"/> directly with
/// a fake Google identity because the test auth handler bypasses Google (contracts/api.md
/// "Sign-in handling"). Written before T034 (PARK-58); its skips were removed when T034 was done.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SignInHandlerTests : IDisposable
{
    private const string BootstrapAdminEmail = "boss@example.com";

    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly WebApplicationFactory<Program> _app;

    public SignInHandlerTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _app = _api.WithWebHostBuilder(b => b.UseSetting("Parkiny:BootstrapAdmins:0", BootstrapAdminEmail));
    }

    public void Dispose()
    {
        _app.Dispose();
        _api.Dispose();
    }

    [Fact]
    public async Task Known_google_subject_signs_in_with_user_id_claim()
    {
        var userId = await _api.SeedUserAsync([Role.Driver]);
        var subject = await GoogleSubjectAsync(userId);

        var result = await SignInAsync(new GoogleIdentity(subject, "driver@example.com", true, "Driver"));

        Assert.Equal(SignInOutcome.SignedIn, result.Outcome);
        Assert.Equal(userId, result.UserId);
        Assert.Equal(userId.ToString(), result.Principal!.FindFirstValue(CoreClaims.UserId));
        Assert.Null(result.RedirectPath);
    }

    [Fact]
    public async Task Unknown_google_subject_starts_onboarding_and_creates_nothing()
    {
        var result = await SignInAsync(new GoogleIdentity("google-new-signin-1", "new@example.com", true, "New User"));

        Assert.Equal(SignInOutcome.Onboarding, result.Outcome);
        Assert.Null(result.UserId);
        Assert.True(result.Principal!.HasClaim(c => c.Type == CoreClaims.Onboarding));
        Assert.Equal("google-new-signin-1", result.Principal.FindFirstValue(CoreClaims.GoogleSubject));
        Assert.Equal("new@example.com", result.Principal.FindFirstValue(CoreClaims.Email));
        Assert.Equal("New User", result.Principal.FindFirstValue(CoreClaims.Name));
        Assert.Null(result.Principal.FindFirstValue(CoreClaims.UserId));
        Assert.Equal(0, await CountUsersAsync("google-new-signin-1"));
    }

    [Fact]
    public async Task Failed_or_cancelled_google_sign_in_redirects_to_error_and_creates_nothing()
    {
        await using var before = _sql.CreateDbContext();
        var usersBefore = await before.Users.CountAsync();

        SignInResult result;
        using (var scope = _app.Services.CreateScope())
        {
            result = scope.ServiceProvider.GetRequiredService<ISignInHandler>().Failed("access_denied");
        }

        Assert.Equal(SignInOutcome.Failed, result.Outcome);
        Assert.Null(result.Principal);
        Assert.Null(result.UserId);
        Assert.Equal("/?error=signin", result.RedirectPath);
        await using var after = _sql.CreateDbContext();
        Assert.Equal(usersBefore, await after.Users.CountAsync());
    }

    [Fact]
    public async Task Bootstrap_admin_email_creates_new_account_as_administrator()
    {
        var subject = "google-bootstrap-" + Guid.NewGuid().ToString("N");

        var result = await SignInAsync(new GoogleIdentity(subject, "BOSS@example.com", true, "The Boss"));

        Assert.Equal(SignInOutcome.SignedIn, result.Outcome);
        await using var db = _sql.CreateDbContext();
        var user = await db.Users.Include(u => u.Roles).SingleAsync(u => u.GoogleSubject == subject);
        Assert.Equal(result.UserId, user.Id);
        Assert.Equal("The Boss", user.DisplayName);
        Assert.Equal(UserStatus.Active, user.Status);
        Assert.Equal([Role.Administrator], user.Roles.Select(r => r.Role));
        await AssertRoleAddedBySystemAsync(user.Id);
    }

    [Theory]
    [InlineData(" X ", "BOSS")] // too short after trim: part of the email before '@'
    public async Task Bootstrap_admin_with_too_short_google_name_gets_display_name_from_email(string googleName, string expected)
    {
        var subject = "google-bootstrap-" + Guid.NewGuid().ToString("N");

        await SignInAsync(new GoogleIdentity(subject, "BOSS@example.com", true, googleName));

        await using var db = _sql.CreateDbContext();
        Assert.Equal(expected, await db.Users.Where(u => u.GoogleSubject == subject).Select(u => u.DisplayName).SingleAsync());
    }

    [Fact]
    public async Task Known_google_subject_refreshes_email_and_second_bootstrap_sign_in_logs_nothing_more()
    {
        var userId = await _api.SeedUserAsync([Role.Driver], email: "old@example.com");
        var subject = await GoogleSubjectAsync(userId);

        await SignInAsync(new GoogleIdentity(subject, BootstrapAdminEmail, true, "The Boss"));
        await SignInAsync(new GoogleIdentity(subject, BootstrapAdminEmail, true, "The Boss"));

        await using var db = _sql.CreateDbContext();
        Assert.Equal(BootstrapAdminEmail, await db.Users.Where(u => u.Id == userId).Select(u => u.Email).SingleAsync());
        await AssertRoleAddedBySystemAsync(userId); // exactly one RoleAdded
    }

    [Fact]
    public async Task Bootstrap_admin_email_promotes_existing_account_without_administrator()
    {
        var userId = await _api.SeedUserAsync([Role.Driver], email: BootstrapAdminEmail);
        var subject = await GoogleSubjectAsync(userId);

        var result = await SignInAsync(new GoogleIdentity(subject, BootstrapAdminEmail, true, "The Boss"));

        Assert.Equal(SignInOutcome.SignedIn, result.Outcome);
        Assert.Equal(userId, result.UserId);
        await using var db = _sql.CreateDbContext();
        var roles = await db.UserRoles.Where(r => r.UserId == userId).Select(r => r.Role).ToListAsync();
        Assert.Equal([Role.Driver, Role.Administrator], roles.Order());
        await AssertRoleAddedBySystemAsync(userId);
    }

    [Fact]
    public async Task Unverified_bootstrap_email_is_not_promoted()
    {
        // Existing account: signs in normally, no Administrator added, nothing logged.
        var userId = await _api.SeedUserAsync([Role.Driver], email: BootstrapAdminEmail);
        var subject = await GoogleSubjectAsync(userId);

        var known = await SignInAsync(new GoogleIdentity(subject, BootstrapAdminEmail, false, "The Boss"));

        Assert.Equal(SignInOutcome.SignedIn, known.Outcome);
        Assert.Equal(userId, known.UserId);
        await using (var db = _sql.CreateDbContext())
        {
            var roles = await db.UserRoles.Where(r => r.UserId == userId).Select(r => r.Role).ToListAsync();
            Assert.Equal([Role.Driver], roles);
            Assert.False(await db.AccountActions.AnyAsync(a => a.TargetUserId == userId));
        }

        // Unknown subject: onboarding like anyone else, no account created.
        var newSubject = "google-unverified-" + Guid.NewGuid().ToString("N");

        var unknown = await SignInAsync(new GoogleIdentity(newSubject, BootstrapAdminEmail, false, "The Boss"));

        Assert.Equal(SignInOutcome.Onboarding, unknown.Outcome);
        Assert.Null(unknown.UserId);
        Assert.Equal(0, await CountUsersAsync(newSubject));
    }

    private async Task<SignInResult> SignInAsync(GoogleIdentity identity)
    {
        using var scope = _app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISignInHandler>().SignInAsync(identity);
    }

    private async Task<string> GoogleSubjectAsync(Guid userId)
    {
        await using var db = _sql.CreateDbContext();
        return await db.Users.Where(u => u.Id == userId).Select(u => u.GoogleSubject).SingleAsync();
    }

    private async Task<int> CountUsersAsync(string googleSubject)
    {
        await using var db = _sql.CreateDbContext();
        return await db.Users.CountAsync(u => u.GoogleSubject == googleSubject);
    }

    private async Task AssertRoleAddedBySystemAsync(Guid userId)
    {
        await using var db = _sql.CreateDbContext();
        var action = await db.AccountActions.SingleAsync(a => a.TargetUserId == userId);
        Assert.Equal(AccountActionType.RoleAdded, action.Action);
        Assert.Null(action.ActorUserId);
        Assert.Equal(nameof(Role.Administrator), action.Detail);
    }
}
