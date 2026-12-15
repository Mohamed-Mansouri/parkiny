extern alias client;

using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Api.Bff;
using Parkiny.Api.Modules.ParkingBuilder.Detection;
using Parkiny.Shared.Core;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.ParkingBuilder;
using Parkiny.Tests.Unit.ParkingBuilder;
using Builder = client::Parkiny.Client.Modules.ParkingBuilder.Pages.Builder;
using BuilderApi = client::Parkiny.Client.Modules.ParkingBuilder.BuilderApi;
using DetectionCopy = client::Parkiny.Client.Modules.ParkingBuilder.DetectionCopy;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.ParkingBuilder;

/// <summary>
/// When the AI can't help, in the builder page (003 T055, US4; FR-015–FR-017), with the real API, the fake
/// detector and a manual clock: the calm line at 10 s with "Annuler", the stop at 60 s, "Annuler", the
/// unavailable / none found / already running messages with "Réessayer", and drawing while detection runs.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BuilderDetectionFallbackTests(SqlServerFixture sql) : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ParkinyApiFactory _api = new(sql);
    private readonly BunitContext _ui = new();
    private readonly ManualTimeProvider _time = new();
    private Guid _owner;
    private SeededParking _parking = default!;

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    /// <summary>builder-canvas.js stand-in: a 980 x 580 panel; every point is the board's top-left corner.</summary>
    private sealed class CanvasModule : IJSInProcessObjectReference
    {
        public TValue Invoke<TValue>(string identifier, params object?[]? args) =>
            identifier is "size" or "view" or "toCanvas" && typeof(TValue) == typeof(double[])
                ? (TValue)(object)(identifier == "size" ? new double[] { 980, 580 } : new double[] { 0, 0, 980, 580 })
                : default!;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult(Invoke<TValue>(identifier, args));

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            ValueTask.FromResult(Invoke<TValue>(identifier, args));

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private string T(string key) => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>()[key];

    private async Task<IRenderedComponent<Builder>> OpenBuilderAsync()
    {
        _owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        _parking = await _api.SeedParkingAsync(_owner);
        await _api.SeedLevelImageAsync(_parking.LevelIds[0], TestImages.Png(800, 450));
        _api.Detector.Result = [new PixelRect(100, 100, 20, 40, 0)];

        var http = _api.CreateDefaultClient();
        http.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, _owner.ToString());
        http.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.JSInterop.Setup<IJSInProcessObjectReference>("import", "./js/builder-canvas.js").SetResult(new CanvasModule());
        var image = _ui.JSInterop.SetupModule("./js/builder-image.js");
        image.Setup<string>("objectUrl", _ => true).SetResult("blob:level-image");
        image.Setup<DetectionCopy?>("makeDetectionCopy", _ => true).SetResult(new DetectionCopy(TestImages.Jpeg(800, 450), 800, 450));
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(http);
        _ui.Services.AddScoped<BuilderApi>();
        _ui.Services.AddSingleton<TimeProvider>(_time);

        _ui.Render<MudPopoverProvider>();
        _ui.Render<MudDialogProvider>();
        var page = _ui.Render<Builder>(p => p.Add(b => b.Id, _parking.Id));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("image.level-image")), Wait);
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".assistant-notice")), Wait);
        return page;
    }

    private static void Click(IRenderedComponent<Builder> page, string selector, string? text = null) =>
        Press(page, () => page.FindAll(selector).First(e => text is null || e.TextContent.Trim() == text).Click());

    /// <summary>
    /// Polls the fake detector (bUnit's WaitForAssertion only checks again when the page renders, and the
    /// detector's counters change without a render).
    /// </summary>
    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(condition());
    }

    /// <summary>Fires a pointer or key event, again if a render replaced the element in between.</summary>
    private static void Press(IRenderedComponent<Builder> page, Action fire) =>
        page.WaitForAssertion(
            () =>
            {
                try
                {
                    fire();
                }
                catch (Bunit.Rendering.UnknownEventHandlerIdException e)
                {
                    Assert.Fail(e.Message);
                }
            },
            Wait);

    private void Detect(IRenderedComponent<Builder> page) => Click(page, ".assistant-detect button.ai-primary");

    private string Running(IRenderedComponent<Builder> page) => page.Find(".assistant-running span").TextContent.Trim();

    [Fact]
    public async Task The_calm_line_with_Annuler_shows_at_10_s_and_the_run_stops_at_60_s()
    {
        var page = await OpenBuilderAsync();
        _api.Detector.Delay = TimeSpan.FromMinutes(2);
        Detect(page);
        await UntilAsync(() => _api.Detector.Calls == 1);

        Assert.Equal(T("Builder_Ai_Running"), Running(page));
        Assert.True(page.Find(".assistant-detect button.ai-primary").HasAttribute("disabled")); // "Détecter" while it runs

        _time.Advance(TimeSpan.FromSeconds(10));
        page.WaitForAssertion(() => Assert.Equal(T("Builder_Ai_Slow"), Running(page)), Wait);
        Assert.Equal(T("Builder_Ai_Cancel"), page.Find(".assistant-running button").TextContent.Trim());

        _time.Advance(TimeSpan.FromSeconds(50));
        page.WaitForAssertion(() => Assert.Equal(T("Problem_detection_timeout"), page.Find(".assistant-problem").TextContent.Trim()), Wait);
        await UntilAsync(() => _api.Detector.WasCancelled); // the request was aborted
        Assert.Equal(T("Builder_Ai_Retry"), page.Find(".assistant-retry").TextContent.Trim());
        Assert.Empty(page.FindAll("rect.suggestion"));
        Assert.NotEmpty(page.FindAll("image.level-image")); // the image stays
    }

    [Fact]
    public async Task Annuler_stops_the_run_with_no_message()
    {
        var page = await OpenBuilderAsync();
        _api.Detector.Delay = TimeSpan.FromMinutes(2);
        Detect(page);
        await UntilAsync(() => _api.Detector.Calls == 1);

        Click(page, ".assistant-running button", T("Builder_Ai_Cancel"));

        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".assistant-running")), Wait);
        await UntilAsync(() => _api.Detector.WasCancelled);
        Assert.Empty(page.FindAll(".assistant-problem"));
        Assert.False(page.Find(".assistant-detect button.ai-primary").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Unavailable_shows_its_message_and_Reessayer_runs_again()
    {
        var page = await OpenBuilderAsync();
        _api.Detector.IsAvailable = false;

        Detect(page);

        page.WaitForAssertion(() => Assert.Equal(T("Problem_detection_unavailable"), page.Find(".assistant-problem").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("rect.suggestion"));
        Assert.Empty(page.FindAll(".suggestion-bar"));

        _api.Detector.IsAvailable = true;
        Click(page, ".assistant-retry", T("Builder_Ai_Retry"));

        page.WaitForAssertion(() => Assert.Single(page.FindAll("rect.suggestion")), Wait);
        Assert.Empty(page.FindAll(".assistant-problem"));
    }

    [Fact]
    public async Task None_found_shows_its_line_with_Reessayer()
    {
        var page = await OpenBuilderAsync();
        _api.Detector.Result = [];

        Detect(page);

        page.WaitForAssertion(() => Assert.Equal(T("Builder_Ai_NoneFound"), page.Find(".assistant-detect .assistant-hint").TextContent.Trim()), Wait);
        Assert.NotEmpty(page.FindAll(".assistant-retry"));
        Assert.Empty(page.FindAll("rect.suggestion"));
    }

    [Fact]
    public async Task A_detection_already_running_for_the_owner_shows_its_message()
    {
        var page = await OpenBuilderAsync();
        _api.Detector.Delay = TimeSpan.FromSeconds(5);
        using var otherTab = _api.CreateUserClient(_owner);
        var copy = new ByteArrayContent(TestImages.Jpeg(800, 450));
        copy.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
        var running = otherTab.PostAsync(
            $"/api/builder/parkings/{_parking.Id}/levels/{_parking.LevelIds[0]}/image/detect",
            new MultipartFormDataContent { { copy, "copy", "copy.jpg" }, { new StringContent("800"), "width" }, { new StringContent("450"), "height" } });
        await UntilAsync(() => _api.Detector.Calls == 1);

        Detect(page);

        page.WaitForAssertion(() => Assert.Equal(T("Problem_detection_running"), page.Find(".assistant-problem").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("rect.suggestion"));
        await running;
    }

    [Fact]
    public async Task Drawing_a_space_by_hand_works_while_detection_runs()
    {
        var page = await OpenBuilderAsync();
        _api.Detector.Delay = TimeSpan.FromMinutes(2);
        Detect(page);
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".assistant-running")), Wait);

        Press(page, () => page.Find(".canvas-scroll").KeyDown(new KeyboardEventArgs { Key = "p" }));
        Press(page, () => page.Find("svg.level-canvas").PointerDown(new PointerEventArgs { Button = 0, PointerId = 1 }));

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".level-canvas .space")), Wait);
        Assert.NotEmpty(page.FindAll(".assistant-running"));
        Assert.NotEmpty(page.FindAll("image.level-image"));
        Click(page, ".assistant-running button"); // stop it before the test ends
    }
}
