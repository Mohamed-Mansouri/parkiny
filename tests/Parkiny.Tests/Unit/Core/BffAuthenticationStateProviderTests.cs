extern alias client;

using System.Net;
using System.Text;
using client::Parkiny.Client.Auth;
using Microsoft.AspNetCore.Components;
using Parkiny.Shared.Core;

namespace Parkiny.Tests.Unit.Core;

/// <summary>How the client reads <c>GET /bff/user</c> replies (PARK-99, T075).</summary>
public sealed class BffAuthenticationStateProviderTests
{
    private const string SignedInJson =
        """{"state":"SignedIn","userId":"6f9c1c1e-1d2b-4c55-9f0e-2a3b4c5d6e7f","displayName":"Ann","email":"ann@example.com","roles":["Driver"]}""";

    [Fact]
    public async Task Ok_reply_gives_the_session()
    {
        var (provider, _, _) = Create(Reply(HttpStatusCode.OK, SignedInJson));

        var state = await provider.GetAuthenticationStateAsync();

        Assert.Equal(SessionState.SignedIn, provider.Session.State);
        Assert.True(state.User.IsInRole(nameof(Role.Driver)));
    }

    [Fact]
    public async Task Unauthorized_reply_makes_a_signed_in_user_anonymous()
    {
        var (provider, handler, _) = Create(Reply(HttpStatusCode.OK, SignedInJson));
        await provider.GetAuthenticationStateAsync();

        handler.Next = Reply(HttpStatusCode.Unauthorized, "");
        await provider.RefreshAsync();

        Assert.Equal(SessionState.Anonymous, provider.Session.State);
        Assert.False((await provider.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task Account_suspended_reply_marks_session_suspended_and_goes_to_suspended_page()
    {
        var (provider, handler, navigation) = Create(Reply(HttpStatusCode.OK, SignedInJson));
        await provider.GetAuthenticationStateAsync();

        handler.Next = Problem(HttpStatusCode.Forbidden, ProblemTypes.AccountSuspended);
        await provider.RefreshAsync();

        Assert.Equal(SessionState.Suspended, provider.Session.State);
        Assert.Empty(provider.Session.Roles);
        Assert.Equal("https://parkiny.test/suspended", navigation.Uri);
    }

    [Fact]
    public async Task Account_suspended_on_first_load_goes_to_suspended_page()
    {
        var (provider, _, navigation) = Create(Problem(HttpStatusCode.Forbidden, ProblemTypes.AccountSuspended));

        await provider.GetAuthenticationStateAsync();

        Assert.Equal(SessionState.Suspended, provider.Session.State);
        Assert.Equal("https://parkiny.test/suspended", navigation.Uri);
    }

    [Fact]
    public async Task Other_forbidden_reply_keeps_the_last_session()
    {
        var (provider, handler, navigation) = Create(Reply(HttpStatusCode.OK, SignedInJson));
        await provider.GetAuthenticationStateAsync();

        handler.Next = Problem(HttpStatusCode.Forbidden, ProblemTypes.Forbidden);
        await provider.RefreshAsync();

        Assert.Equal(SessionState.SignedIn, provider.Session.State);
        Assert.Equal("https://parkiny.test/", navigation.Uri);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "<!DOCTYPE html><html></html>", "text/html")]
    [InlineData(HttpStatusCode.OK, "{not json", "application/json")]
    [InlineData(HttpStatusCode.NotFound, """{"type":"not_found"}""", "application/problem+json")]
    [InlineData(HttpStatusCode.InternalServerError, "", "text/plain")]
    public async Task Unusable_reply_keeps_the_last_session(HttpStatusCode status, string body, string mediaType)
    {
        var (provider, handler, _) = Create(Reply(HttpStatusCode.OK, SignedInJson));
        await provider.GetAuthenticationStateAsync();

        handler.Next = Reply(status, body, mediaType);
        await provider.RefreshAsync();

        Assert.Equal(SessionState.SignedIn, provider.Session.State);
    }

    [Fact]
    public async Task Unreachable_server_keeps_the_last_session()
    {
        var (provider, handler, _) = Create(Reply(HttpStatusCode.OK, SignedInJson));
        await provider.GetAuthenticationStateAsync();

        handler.Next = () => throw new HttpRequestException("offline");
        await provider.RefreshAsync();

        Assert.Equal(SessionState.SignedIn, provider.Session.State);
    }

    private static (BffAuthenticationStateProvider, FakeHandler, FakeNavigationManager) Create(Func<HttpResponseMessage> first)
    {
        var handler = new FakeHandler { Next = first };
        var navigation = new FakeNavigationManager();
        return (new BffAuthenticationStateProvider(navigation, handler), handler, navigation);
    }

    private static Func<HttpResponseMessage> Reply(HttpStatusCode status, string body, string mediaType = "application/json") =>
        () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

    private static Func<HttpResponseMessage> Problem(HttpStatusCode status, string type) =>
        Reply(status, $$"""{"type":"{{type}}","status":{{(int)status}}}""", "application/problem+json");

    private sealed class FakeHandler : HttpMessageHandler
    {
        public Func<HttpResponseMessage> Next { get; set; } = () => new HttpResponseMessage(HttpStatusCode.OK);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/bff/user", request.RequestUri?.AbsolutePath);
            return Task.FromResult(Next());
        }
    }

    private sealed class FakeNavigationManager : NavigationManager
    {
        public FakeNavigationManager() => Initialize("https://parkiny.test/", "https://parkiny.test/");

        protected override void NavigateToCore(string uri, NavigationOptions options) => Uri = ToAbsoluteUri(uri).ToString();
    }
}
