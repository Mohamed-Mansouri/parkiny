extern alias client;

using System.Globalization;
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
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.ParkingBuilder;
using AssistantPanel = client::Parkiny.Client.Modules.ParkingBuilder.Canvas.AssistantPanel;
using Builder = client::Parkiny.Client.Modules.ParkingBuilder.Pages.Builder;
using BuilderApi = client::Parkiny.Client.Modules.ParkingBuilder.BuilderApi;
using DetectionCopy = client::Parkiny.Client.Modules.ParkingBuilder.DetectionCopy;
using EditorState = client::Parkiny.Client.Modules.ParkingBuilder.Canvas.EditorState;
using SaveOutcome = client::Parkiny.Client.Modules.ParkingBuilder.Canvas.SaveOutcome;
using SuggestionBar = client::Parkiny.Client.Modules.ParkingBuilder.Canvas.SuggestionBar;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.ParkingBuilder;

/// <summary>
/// Detection and suggestions in the builder page (003 T035, US2), rendered with bUnit against the real API
/// and the fake detector: the FR-023 notice, the result wording, "Accepter" as one undo step, "Ignorer",
/// and the warning before a level switch (FR-021).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BuilderSuggestionTests(SqlServerFixture sql) : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    // The seeded image is 800 × 450 px; fitted to the board at scale 3 it covers x 0–2400, y 25–1375. The
    // browser's copy (faked here) is 800 × 450 too, so a copy pixel (x, y) is the board point (3x, 25 + 3y).
    private static readonly byte[] CopyBytes = TestImages.Jpeg(800, 450);

    private readonly ParkinyApiFactory _api = new(sql);
    private readonly BunitContext _ui = new();

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    /// <summary>builder-canvas.js stand-in: a 980 x 580 panel; everything else does nothing.</summary>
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

    /// <summary>Three suggestions in the open, and one on the seeded space A01 (x 75–125, y 50–150 on the board).</summary>
    private static readonly PixelRect[] Detected =
    [
        new(100, 100, 20, 40, 0),
        new(130, 100, 20, 40, 0),
        new(160, 100, 20, 40, 0),
        new(100 / 3.0, 25, 50 / 3.0, 100 / 3.0, 0),
    ];

    private async Task<(IRenderedComponent<Builder> Page, IRenderedComponent<MudDialogProvider> Dialogs)> OpenBuilderAsync(params string[] levels)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, levelNames: levels.Length > 0 ? levels : ["Niveau 0"]);
        await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01");
        await _api.SeedLevelImageAsync(parking.LevelIds[0], TestImages.Png(800, 450));
        _api.Detector.Result = Detected;

        var http = _api.CreateDefaultClient();
        http.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, owner.ToString());
        http.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);

        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.JSInterop.Setup<IJSInProcessObjectReference>("import", "./js/builder-canvas.js").SetResult(new CanvasModule());
        var image = _ui.JSInterop.SetupModule("./js/builder-image.js");
        image.Setup<string>("objectUrl", _ => true).SetResult("blob:level-image");
        image.Setup<DetectionCopy?>("makeDetectionCopy", _ => true).SetResult(new DetectionCopy(CopyBytes, 800, 450));
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(http);
        _ui.Services.AddScoped<BuilderApi>();

        _ui.Render<MudPopoverProvider>();
        var dialogs = _ui.Render<MudDialogProvider>();
        var page = _ui.Render<Builder>(p => p.Add(b => b.Id, parking.Id));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("image.level-image")), Wait);
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".assistant-notice")), Wait);
        return (page, dialogs);
    }

    private void Click<TComponent>(IRenderedComponent<TComponent> page, string selector, string? text = null)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        page.WaitForAssertion(
            () =>
            {
                try
                {
                    page.FindAll(selector).First(e => text is null || e.TextContent.Trim() == text).Click();
                }
                catch (Bunit.Rendering.UnknownEventHandlerIdException e)
                {
                    Assert.Fail(e.Message);
                }
            },
            Wait);

    private void Detect(IRenderedComponent<Builder> page)
    {
        Click(page, ".assistant-detect button", T("Builder_Ai_Detect"));
        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll("rect.suggestion").Count), Wait);
    }

    private static int Spaces(IRenderedComponent<Builder> page) => page.FindAll(".level-canvas .space").Count;

    [Fact]
    public async Task The_notice_is_visible_above_Detecter_without_a_click()
    {
        var (page, _) = await OpenBuilderAsync();

        var detect = page.Find(".assistant-detect");
        Assert.Equal(T("Builder_Ai_Notice"), detect.QuerySelector(".assistant-notice")!.TextContent.Trim());
        var children = detect.Children.ToList();
        Assert.True(children.FindIndex(c => c.ClassList.Contains("assistant-notice")) < children.FindIndex(c => c.LocalName == "button"));
    }

    [Fact]
    public async Task Detection_shows_the_suggestions_and_their_counts_and_leaves_the_layout_unchanged()
    {
        var (page, _) = await OpenBuilderAsync();

        Detect(page);

        Assert.Equal(
            $"{T("Builder_Ai_SuggestionTitle")} · {string.Format(T("Builder_Ai_Found"), 3)} · {T("Builder_Ai_AlreadyDrawnOne")}",
            page.Find(".suggestion-text").TextContent.Trim());
        Assert.Equal(1, Spaces(page)); // FR-008: not part of the layout
        Assert.Equal((800, 450), (_api.Detector.LastImage!.PixelWidth, _api.Detector.LastImage.PixelHeight));
    }

    [Fact]
    public async Task Accepter_adds_every_suggestion_as_one_undo_step_and_Redo_brings_them_back()
    {
        var (page, _) = await OpenBuilderAsync();
        Detect(page);

        Click(page, ".suggestion-accept");

        page.WaitForAssertion(() => Assert.Equal(4, Spaces(page)), Wait);
        Assert.Empty(page.FindAll(".suggestion-bar"));
        Assert.Empty(page.FindAll("rect.suggestion"));

        Click(page, $"button[aria-label='{T("Builder_Undo")}']");
        page.WaitForAssertion(() => Assert.Equal(1, Spaces(page)), Wait);
        Click(page, $"button[aria-label='{T("Builder_Redo")}']");
        page.WaitForAssertion(() => Assert.Equal(4, Spaces(page)), Wait);
    }

    [Fact]
    public async Task Ignorer_drops_every_suggestion_and_adds_nothing()
    {
        var (page, _) = await OpenBuilderAsync();
        Detect(page);

        Click(page, ".suggestion-ignore");

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("rect.suggestion")), Wait);
        Assert.Empty(page.FindAll(".suggestion-bar"));
        Assert.Equal(1, Spaces(page));
    }

    [Fact]
    public async Task Switching_level_with_suggestions_waiting_asks_first_with_their_count()
    {
        var (page, dialogs) = await OpenBuilderAsync("Niveau 0", "Niveau 1");
        Detect(page);

        Click(page, "button.level-tab", "Niveau 1");
        dialogs.WaitForAssertion(() => Assert.Contains(string.Format(T("Builder_Ai_LoseText"), 3), dialogs.Find(".confirm-dialog-message").TextContent), Wait);

        // "Rester": the suggestions stay and so does the level.
        Click(dialogs, "button", T("Builder_Ai_Stay"));
        dialogs.WaitForAssertion(() => Assert.Empty(dialogs.FindAll(".confirm-dialog")), Wait);
        Assert.Equal(3, page.FindAll("rect.suggestion").Count);
        Assert.Equal("Niveau 0", page.Find("button.level-tab.current").TextContent.Trim());

        // "Continuer": the level switches and the suggestions are gone.
        Click(page, "button.level-tab", "Niveau 1");
        Click(dialogs, "button", T("Builder_Ai_Continue"));
        page.WaitForAssertion(() => Assert.Equal("Niveau 1", page.Find("button.level-tab.current").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("rect.suggestion"));
    }

    // ---- US3 (T050): one by one ---------------------------------------------------------------------------

    /// <summary>A press and release on the first suggestion with the select tool: it gets selected.</summary>
    private static void SelectFirstSuggestion(IRenderedComponent<Builder> page)
    {
        Press(page, () => page.Find("rect.suggestion").PointerDown(new PointerEventArgs { Button = 0, PointerId = 1 }));
        Press(page, () => page.Find("svg.level-canvas").PointerUp(new PointerEventArgs { Button = 0, PointerId = 1 }));
        page.WaitForAssertion(() => Assert.Single(page.FindAll("rect.suggestion.selected")), Wait);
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

    [Fact]
    public async Task Selecting_a_suggestion_shows_its_handles_and_its_own_Accepter_and_Ignorer()
    {
        var (page, _) = await OpenBuilderAsync();
        Detect(page);

        SelectFirstSuggestion(page);

        Assert.Single(page.FindAll("g.handles.suggestion-handles .handle.resize"));
        Assert.Single(page.FindAll("g.handles.suggestion-handles .handle.rotate"));
        var bar = page.Find(".suggestion-own-bar");
        Assert.Equal(T("Builder_Ai_AcceptOne"), bar.QuerySelector(".suggestion-own-accept")!.TextContent.Trim());
        Assert.Equal(T("Builder_Ai_IgnoreOne"), bar.QuerySelector(".suggestion-own-ignore")!.TextContent.Trim());
    }

    [Fact]
    public async Task Accepting_one_adds_one_space_and_the_header_count_follows()
    {
        var (page, _) = await OpenBuilderAsync();
        Detect(page);

        SelectFirstSuggestion(page);
        Click(page, ".suggestion-own-accept");

        page.WaitForAssertion(() => Assert.Equal(2, Spaces(page)), Wait);
        Assert.Equal(2, page.FindAll("rect.suggestion").Count);
        Assert.Empty(page.FindAll(".suggestion-own-bar"));
        Assert.Equal(
            $"{T("Builder_Ai_SuggestionTitle")} · {string.Format(T("Builder_Ai_Found"), 2)} · {T("Builder_Ai_AlreadyDrawnOne")}",
            page.Find(".suggestion-text").TextContent.Trim());

        Click(page, $"button[aria-label='{T("Builder_Undo")}']"); // one undo step
        page.WaitForAssertion(() => Assert.Equal(1, Spaces(page)), Wait);
    }

    [Fact]
    public async Task Ignoring_them_one_by_one_adds_nothing_and_the_last_one_clears_the_header()
    {
        var (page, _) = await OpenBuilderAsync();
        Detect(page);

        for (var left = 2; left >= 0; left--)
        {
            SelectFirstSuggestion(page);
            Click(page, ".suggestion-own-ignore");
            page.WaitForAssertion(() => Assert.Equal(left, page.FindAll("rect.suggestion").Count), Wait);
        }

        Assert.Empty(page.FindAll(".suggestion-bar"));
        Assert.Equal(1, Spaces(page));
    }

    [Fact]
    public async Task Drawing_tools_still_work_on_top_of_waiting_suggestions()
    {
        var (page, _) = await OpenBuilderAsync();
        Detect(page);

        Press(page, () => page.Find(".canvas-scroll").KeyDown(new KeyboardEventArgs { Key = "p" })); // "Place" tool
        Press(page, () => page.Find("rect.suggestion").PointerDown(new PointerEventArgs { Button = 0, PointerId = 1 }));

        page.WaitForAssertion(() => Assert.Equal(2, Spaces(page)), Wait); // a space is placed, the suggestion isn't picked
        Assert.Empty(page.FindAll("rect.suggestion.selected"));
        Assert.Equal(3, page.FindAll("rect.suggestion").Count);
    }

    [Fact]
    public void The_result_wording_has_four_cases()
    {
        _ui.Services.AddLocalization();
        var localizer = _ui.Services.GetRequiredService<IStringLocalizer<UiText>>();

        Assert.Equal(T("Builder_Ai_NoneFound"), SuggestionBar.Text(localizer, DetectionWording.NoneFound, 0, 0));
        Assert.Equal(string.Format(T("Builder_Ai_Found"), 8), SuggestionBar.Text(localizer, DetectionWording.NoneHidden, 8, 0));
        Assert.Equal(
            $"{string.Format(T("Builder_Ai_Found"), 8)} · {string.Format(T("Builder_Ai_AlreadyDrawn"), 3)}",
            SuggestionBar.Text(localizer, DetectionWording.SomeHidden, 8, 3));
        Assert.Equal(string.Format(T("Builder_Ai_AllDrawn"), 3), SuggestionBar.Text(localizer, DetectionWording.AllHidden, 0, 3));
    }

    [Theory]
    [InlineData("fr-FR", "Plan d'un niveau souterrain ou couvert : photographiez le plan d'évacuation ou exportez le plan en image (PNG/JPG).")]
    [InlineData("en", "Plan of an underground or covered level: take a photo of the evacuation plan or export the plan as an image (PNG/JPG).")]
    public void The_upload_help_says_how_to_get_a_plan_of_a_covered_level(string culture, string expected)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            _ui.JSInterop.Mode = JSRuntimeMode.Loose;
            _ui.Services.AddMudServices();
            _ui.Services.AddLocalization();
            var state = new EditorState(LevelLayout.Empty, [], [], (layout, _) => Task.FromResult(SaveOutcome.Success(layout)));

            var panel = _ui.Render<AssistantPanel>(p => p
                .Add(a => a.State, state)
                .Add(a => a.Upload, (_, _) => Task.FromResult<string?>(null))
                .Add(a => a.Remove, () => Task.FromResult<string?>(null)));

            Assert.Equal(expected, panel.Find(".assistant-plan-hint").TextContent.Trim()); // FR-001 (Med, P-0087)
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Theory]
    [InlineData("fr-FR", "Projet universitaire : l'image est envoyée à un service d'IA externe pour l'analyse. N'utilisez que des images de test.")]
    [InlineData("en", "University project: the image is sent to an outside AI service for analysis. Use test images only.")]
    public void The_notice_is_in_French_and_English(string culture, string expected)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            _ui.JSInterop.Mode = JSRuntimeMode.Loose;
            _ui.Services.AddMudServices();
            _ui.Services.AddLocalization();
            var state = new EditorState(LevelLayout.Empty, [], [], (layout, _) => Task.FromResult(SaveOutcome.Success(layout)));
            state.SetImage(new LevelImageInfo(LevelImageRules.Png, 800, 450, 100, 1, 1200, 700, 3, 0, false));

            var panel = _ui.Render<AssistantPanel>(p => p
                .Add(a => a.State, state)
                .Add(a => a.Upload, (_, _) => Task.FromResult<string?>(null))
                .Add(a => a.Remove, () => Task.FromResult<string?>(null))
                .Add(a => a.Detect, () => Task.CompletedTask)
                .Add(a => a.Info, new DetectionInfo(true, true)));

            Assert.Equal(expected, panel.Find(".assistant-notice").TextContent.Trim());
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
