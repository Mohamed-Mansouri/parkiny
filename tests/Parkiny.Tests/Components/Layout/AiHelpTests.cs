extern alias client;

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Shared.ParkingBuilder;
using AdminModeration = client::Parkiny.Client.Modules.Reviews.Pages.AdminModeration;
using AiHelp = client::Parkiny.Client.Layout.AiHelp;
using AiHelpButton = client::Parkiny.Client.Layout.AiHelpButton;
using AssistantBox = client::Parkiny.Client.Modules.Bookings.Components.AssistantBox;
using AssistantPanel = client::Parkiny.Client.Modules.ParkingBuilder.Canvas.AssistantPanel;
using BookingsApi = client::Parkiny.Client.Modules.Bookings.BookingsApi;
using EditorState = client::Parkiny.Client.Modules.ParkingBuilder.Canvas.EditorState;
using PaymentsApi = client::Parkiny.Client.Modules.Payments.PaymentsApi;
using PriceSuggestions = client::Parkiny.Client.Modules.Payments.Components.PriceSuggestions;
using ReviewAnalysisPanel = client::Parkiny.Client.Modules.Reviews.Components.ReviewAnalysisPanel;
using ReviewsApi = client::Parkiny.Client.Modules.Reviews.ReviewsApi;
using SaveOutcome = client::Parkiny.Client.Modules.ParkingBuilder.Canvas.SaveOutcome;
using SuggestionBar = client::Parkiny.Client.Modules.ParkingBuilder.Canvas.SuggestionBar;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Layout;

/// <summary>
/// P-0204: the "?" of every AI feature and the dialog that explains it. The explanations are fixed HTML files
/// (src/Parkiny.Client/Help/Ai/&lt;feature&gt;.&lt;fr|en&gt;.html, embedded): both languages must exist for every feature and
/// differ; the "?" must sit next to each AI feature, open the dialog with the right title and content in the page language,
/// close with Close or Escape, and be a real button (keyboard operable).
/// </summary>
public sealed class AiHelpTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly string[] Sections = ["h3"];

    private readonly BunitContext _ui = new();
    private readonly CultureInfo _culture = CultureInfo.CurrentUICulture;
    private IRenderedComponent<MudDialogProvider> _dialogs = default!;

    public ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = _culture;
        return _ui.DisposeAsync();
    }

    public static TheoryData<string> Features => new(AiHelp.Features);

    public static TheoryData<string, string> FeaturesAndLanguages
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var feature in AiHelp.Features)
            {
                foreach (var language in AiHelp.Languages)
                {
                    data.Add(feature, language);
                }
            }

            return data;
        }
    }

    private static string HelpFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var folder = Path.Combine(dir.FullName, "src", "Parkiny.Client", "Help", "Ai");
            if (Directory.Exists(folder))
            {
                return folder;
            }
        }

        throw new DirectoryNotFoundException("Help/Ai not found above " + AppContext.BaseDirectory);
    }

    private IStringLocalizer<UiText> Localizer => _ui.Services.GetRequiredService<IStringLocalizer<UiText>>();

    private string T(string key) => Localizer[key];

    private void SetUp(string culture = "en", bool apis = false)
    {
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        if (apis)
        {
            AddApis(); // before the first render: the services can not be added after
        }

        _ui.Render<MudPopoverProvider>();
        _dialogs = _ui.Render<MudDialogProvider>();
    }

    // ---- the template files ----

    [Theory]
    [MemberData(nameof(FeaturesAndLanguages))]
    public void Every_feature_has_a_file_and_an_embedded_template_in_both_languages(string feature, string language)
    {
        var file = Path.Combine(HelpFolder(), $"{feature}.{language}.html");
        Assert.True(File.Exists(file), file);
        Assert.False(string.IsNullOrWhiteSpace(File.ReadAllText(file)));

        var template = AiHelp.Template(feature, language);
        Assert.Equal(File.ReadAllText(file), template); // the embedded copy is the file
        // P-0205: the explanation is technical: 8 numbered sections (where, call, prompt, sent, after, limits, fallback, sequence) + source files.
        Assert.Equal(9, template.Split("<h3>").Length - 1);
        Assert.Contains("<pre><code>", template); // at least one command line, prompt or schema
        Assert.Contains("<table>", template);
        Assert.Contains(language == "fr" ? "<h3>Fichiers source</h3>" : "<h3>Source files</h3>", template);
        Assert.Contains("src/Parkiny.", template); // real paths
        Assert.DoesNotContain("<script", template, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick", template, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [MemberData(nameof(FeaturesAndLanguages))]
    public void The_explanations_name_the_claude_command_and_hold_no_secret_or_address(string feature, string language)
    {
        var template = AiHelp.Template(feature, language);

        Assert.Contains("claude -p", template);
        Assert.Contains("--tools", template);
        Assert.Contains("--output-format json", template);

        Assert.DoesNotMatch(@"[\w.+-]+@[\w-]+\.[a-z]{2,}", template); // no e-mail address
        Assert.DoesNotMatch(@"sk-[A-Za-z0-9]{10,}", template); // no API key
        Assert.DoesNotContain("ANTHROPIC_API_KEY", template, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Features))]
    public void The_french_and_english_explanations_differ_and_are_of_a_readable_length(string feature)
    {
        var fr = AiHelp.Template(feature, "fr");
        var en = AiHelp.Template(feature, "en");

        Assert.NotEqual(fr, en);
        Assert.Contains("L'appel exact", fr);
        Assert.Contains("The exact call", en);
        foreach (var text in new[] { fr, en })
        {
            var words = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
            Assert.InRange(words, 300, 1500); // prose plus the command, prompt and schema blocks
        }
    }

    [Fact]
    public void No_help_file_is_left_without_a_feature()
    {
        var expected = AiHelp.Features.SelectMany(f => AiHelp.Languages.Select(l => $"{f}.{l}.html")).Order().ToList();
        var found = Directory.GetFiles(HelpFolder(), "*.html").Select(f => Path.GetFileName(f)!).Order().ToList();

        Assert.Equal(expected, found);
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("en")]
    public void The_dialog_texts_and_every_title_exist_in_both_languages(string culture)
    {
        SetUp(culture);

        foreach (var key in AiHelp.Features.Select(f => "AiHelp_Title_" + f).Concat(["AiHelp_Button", "AiHelp_Close"]))
        {
            Assert.False(Localizer[key].ResourceNotFound, key + " in " + culture);
            Assert.False(string.IsNullOrWhiteSpace(Localizer[key].Value));
        }
    }

    // ---- the button and the dialog ----

    [Fact]
    public void The_button_is_a_real_labelled_button_that_keyboard_users_can_reach()
    {
        SetUp();
        var cut = _ui.Render<AiHelpButton>(p => p.Add(b => b.Feature, AiHelp.SearchAssistant));

        var button = cut.Find("button.ai-help-btn");
        Assert.Equal("button", button.GetAttribute("type"));
        Assert.Equal("How does this work?", button.GetAttribute("aria-label"));
        Assert.Equal("How does this work?", button.GetAttribute("title"));
        Assert.Null(button.GetAttribute("tabindex")); // in the tab order: Enter and Space click a native button
        Assert.Equal("?", button.TextContent.Trim());
    }

    [Theory]
    [InlineData("en", AiHelp.BuilderDetect, "AI space detection", "The exact call")]
    [InlineData("fr", AiHelp.BuilderDetect, "Détection IA des places", "L'appel exact")]
    [InlineData("en", AiHelp.SearchAssistant, "Search assistant", "The prompt")]
    [InlineData("fr", AiHelp.PriceSuggestion, "Suggestion de prix par IA", "Le prompt")]
    [InlineData("en", AiHelp.ReviewAnalysis, "AI review analysis", "Source files")]
    [InlineData("fr", AiHelp.ReviewFlags, "Signalements IA des avis", "Fichiers source")]
    public void Clicking_the_button_opens_the_dialog_with_the_feature_title_and_the_explanation_in_the_page_language(
        string culture, string feature, string title, string heading)
    {
        SetUp(culture);
        var cut = _ui.Render<AiHelpButton>(p => p.Add(b => b.Feature, feature));

        cut.Find("button.ai-help-btn").Click();

        _dialogs.WaitForAssertion(() => Assert.NotEmpty(_dialogs.FindAll(".ai-help-dialog")), Wait);
        Assert.Equal(title, _dialogs.Find(".ai-help-title").TextContent.Trim());
        // The HTML parser adds the implicit <tbody> of every table: it is not part of the file.
        var shown = _dialogs.Find(".ai-help").InnerHtml.Replace("<tbody>", "").Replace("</tbody>", "");
        Assert.Equal(AiHelp.Template(feature, culture).Trim(), shown.Trim(), ignoreLineEndingDifferences: true);
        Assert.Contains(_dialogs.FindAll(".ai-help h3"), h => h.TextContent.Contains(heading));
        Assert.Equal(culture, _dialogs.Find(".ai-help").GetAttribute("lang"));
        Assert.Equal(T("AiHelp_Close"), _dialogs.Find(".ai-help-close").TextContent.Trim());
    }

    [Fact]
    public void The_close_button_closes_the_dialog()
    {
        SetUp();
        var cut = _ui.Render<AiHelpButton>(p => p.Add(b => b.Feature, AiHelp.PriceSuggestion));
        cut.Find("button.ai-help-btn").Click();
        _dialogs.WaitForAssertion(() => Assert.NotEmpty(_dialogs.FindAll(".ai-help-dialog")), Wait);

        _dialogs.Find(".ai-help-close").Click();

        _dialogs.WaitForAssertion(() => Assert.Empty(_dialogs.FindAll(".ai-help-dialog")), Wait);
    }

    [Fact]
    public void The_dialog_is_set_to_close_on_Escape_MudBlazor_listens_for_the_key_in_the_browser()
    {
        SetUp();
        var cut = _ui.Render<AiHelpButton>(p => p.Add(b => b.Feature, AiHelp.ReviewAnalysis));

        cut.Find("button.ai-help-btn").Click();

        _dialogs.WaitForAssertion(() => Assert.NotEmpty(_dialogs.FindAll(".ai-help-dialog")), Wait);
        Assert.True(client::Parkiny.Client.Layout.AiHelpDialog.Options.CloseOnEscapeKey);
        Assert.True(client::Parkiny.Client.Layout.AiHelpDialog.Options.BackdropClick ?? true);
        Assert.NotEmpty(_dialogs.FindAll(".mud-overlay-dialog, .mud-dialog-container")); // the overlay that holds the focus
    }

    // ---- P-0206: width and table layout ----

    [Fact]
    public void The_dialog_is_wide_enough_for_the_tables_and_stays_a_full_width_dialog()
    {
        var options = client::Parkiny.Client.Layout.AiHelpDialog.Options;

        Assert.Equal(MaxWidth.Large, options.MaxWidth); // not Small (600 px): the tables need about 1000 px
        Assert.True(options.FullWidth);
    }

    private static string HelpCss()
    {
        var css = File.ReadAllText(Path.Combine(HelpFolder(), "..", "..", "wwwroot", "css", "app.css"));
        return css[css.IndexOf(".ai-help-head", StringComparison.Ordinal)..];
    }

    [Fact]
    public void The_help_css_keeps_label_cells_on_one_line_and_never_breaks_a_word_anywhere()
    {
        var css = System.Text.RegularExpressions.Regex.Replace(HelpCss(), @"\s+", " ");

        Assert.Matches(@"\.ai-help tr > :first-child \{[^}]*white-space: nowrap;", css);
        Assert.Matches(@"\.ai-help tr > :first-child \{[^}]*min-width: ", css);
        Assert.Matches(@"\.mud-dialog\.ai-help-dialog \{[^}]*width: min\(1000px, calc\(100vw - 1rem\)\)", css);
        Assert.DoesNotContain("break-all", css);
        Assert.DoesNotContain("overflow-wrap: anywhere", css);
        Assert.DoesNotContain("word-break: break-word", css);
        Assert.Matches(@"\.ai-help code \{[^}]*overflow-wrap: break-word;", css); // only long code tokens may break
        Assert.Matches(@"\.ai-help pre \{[^}]*overflow-x: auto;", css); // a code block scrolls inside itself
    }

    // ---- where the "?" sits ----

    private sealed class Quiet : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("{\"type\":\"not_found\",\"status\":404}", System.Text.Encoding.UTF8, "application/problem+json"),
            });
    }

    private HttpClient Http() => new(new Quiet()) { BaseAddress = new Uri("http://localhost/") };

    private void AddApis()
    {
        _ui.Services.AddSingleton(sp => new BookingsApi(Http(), sp.GetRequiredService<IStringLocalizer<UiText>>()));
        _ui.Services.AddSingleton(sp => new PaymentsApi(Http(), sp.GetRequiredService<IStringLocalizer<UiText>>()));
        _ui.Services.AddSingleton(sp => new ReviewsApi(Http(), sp.GetRequiredService<IStringLocalizer<UiText>>()));
    }

    private static void AssertButton(AngleSharp.Dom.IElement scope, string feature)
    {
        var button = Assert.Single(scope.QuerySelectorAll($"button.ai-help-btn[data-feature={feature}]"));
        Assert.Equal("How does this work?", button.GetAttribute("aria-label"));
    }

    [Fact]
    public void The_builder_assistant_panel_and_its_suggestion_bar_have_a_question_mark()
    {
        SetUp();
        var state = new EditorState(LevelLayout.Empty, [], [], (layout, _) => Task.FromResult(SaveOutcome.Success(layout)));

        var panel = _ui.Render<AssistantPanel>(p => p
            .Add(a => a.State, state)
            .Add(a => a.Upload, (_, _) => Task.FromResult<string?>(null))
            .Add(a => a.Remove, () => Task.FromResult<string?>(null)));

        AssertButton(panel.Find(".ai-help-head"), AiHelp.BuilderDetect);

        state.SetImage(new LevelImageInfo(LevelImageRules.Jpeg, 800, 400, 1234, 1, 1200, 700, 2, 0, false));
        state.ShowDetection([new PixelRectDto(10, 10, 5, 10, 0)], 400);
        var bar = _ui.Render<SuggestionBar>(p => p.Add(b => b.State, state));

        AssertButton(bar.Find(".suggestion-bar"), AiHelp.BuilderDetect);
    }

    [Fact]
    public void The_search_assistant_bar_has_a_question_mark_next_to_its_title()
    {
        SetUp(apis: true);

        var box = _ui.Render<AssistantBox>();

        AssertButton(box.Find(".assist-bar"), AiHelp.SearchAssistant);
    }

    [Fact]
    public void The_price_suggestion_panel_has_a_question_mark_next_to_its_title()
    {
        SetUp(apis: true);

        var panel = _ui.Render<PriceSuggestions>(p => p.Add(x => x.ParkingId, Guid.NewGuid()));

        AssertButton(panel.Find(".ai-help-head"), AiHelp.PriceSuggestion);
    }

    [Fact]
    public void The_review_analysis_panel_has_a_question_mark_next_to_its_title()
    {
        SetUp(apis: true);

        var panel = _ui.Render<ReviewAnalysisPanel>(p => p.Add(x => x.ParkingId, Guid.NewGuid()));

        AssertButton(panel.Find(".ai-help-head"), AiHelp.ReviewAnalysis);
    }

    [Fact]
    public void The_admin_moderation_page_has_a_question_mark_next_to_the_ai_flag_filter()
    {
        SetUp(apis: true);

        var page = _ui.Render<AdminModeration>();

        AssertButton(page.Find(".ai-help-inline"), AiHelp.ReviewFlags);
        Assert.NotNull(page.Find(".ai-help-inline #moderation-ai-filter"));
    }

    [Fact]
    public void In_french_the_button_label_and_the_dialog_follow_the_page_language()
    {
        SetUp("fr", apis: true);
        var box = _ui.Render<AssistantBox>();

        var button = box.Find(".assist-bar button.ai-help-btn");
        Assert.Equal("Comment ça marche ?", button.GetAttribute("aria-label"));
        button.Click();

        _dialogs.WaitForAssertion(() => Assert.Equal("Assistant de recherche", _dialogs.Find(".ai-help-title").TextContent.Trim()), Wait);
    }
}
