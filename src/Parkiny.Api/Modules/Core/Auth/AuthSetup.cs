using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace Parkiny.Api.Modules.Core.Auth;

/// <summary>Cookie + Google OpenID Connect, BFF style (research.md R1).</summary>
public static class AuthSetup
{
    public const string CookieScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    public const string GoogleScheme = "Google";
    public const string CookieName = "__Host-parkiny";

    /// <summary>Environment used by the integration tests (WebApplicationFactory).</summary>
    public const string TestingEnvironment = "Testing";

    public static IServiceCollection AddParkinyAuthentication(this IServiceCollection services, IConfiguration config, IHostEnvironment environment)
    {
        var auth = services.AddAuthentication(o =>
            {
                // The cookie scheme answers challenges: 401 for API calls, redirect to /bff/login for pages.
                o.DefaultScheme = CookieScheme;
                o.DefaultChallengeScheme = CookieScheme;
            })
            .AddCookie(CookieScheme, o =>
            {
                o.Cookie.Name = CookieName;
                o.Cookie.HttpOnly = true;
                o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.Cookie.Path = "/"; // required by the __Host- prefix
                o.ExpireTimeSpan = TimeSpan.FromHours(8);
                o.SlidingExpiration = true;
                o.Events.OnRedirectToLogin = ctx =>
                {
                    if (IsApiRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        return Task.CompletedTask;
                    }

                    var returnUrl = ctx.Request.PathBase + ctx.Request.Path + ctx.Request.QueryString;
                    ctx.Response.Redirect("/bff/login?returnUrl=" + Uri.EscapeDataString(returnUrl));
                    return Task.CompletedTask;
                };
                o.Events.OnRedirectToAccessDenied = ctx =>
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            });

        var google = config.GetSection("Authentication:Google");
        var clientId = google["ClientId"];
        var clientSecret = google["ClientSecret"];
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            if (!environment.IsDevelopment() && !environment.IsEnvironment(TestingEnvironment))
            {
                throw new InvalidOperationException(
                    "Google sign-in is not configured: set 'Authentication:Google:ClientId' and "
                    + "'Authentication:Google:ClientSecret' (user-secrets or environment variables, never appsettings.json).");
            }

            // Development and tests start without Google settings; sign-in is unavailable.
            return services;
        }

        services.AddScoped<GoogleSignInEvents>();
        auth.AddOpenIdConnect(GoogleScheme, o =>
        {
            o.EventsType = typeof(GoogleSignInEvents); // sign-in rules (R3) via ISignInHandler
            o.Authority = "https://accounts.google.com";
            o.ClientId = clientId;
            o.ClientSecret = clientSecret;
            o.ResponseType = "code";
            o.UsePkce = true;
            o.SaveTokens = false; // tokens are dropped after reading the identity (FR-008)
            o.MapInboundClaims = false;
            o.GetClaimsFromUserInfoEndpoint = true;
            o.Scope.Clear();
            o.Scope.Add("openid");
            o.Scope.Add("email");
            o.Scope.Add("profile");
            o.SignInScheme = CookieScheme;
            o.CallbackPath = "/signin-oidc";
        });

        return services;
    }

    public static bool IsApiRequest(HttpRequest request) =>
        request.Path.StartsWithSegments("/api") || request.Path.StartsWithSegments("/bff");
}
