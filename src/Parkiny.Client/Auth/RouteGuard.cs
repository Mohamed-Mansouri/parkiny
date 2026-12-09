using System.Security.Claims;
using Parkiny.Shared.Core;

namespace Parkiny.Client.Auth;

/// <summary>
/// The route rules of contracts/navigation.md, as plain functions of the session and the path
/// (base-relative, as <c>NavigationManager.ToBaseRelativePath</c> gives it, query included).
/// Used by <c>Routes.razor</c> (every page change) and <c>RedirectToLogin.razor</c> (page refused).
/// </summary>
public static class RouteGuard
{
    public const string LandingPath = "/";
    public const string HomePath = "/home";
    public const string WelcomePath = "/welcome";
    public const string DeniedPath = "/denied";
    public const string SuspendedPath = "/" + BffAuthenticationStateProvider.SuspendedPath;
    public const string LoginPath = "/bff/login";

    /// <summary>The session state carried by the principal (<see cref="BffAuthenticationStateProvider"/>).</summary>
    public static SessionState StateOf(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
        && Enum.TryParse<SessionState>(user.FindFirst(BffAuthenticationStateProvider.StateClaim)?.Value, out var state)
            ? state
            : SessionState.Anonymous;

    /// <summary>
    /// Redirect required by the session alone, whatever the page: onboarding → <c>/welcome</c>,
    /// suspended → <c>/suspended</c>. Null when the page may be shown.
    /// </summary>
    public static string? ForSession(ClaimsPrincipal user, string relativePath) => StateOf(user) switch
    {
        SessionState.Onboarding when !Is(relativePath, WelcomePath) => WelcomePath,
        SessionState.Suspended when !Is(relativePath, SuspendedPath) => SuspendedPath,
        _ => null,
    };

    /// <summary>
    /// Where to go when a page refused the user. Anonymous → Google sign-in, back to this page
    /// afterwards; onboarding / suspended → their page; signed in → <c>/denied</c>, except a signed-in
    /// user on <c>/welcome</c> (roles already chosen, e.g. back button) or on <c>/suspended</c> (account
    /// active, e.g. reactivated, then the page reloaded) → <c>/home</c>.
    /// </summary>
    public static string ForRefusal(ClaimsPrincipal user, string relativePath)
    {
        if (StateOf(user) == SessionState.Anonymous)
        {
            return LoginUrl(relativePath);
        }

        return ForSession(user, relativePath)
            ?? (Is(relativePath, WelcomePath) || Is(relativePath, SuspendedPath) ? HomePath : DeniedPath);
    }

    /// <summary><c>/bff/login?returnUrl=/the/page?query</c>.</summary>
    public static string LoginUrl(string relativePath) =>
        LoginPath + "?returnUrl=" + Uri.EscapeDataString("/" + relativePath.TrimStart('/'));

    /// <summary>Server endpoints (<c>/bff/…</c>) need a full page load, not client routing.</summary>
    public static bool NeedsPageLoad(string target) => target.StartsWith("/bff/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Same route, ignoring query, fragment, trailing slash and case.</summary>
    private static bool Is(string relativePath, string route)
    {
        var path = relativePath.Split('?', '#')[0].Trim('/');
        return string.Equals(path, route.Trim('/'), StringComparison.OrdinalIgnoreCase);
    }
}
