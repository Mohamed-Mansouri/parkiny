extern alias client;

using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;
using AssistantBox = client::Parkiny.Client.Modules.Bookings.Components.AssistantBox;
using BookingsApi = client::Parkiny.Client.Modules.Bookings.BookingsApi;
using Search = client::Parkiny.Client.Modules.Bookings.Pages.Search;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Bookings;

/// <summary>
/// 007's box on « Trouver une place » (T021, T024, T027), rendered with bUnit against the real API with the
/// scripted assistant, at "now" = Monday 14 December 2026, 12:00 in Tunis: a sentence fills the form (hints
/// for the rest), the fallbacks keep the form working, voice shows only where the browser has it, and one
/// result carries « Recommandé ».
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AssistantBoxTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public AssistantBoxTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    private NavigationManager Nav => _ui.Services.GetRequiredService<NavigationManager>();

    /// <summary>The page's services; <paramref name="speech"/> makes speech.js say it is supported.</summary>
    private BunitJSModuleInterop? SetUp(Guid userId, bool speech = false)
    {
        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        BunitJSModuleInterop? module = null;
        if (speech)
        {
            module = _ui.JSInterop.SetupModule("./js/speech.js");
            module.Setup<bool>("isSupported").SetResult(true);
            module.Setup<bool>("start", _ => true).SetResult(true);
            module.SetupVoid("stop").SetVoidResult();
        }

        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(_api.CreateUserClient(userId));
        _ui.Services.AddScoped<BookingsApi>();
        _ui.Services.AddSingleton<TimeProvider>(_api.Clock);
        _ui.Render<MudPopoverProvider>();
        return module;
    }

    private IRenderedComponent<Search> RenderReady()
    {
        var page = _ui.Render<Search>();
        page.WaitForAssertion(() => Assert.False(page.Find("#assist-sentence").HasAttribute("readonly")), Wait);
        return page;
    }

    private static async Task AnalyseAsync(IRenderedComponent<Search> page, string sentence)
    {
        page.Find("#assist-sentence").Input(sentence);
        await page.Find("form.assist-form").SubmitAsync();
    }

    [Fact]
    public async Task A_sentence_fills_the_form_and_hints_the_rest_without_searching()
    {
        _api.Assistant.Answer = """{"day":"saturday","start":"20:00","pmr":true}""";
        SetUp((await _api.SeedDriverAsync()).Id);
        var page = RenderReady();

        await AnalyseAsync(page, "samedi soir à 20h, place PMR");

        page.WaitForAssertion(() => Assert.Equal(T("Assist_Hint_end_missing"), page.Find("#hint-end").TextContent.Trim()), Wait);
        Assert.Equal("2026-12-19", page.Find("#slot-start-date").GetAttribute("value"));
        Assert.Equal("20:00", page.Find("#slot-start").GetAttribute("value"));
        Assert.Equal("", page.Find("#slot-end").GetAttribute("value"));
        Assert.True(page.Find("#search-pmr").HasAttribute("checked"));
        Assert.Equal(T("Assist_Filled"), page.Find("#assist-status").TextContent.Trim());
        Assert.Empty(page.FindAll(".result-card"));

        await page.Find(".search-form form").SubmitAsync(); // the end is still empty
        Assert.Equal(T("Assist_CompleteFields"), page.Find("#search-error").TextContent.Trim());

        page.Find("#slot-end").Change("22:00");
        Assert.Empty(page.FindAll("#hint-end"));
        await page.Find(".search-form form").SubmitAsync();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#results-title")), Wait);
        Assert.Contains("pmr=1", Nav.Uri);
    }

    [Fact]
    public async Task A_parking_name_becomes_the_place()
    {
        var token = "Q" + Guid.NewGuid().ToString("N")[..10];
        await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), name: $"Parking {token}", latitude: 33.1, longitude: 8.1);
        _api.Assistant.Answer = $$"""{"place":"{{token}}","day":"tomorrow","start":"10:00","end":"12:00"}""";
        SetUp((await _api.SeedDriverAsync()).Id);
        var page = RenderReady();

        await AnalyseAsync(page, $"près de {token} demain de 10h à 12h");

        page.WaitForAssertion(() => Assert.Equal(string.Format(CultureInfo.CurrentCulture, T("Assist_PlaceParking"), $"Parking {token}"), page.Find(".place-status").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll(".field-hint"));
    }

    [Fact]
    public async Task A_vehicle_type_picks_that_vehicle_or_says_there_is_none()
    {
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]); // a car
        SetUp(driver.Id);
        var page = RenderReady();

        _api.Assistant.Answer = """{"day":"tomorrow","start":"10:00","end":"12:00","vehicle":"motorcycle"}""";
        await AnalyseAsync(page, "demain 10h à 12h avec ma moto");
        page.WaitForAssertion(() => Assert.Equal(T("Assist_NoVehicleOfType"), page.Find("#hint-vehicle").TextContent.Trim()), Wait);
        Assert.Equal("", page.Find("#search-vehicle").GetAttribute("value"));

        _api.Assistant.Answer = """{"day":"tomorrow","start":"10:00","end":"12:00","vehicle":"car"}""";
        await AnalyseAsync(page, "demain 10h à 12h avec ma voiture");
        page.WaitForAssertion(() => Assert.Equal(driver.VehicleIds[0].ToString(), page.Find("#search-vehicle").GetAttribute("value")), Wait);
        Assert.Empty(page.FindAll("#hint-vehicle"));
    }

    [Fact]
    public async Task An_unavailable_assistant_shows_a_message_and_the_form_still_searches()
    {
        _api.Assistant.Fails = true;
        SetUp((await _api.SeedDriverAsync()).Id);
        var page = RenderReady();

        await AnalyseAsync(page, "demain 9h");

        page.WaitForAssertion(() => Assert.Equal(T("Problem_assist_unavailable"), page.Find("#assist-error").TextContent.Trim()), Wait);
        await page.Find(".search-form form").SubmitAsync();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#results-title")), Wait);
    }

    [Fact]
    public async Task Nothing_understood_says_so()
    {
        _api.Assistant.Answer = "Sorry?";
        SetUp((await _api.SeedDriverAsync()).Id);
        var page = RenderReady();

        await AnalyseAsync(page, "bonjour");

        page.WaitForAssertion(() => Assert.Equal(T("Problem_assist_not_understood"), page.Find("#assist-error").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task A_slow_answer_shows_the_calm_line_then_stops()
    {
        _api.Assistant.Delay = TimeSpan.FromSeconds(10);
        SetUp((await _api.SeedDriverAsync()).Id);
        var box = _ui.Render<AssistantBox>(p => p
            .Add(b => b.SlowAfter, TimeSpan.FromMilliseconds(200))
            .Add(b => b.StopAfter, TimeSpan.FromSeconds(2)));
        box.WaitForAssertion(() => Assert.False(box.Find("#assist-sentence").HasAttribute("readonly")), Wait);
        box.Find("#assist-sentence").Input("demain 9h");

        var analysing = box.Find("form").SubmitAsync();

        box.WaitForAssertion(() => Assert.Equal(T("Assist_Slow"), box.Find("#assist-status").TextContent.Trim()), Wait);
        await analysing;
        box.WaitForAssertion(() => Assert.Equal(T("Assist_TooSlow"), box.Find("#assist-error").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task When_the_assistant_is_off_the_box_is_read_only_without_voice()
    {
        _api.Assistant.IsAvailable = false;
        SetUp((await _api.SeedDriverAsync()).Id, speech: true);
        var page = _ui.Render<Search>();

        page.WaitForAssertion(() => Assert.Equal(T("Assist_Off"), page.Find("#assist-off").TextContent.Trim()), Wait);
        Assert.True(page.Find("#assist-sentence").HasAttribute("readonly"));
        Assert.Empty(page.FindAll("#assist-mic"));
        Assert.True(page.Find("#assist-analyse").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Without_the_speech_api_there_is_no_microphone()
    {
        SetUp((await _api.SeedDriverAsync()).Id); // loose interop: speech.js gives nothing, like Firefox
        var page = RenderReady();

        Assert.Empty(page.FindAll("#assist-mic"));
        Assert.Empty(page.FindAll("#assist-privacy"));
    }

    [Fact]
    public async Task Voice_fills_the_box_in_the_page_language_and_a_refusal_hides_the_button()
    {
        var module = SetUp((await _api.SeedDriverAsync()).Id, speech: true)!;
        var page = RenderReady();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#assist-mic")), Wait);
        Assert.Equal(T("Assist_VoicePrivacy"), page.Find("#assist-privacy").TextContent.Trim());

        page.Find("#assist-mic").Click();

        page.WaitForAssertion(() => Assert.Equal("true", page.Find("#assist-mic").GetAttribute("aria-pressed")), Wait);
        var start = Assert.Single(module.Invocations, i => i.Identifier == "start");
        Assert.Equal(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en" ? "en-US" : "fr-FR", start.Arguments[0]);

        var box = page.FindComponent<AssistantBox>();
        await box.InvokeAsync(() => box.Instance.OnTranscript("demain à 9h", final: true));
        await box.InvokeAsync(() => box.Instance.OnEnded());
        Assert.Equal("demain à 9h", page.Find("#assist-sentence").GetAttribute("value"));
        Assert.Equal("false", page.Find("#assist-mic").GetAttribute("aria-pressed"));

        await box.InvokeAsync(() => box.Instance.OnError("not-allowed"));
        Assert.Empty(page.FindAll("#assist-mic"));
        Assert.Equal(T("Assist_VoiceRefused"), page.Find("#assist-voice-off").TextContent.Trim());
    }

    [Fact]
    public async Task The_recommended_result_has_a_badge_and_a_reason()
    {
        var owner = await _api.SeedOwnerAsync();
        var (lat, lng) = (LacLatitude + 0.7, LacLongitude + 0.95); // a place of its own
        await _api.SeedBookingParkingAsync(owner, name: "Rec near", latitude: lat + (1 * OneKmLatitude), longitude: lng);
        await _api.SeedBookingParkingAsync(owner, name: "Rec far", latitude: lat + (3 * OneKmLatitude), longitude: lng);
        SetUp((await _api.SeedDriverAsync()).Id);
        Nav.NavigateTo($"/search?{SlotQuery(Tomorrow)}&lat={lat.ToString(CultureInfo.InvariantCulture)}&lng={lng.ToString(CultureInfo.InvariantCulture)}&radiusKm=5");

        var page = _ui.Render<Search>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".result-card").Count), Wait);
        var first = page.FindAll(".result-card")[0];
        Assert.Contains("recommended", first.ClassList);
        Assert.Equal(T("Search_Recommended"), first.QuerySelector("#badge-recommended")!.TextContent.Trim());
        var reason = first.QuerySelector("#recommended-reason")!.TextContent.Trim();
        Assert.Equal(T("Search_ReasonNearest").Split('(')[0].Trim(), reason.Split('(')[0].Trim());
        Assert.EndsWith(string.Format(CultureInfo.CurrentCulture, T("Search_FreeSpaces"), 9), reason);
        Assert.Null(page.FindAll(".result-card")[1].QuerySelector("#badge-recommended"));
    }
}
