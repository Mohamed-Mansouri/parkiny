extern alias client;

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Resources;
using System.Text;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using BffAuthenticationStateProvider = client::Parkiny.Client.Auth.BffAuthenticationStateProvider;
using BookingsApi = client::Parkiny.Client.Modules.Bookings.BookingsApi;
using HomePage = client::Parkiny.Client.Modules.Core.Pages.Home;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Home;

/// <summary>
/// v1.1 home page: the Driver's hero search (same query as the search page), the booking strip, the step and feature cards, the
/// assistant card only when the assistant is on, and the shortcuts per role as a compact row. The server is scripted (no database).
/// </summary>
public sealed class HomeTests : IAsyncDisposable
{
    private static readonly ResourceManager Texts = new(typeof(UiText));
    private readonly BunitContext _ui = new();

    public ValueTask DisposeAsync() => _ui.DisposeAsync();

    private sealed class Scripted(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }

    private static BookingDto Booking(string name, BookingStatus status, string start, string end, DateTime startUtc) => new(
        Guid.NewGuid(), "CODE1234", new BookingParking(Guid.NewGuid(), name, "Rue du Lac"), "Niveau 1", "A-01", SpaceType.Standard, "123 TUN 4567",
        start, end, startUtc, startUtc.AddHours(2), status, null, null, null, "");

    private async Task<(IRenderedComponent<HomePage> Page, NavigationManager Nav)> RenderAsync(
        string roles, MyBookings? bookings = null, bool assistant = false, string name = "Ann Martin")
    {
        var session = new Scripted(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $$"""{"state":"SignedIn","userId":"6f9c1c1e-1d2b-4c55-9f0e-2a3b4c5d6e7f","displayName":"{{name}}","email":"x@example.test","roles":[{{roles}}]}""",
                Encoding.UTF8, "application/json"),
        });

        var server = new Scripted(request => request.RequestUri!.AbsolutePath.EndsWith("/assist", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new AssistInfo(assistant)) }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(bookings ?? new MyBookings([], [], [])) });
        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(sp => new BffAuthenticationStateProvider(sp.GetRequiredService<NavigationManager>(), session));
        _ui.Services.AddSingleton(sp => new BookingsApi(
            new HttpClient(server) { BaseAddress = new Uri("http://localhost/") }, sp.GetRequiredService<IStringLocalizer<UiText>>()));
        var nav = _ui.Services.GetRequiredService<NavigationManager>();
        await _ui.Services.GetRequiredService<BffAuthenticationStateProvider>().GetAuthenticationStateAsync();
        _ui.Render<MudPopoverProvider>();
        var page = _ui.Render<HomePage>();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#home-shortcuts")), Wait);
        return (page, nav);
    }

    private static IEnumerable<string> Groups(IRenderedComponent<HomePage> page) =>
        page.FindAll("#home-shortcuts h2").Select(h => h.TextContent.Trim());

    [Fact]
    public async Task A_driver_sees_the_hero_the_steps_the_features_and_only_the_driver_and_general_shortcuts()
    {
        var (page, _) = await RenderAsync("\"Driver\"");

        Assert.NotEmpty(page.FindAll("#home-hero"));
        Assert.Equal("Hello Ann", page.Find("#home-title").TextContent.Trim());
        Assert.Equal(3, page.FindAll("#home-steps li").Count);
        Assert.Equal(3, page.FindAll("#home-features li").Count);
        Assert.Equal([T(_ui, "HomeGroup_Driver"), T(_ui, "HomeGroup_General")], Groups(page));
        Assert.Equal(["/search", "/bookings", "/vehicles", "/profile"], page.FindAll("#home-shortcuts a").Select(a => a.GetAttribute("href")));
    }

    [Fact]
    public async Task The_search_button_opens_the_search_page_with_the_slot_and_the_default_radius()
    {
        var (page, nav) = await RenderAsync("\"Driver\"");

        page.Find("#home-start-date").Change("2030-05-17");
        page.Find("#home-start").Change("10:00");
        page.Find("#home-end").Change("12:30");
        page.Find("#home-search-form").Submit();

        Assert.Equal("/search?startDate=2030-05-17&start=10%3A00&endDate=2030-05-17&end=12%3A30&radiusKm=5", new Uri(nav.Uri).PathAndQuery);
    }

    [Fact]
    public async Task A_slot_ending_at_its_start_stays_on_the_page_with_the_search_message()
    {
        var (page, nav) = await RenderAsync("\"Driver\"");
        var before = nav.Uri;

        page.Find("#home-start").Change("10:00");
        page.Find("#home-end").Change("10:00");
        page.Find("#home-search-form").Submit();

        Assert.Equal(before, nav.Uri);
        Assert.Equal(T(_ui, "Search_EndAfterStart"), page.Find("#home-error").TextContent.Trim());
    }

    [Fact]
    public async Task The_strip_shows_the_current_booking_before_an_upcoming_one()
    {
        var now = DateTime.UtcNow;
        var current = Booking("Parking Lac 1", BookingStatus.Current, "2030-05-17T09:00", "2030-05-17T11:00", now.AddHours(-1));
        var upcoming = Booking("Parking Menzah", BookingStatus.Upcoming, "2030-05-18T09:00", "2030-05-18T11:00", now.AddDays(1));
        var (page, _) = await RenderAsync("\"Driver\"", new MyBookings([upcoming], [current], []));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#home-strip")), Wait);
        Assert.Contains("Parking Lac 1", page.Find("#home-strip").TextContent);
        Assert.DoesNotContain("Parking Menzah", page.Find("#home-strip").TextContent);
        Assert.Contains(T(_ui, "Home_StripCurrent"), page.Find("#home-strip").TextContent);
        Assert.Equal($"/bookings/{current.Id}", page.Find("#home-strip-link").GetAttribute("href"));
    }

    [Fact]
    public async Task The_strip_shows_the_next_upcoming_booking_and_nothing_without_a_booking()
    {
        var now = DateTime.UtcNow;
        var later = Booking("Parking Tard", BookingStatus.Upcoming, "2030-05-19T09:00", "2030-05-19T11:00", now.AddDays(2));
        var sooner = Booking("Parking Tôt", BookingStatus.Upcoming, "2030-05-18T09:00", "2030-05-18T11:00", now.AddDays(1));
        var (withBooking, _) = await RenderAsync("\"Driver\"", new MyBookings([later, sooner], [], []));

        withBooking.WaitForAssertion(() => Assert.NotEmpty(withBooking.FindAll("#home-strip")), Wait);
        Assert.Contains("Parking Tôt", withBooking.Find("#home-strip").TextContent);
        Assert.Contains(T(_ui, "Home_StripUpcoming"), withBooking.Find("#home-strip").TextContent);

        // a second page with no booking: the strip is absent
        var holder = new HomeTests();
        var (none, _) = await holder.RenderAsync("\"Driver\"");
        Assert.Empty(none.FindAll("#home-strip"));
        await holder.DisposeAsync();
    }

    [Fact]
    public async Task The_assistant_card_shows_only_when_the_assistant_is_on()
    {
        var (off, _) = await RenderAsync("\"Driver\"", assistant: false);
        Assert.Equal(3, off.FindAll("#home-features li").Count);

        var holder = new HomeTests();
        var (on, _) = await holder.RenderAsync("\"Driver\"", assistant: true);
        on.WaitForAssertion(() => Assert.Equal(4, on.FindAll("#home-features li").Count), Wait);
        await holder.DisposeAsync();
    }

    [Fact]
    public async Task An_owner_without_the_driver_role_sees_no_hero_and_the_owner_and_general_shortcuts()
    {
        var (page, _) = await RenderAsync("\"ParkingOwner\"");

        Assert.Empty(page.FindAll("#home-hero"));
        Assert.Empty(page.FindAll("#home-steps"));
        Assert.Empty(page.FindAll("#home-strip"));
        Assert.Equal(T(_ui, "Home_Intro"), page.Find(".page-intro").TextContent.Trim());
        Assert.Equal([T(_ui, "HomeGroup_Owner"), T(_ui, "HomeGroup_General")], Groups(page));
        Assert.Equal(["/parkings", "/owner/bookings", "/owner/scanner", "/profile"], page.FindAll("#home-shortcuts a").Select(a => a.GetAttribute("href")));
    }

    [Fact]
    public async Task An_administrator_sees_the_admin_and_general_shortcuts()
    {
        var (page, _) = await RenderAsync("\"Administrator\"");

        Assert.Empty(page.FindAll("#home-hero"));
        Assert.Equal([T(_ui, "HomeGroup_Admin"), T(_ui, "HomeGroup_General")], Groups(page));
    }

    [Fact]
    public async Task The_greeting_is_in_the_page_language()
    {
        await InCultureAsync("fr", async () =>
        {
            var (page, _) = await RenderAsync("\"Driver\"");
            Assert.Equal("Bonjour Ann", page.Find("#home-title").TextContent.Trim());
            Assert.Equal(T(_ui, "Home_HeroText"), page.Find("#home-hero .page-intro").TextContent.Trim());
            Assert.Equal("Rechercher", page.Find("#home-search").TextContent.Trim());
        });
    }

    public static TheoryData<string> RunTimeKeys()
    {
        var keys = new List<string>();
        foreach (var step in new[] { "Search", "Reserve", "Park" })
        {
            keys.Add($"Home_Step_{step}_Title");
            keys.Add($"Home_Step_{step}_Text");
        }

        foreach (var feature in new[] { "Availability", "Prices", "Reviews", "Assistant" })
        {
            keys.Add($"Home_Feature_{feature}_Title");
            keys.Add($"Home_Feature_{feature}_Text");
        }

        keys.AddRange(["Home_HeroText", "Home_StripLabel", "Home_StripUpcoming", "Home_StripCurrent", "Home_StripOpen", "Home_StepsTitle", "Home_FeaturesTitle", "Home_ShortcutsLabel"]);
        return new TheoryData<string>(keys);
    }

    [Theory]
    [MemberData(nameof(RunTimeKeys))]
    public void A_home_key_has_a_different_text_in_both_languages(string key)
    {
        var fr = Texts.GetString(key, CultureInfo.GetCultureInfo("fr"));
        var en = Texts.GetString(key, CultureInfo.GetCultureInfo("en"));

        Assert.False(string.IsNullOrWhiteSpace(fr), $"fr: {key}");
        Assert.False(string.IsNullOrWhiteSpace(en), $"en: {key}");
        Assert.NotEqual(fr, en);
    }
}
