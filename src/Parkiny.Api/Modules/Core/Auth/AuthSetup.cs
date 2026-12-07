using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace Parkiny.Api.Modules.Core.Auth;

/// <summary>Cookie + Google OpenID Connect, BFF style (research.md R1).</summary>
public static class AuthSetup
{
    public const string CookieScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    public const string GoogleScheme = "Google";
    public const string CookieName = "__Host-parkiny";

    public static IServiceCollection AddParkinyAuthentication(this IServiceCollection services, IConfiguration config)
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
            // Without Google settings the app still starts (tests, first build); sign-in is unavailable.
            return services;
        }

        auth.AddOpenIdConnect(GoogleScheme, o =>
        {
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

    /// <summary>True when Google sign-in is configured (ClientId and ClientSecret present).</summary>
    public static bool IsGoogleConfigured(IConfiguration config) =>
        !string.IsNullOrWhiteSpace(config["Authentication:Google:ClientId"])
        && !string.IsNullOrWhiteSpace(config["Authentication:Google:ClientSecret"]);

    public static bool IsApiRequest(HttpRequest request) =>
        request.Path.StartsWithSegments("/api") || request.Path.StartsWithSegments("/bff");
}
