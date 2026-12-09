using System.Net;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Parkiny.Api.Bff;
using Parkiny.Api.Modules;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Integration.Core;

/// <summary>
/// The real cookie scheme of <see cref="AuthSetup"/> (tasks.md T076): no <see cref="TestAuthHandler"/>.
/// Users sign in through <c>GET /bff/login</c>; only Google itself is replaced, by
/// <see cref="SignInGoogleHandler"/>, which does what the OIDC handler does after Google's callback.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class CookieTests(SqlServerFixture sql) : IDisposable
{
    private readonly CookieApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Anonymous_api_call_returns_401_without_redirect()
    {
        var client = _api.CreateClient();

        var fallback = await client.GetAsync("/api/test/whoami");
        var onboarding = await client.PostAsJsonAsync("/api/core/onboarding", new { roles = new[] { "Driver" } });

        foreach (var response in new[] { fallback, onboarding })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Null(response.Headers.Location);
        }
    }

    [Fact]
    public async Task Anonymous_page_request_that_is_challenged_redirects_to_bff_login()
    {
        var response = await _api.CreateClient().GetAsync("/test/page?tab=2");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/bff/login?returnUrl=%2Ftest%2Fpage%3Ftab%3D2", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Signed_in_user_without_the_role_gets_403_without_redirect()
    {
        var userId = await SeedDriverAsync();
        var client = _api.CreateClient();
        await SignInAsync(client, userId);

        // The cookie works: the session is signed in and the fallback policy lets the user through.
        var session = await client.GetFromJsonAsync<SessionInfo>("/bff/user");
        Assert.Equal(SessionState.SignedIn, session!.State);
        Assert.Equal(userId, session.UserId);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/test/whoami")).StatusCode);

        var api = await client.GetAsync("/api/test/admin");
        var page = await client.GetAsync("/test/admin-page");

        foreach (var response in new[] { api, page })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Null(response.Headers.Location);
        }
    }

    [Fact]
    public async Task Session_cookie_is_host_prefixed_secure_httponly_lax_on_root_path_without_domain()
    {
        var userId = await SeedDriverAsync();

        var response = await SignInAsync(_api.CreateClient(), userId);

        var setCookies = response.Headers.GetValues("Set-Cookie")
            .Where(c => c.StartsWith(AuthSetup.CookieName, StringComparison.Ordinal))
            .ToList();
        var cookie = Assert.Single(setCookies);
        Assert.StartsWith("__Host-parkiny=", cookie);

        var attributes = cookie.Split(';').Skip(1).Select(a => a.Trim().ToLowerInvariant()).ToList();
        Assert.Contains("secure", attributes);
        Assert.Contains("httponly", attributes);
        Assert.Contains("samesite=lax", attributes);
        Assert.Contains("path=/", attributes);
        Assert.DoesNotContain(attributes, a => a.StartsWith("domain", StringComparison.Ordinal));
    }

    /// <summary>Signs in through the real BFF login endpoint; returns the login response.</summary>
    private static async Task<HttpResponseMessage> SignInAsync(HttpClient client, Guid userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/bff/login?returnUrl=%2Fhome");
        request.Headers.Add(SignInGoogleHandler.SubjectHeader, GoogleSubjectOf(userId));

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/home", response.Headers.Location?.OriginalString);
        return response;
    }

    private async Task<Guid> SeedDriverAsync()
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = sql.CreateDbContext();
        db.Users.Add(new User
        {
            Id = id,
            GoogleSubject = GoogleSubjectOf(id),
            Email = $"cookie-{id:N}@example.com",
            DisplayName = "Cookie User",
            Status = UserStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
            Roles = [new UserRole { UserId = id, Role = Role.Driver, GrantedAt = now }],
        });
        await db.SaveChangesAsync();
        return id;
    }

    private static string GoogleSubjectOf(Guid userId) => "google-cookie-" + userId.ToString("N");

    /// <summary>
    /// The real API and its real cookie scheme (default scheme of <see cref="AuthSetup"/>), over HTTPS so
    /// the <c>Secure</c> cookie is sent back; only the Google scheme is a stand-in.
    /// </summary>
    private sealed class CookieApiFactory(SqlServerFixture sql) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(AuthSetup.TestingEnvironment);
            builder.UseSetting("ConnectionStrings:Parkiny", sql.ConnectionString);
            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication()
                    .AddScheme<AuthenticationSchemeOptions, SignInGoogleHandler>(AuthSetup.GoogleScheme, _ => { });
                services.AddSingleton<IModuleEndpoints, ProbeEndpoints>();
            });
        }

        public new HttpClient CreateClient()
        {
            var client = CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true,
                BaseAddress = new Uri("https://localhost"),
            });
            client.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);
            return client;
        }
    }

    /// <summary>
    /// Stands in for Google: the challenge from <c>/bff/login</c> "returns" at once with the subject from
    /// <see cref="SubjectHeader"/>, then, like the OIDC handler after its callback, lets
    /// <see cref="ISignInHandler"/> decide, signs the result in to the cookie scheme and goes back to the
    /// <c>returnUrl</c>.
    /// </summary>
    private sealed class SignInGoogleHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SubjectHeader = "X-Test-Google-Sub";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());

        protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
        {
            var subject = Request.Headers[SubjectHeader].ToString();
            var identity = new GoogleIdentity(subject, $"{subject}@example.com", EmailVerified: false, "Cookie User");
            var result = await Context.RequestServices.GetRequiredService<ISignInHandler>().SignInAsync(identity);

            await Context.SignInAsync(AuthSetup.CookieScheme, result.Principal!, properties);
            Response.Redirect(properties.RedirectUri ?? "/");
        }
    }

    /// <summary>Probe endpoints: API paths, and non-API paths that the cookie scheme treats as pages.</summary>
    private sealed class ProbeEndpoints : IModuleEndpoints
    {
        public void Map(IEndpointRouteBuilder endpoints)
        {
            endpoints.MapGet("/api/test/whoami", () => Results.Ok()); // fallback policy
            endpoints.MapGet("/api/test/admin", () => Results.Ok()).RequireAuthorization(Policies.Administrator);
            endpoints.MapGet("/test/page", () => Results.Ok()); // fallback policy
            endpoints.MapGet("/test/admin-page", () => Results.Ok()).RequireAuthorization(Policies.Administrator);
        }
    }
}
