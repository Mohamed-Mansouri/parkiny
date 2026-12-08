using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Routing;
using Parkiny.Shared.Core;

namespace Parkiny.Client.Auth;

/// <summary>
/// Knows who is signed in by asking the server (<c>GET /bff/user</c>); the browser never holds a
/// token (research.md R1). The session is fetched again on every page change and after any
/// 401/403 from the API (signalled by <see cref="ApiErrorHandler"/>), so role changes and
/// suspension show up on the user's next action (FR-010, FR-011).
/// </summary>
public sealed class BffAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    public const string OnboardingClaim = "parkiny:onboarding";
    public const string StateClaim = "parkiny:state";
    public const string SuspendedPath = "suspended";

    private readonly HttpClient _http;
    private readonly NavigationManager _navigation;
    private readonly object _gate = new();
    private Task<SessionInfo>? _inFlight;
    private Task<AuthenticationState>? _current;

    public BffAuthenticationStateProvider(NavigationManager navigation)
        : this(navigation, new HttpClientHandler())
    {
    }

    /// <summary>For tests: a fake handler stands in for the browser's fetch.</summary>
    internal BffAuthenticationStateProvider(NavigationManager navigation, HttpMessageHandler handler)
    {
        _navigation = navigation;
        // Own client without ApiErrorHandler: errors from /bff/user are handled here and must not loop.
        _http = new HttpClient(handler) { BaseAddress = new Uri(navigation.BaseUri) };
        _navigation.LocationChanged += OnLocationChanged;
    }

    /// <summary>The last session read from the server.</summary>
    public SessionInfo Session { get; private set; } = SessionInfo.Anonymous;

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        lock (_gate)
        {
            return _current ??= LoadInitialAsync();
        }
    }

    /// <summary>Reads the session again; notifies the app if anything changed.</summary>
    public async Task RefreshAsync()
    {
        var previous = Session;
        var session = await FetchAsync();
        if (!SameSession(previous, session))
        {
            var state = Task.FromResult(ToAuthenticationState(session));
            lock (_gate)
            {
                _current = state;
            }

            NotifyAuthenticationStateChanged(state);
        }

        RedirectIfSuspended(session);
    }

    public void Dispose() => _navigation.LocationChanged -= OnLocationChanged;

    private async Task<AuthenticationState> LoadInitialAsync()
    {
        var session = await FetchAsync();
        RedirectIfSuspended(session);
        return ToAuthenticationState(session);
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => _ = RefreshAsync();

    /// <summary>One request at a time: concurrent callers share the same fetch.</summary>
    private Task<SessionInfo> FetchAsync()
    {
        lock (_gate)
        {
            if (_inFlight is { IsCompleted: false })
            {
                return _inFlight;
            }

            return _inFlight = FetchCoreAsync();
        }
    }

    /// <summary>
    /// <c>GET /bff/user</c> normally answers 200 with <see cref="SessionInfo"/>. Otherwise:
    /// 401 → anonymous; 403 <c>account_suspended</c> → suspended (the caller then redirects to
    /// <c>/suspended</c>); anything else (unreachable server, other status, a reply that is not
    /// SessionInfo JSON such as an HTML page) → keep the last known session.
    /// </summary>
    private async Task<SessionInfo> FetchCoreAsync()
    {
        try
        {
            using var response = await _http.GetAsync("bff/user");
            var session = response.StatusCode switch
            {
                HttpStatusCode.OK => await response.Content.ReadFromJsonAsync<SessionInfo>() ?? SessionInfo.Anonymous,
                HttpStatusCode.Unauthorized => SessionInfo.Anonymous,
                HttpStatusCode.Forbidden when await ProblemTypeAsync(response) == ProblemTypes.AccountSuspended =>
                    new SessionInfo(SessionState.Suspended, Session.UserId, Session.DisplayName, Session.Email, []),
                _ => null,
            };

            if (session is null)
            {
                Console.Error.WriteLine($"GET /bff/user answered {(int)response.StatusCode}; keeping the last known session.");
                return Session;
            }

            Session = session;
            return session;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException)
        {
            Console.Error.WriteLine($"GET /bff/user failed ({e.GetType().Name}: {e.Message}); keeping the last known session.");
            return Session;
        }
    }

    private static async Task<string?> ProblemTypeAsync(HttpResponseMessage response)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("type", out var type)
                ? type.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void RedirectIfSuspended(SessionInfo session)
    {
        var path = _navigation.ToBaseRelativePath(_navigation.Uri);
        if (session.State == SessionState.Suspended && !path.StartsWith(SuspendedPath, StringComparison.OrdinalIgnoreCase))
        {
            _navigation.NavigateTo("/" + SuspendedPath);
        }
    }

    private static bool SameSession(SessionInfo a, SessionInfo b) =>
        a.State == b.State
        && a.UserId == b.UserId
        && a.DisplayName == b.DisplayName
        && a.Roles.Order().SequenceEqual(b.Roles.Order());

    private static AuthenticationState ToAuthenticationState(SessionInfo session)
    {
        if (session.State == SessionState.Anonymous)
        {
            return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
        }

        var claims = new List<Claim> { new(StateClaim, session.State.ToString()) };
        if (session.UserId is { } id)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, id.ToString()));
        }

        if (session.DisplayName is { } name)
        {
            claims.Add(new Claim(ClaimTypes.Name, name));
        }

        if (session.Email is { } email)
        {
            claims.Add(new Claim(ClaimTypes.Email, email));
        }

        if (session.State == SessionState.Onboarding)
        {
            claims.Add(new Claim(OnboardingClaim, "true"));
        }

        // Roles only drive the menu; the server checks every call (principle II).
        if (session.State == SessionState.SignedIn)
        {
            claims.AddRange(session.Roles.Select(r => new Claim(ClaimTypes.Role, r.ToString())));
        }

        return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "bff", ClaimTypes.Name, ClaimTypes.Role)));
    }
}
