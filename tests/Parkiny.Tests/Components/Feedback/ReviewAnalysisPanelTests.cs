extern alias client;

using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor.Services;
using Parkiny.Shared.Feedback;
using ReviewAnalysisPanel = client::Parkiny.Client.Modules.Reviews.Components.ReviewAnalysisPanel;
using ReviewsApi = client::Parkiny.Client.Modules.Reviews.ReviewsApi;
using UiText = client::Parkiny.Client.Resources.UiText;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// 009 T016: the « Analyser les avis » panel against a scripted server (no database): the AI and automatic badges, the notes, the
/// minimum, « Analyse… », « Réanalyser » only when offered, the summary in the page language without a new call, and the calm
/// lines for 404 and 409.
/// </summary>
public sealed class ReviewAnalysisPanelTests : IAsyncDisposable
{
    private static readonly Guid ParkingId = Guid.Parse("00000000-0000-4000-8000-0000000000a1");
    private readonly BunitContext _ui = new();

    public ValueTask DisposeAsync() => _ui.DisposeAsync();

    private sealed class Scripted(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public int Gets { get; private set; }

        public int Posts { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                Posts++;
            }
            else
            {
                Gets++;
            }

            return await answer(request).WaitAsync(cancellationToken);
        }
    }

    private static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(body) };

    private static HttpResponseMessage Problem(HttpStatusCode status, string type) =>
        new(status) { Content = new StringContent($"{{\"type\":\"{type}\",\"status\":{(int)status}}}", System.Text.Encoding.UTF8, "application/problem+json") };

    public static ReviewAnalysisDto Analysis(string source = "ai", string? aiNote = null, bool summary = true) => new(
        source, aiNote, DateTimeOffset.Parse("2026-12-10T10:00:00Z"), 8,
        new ReviewSharesDto(50, 25, 25),
        [new ReviewThemeDto("cleanliness", 4, "negative"), new ReviewThemeDto("price", 2, "positive")],
        summary ? "Résumé français des avis." : null,
        summary ? "English summary of the reviews." : null,
        summary ? [new ReviewSuggestionDto("Nettoyer l'entrée.", "Clean the entrance.")] : [],
        []);

    public static ReviewAnalysisStateDto State(
        ReviewAnalysisDto? analysis, int commented = 8, bool canReanalyse = false, int newReviews = 0, int changed = 0, bool replaced = false) =>
        new(true, commented, 5, analysis, newReviews, changed, canReanalyse, replaced);

    private (IRenderedComponent<ReviewAnalysisPanel> Panel, Scripted Server) Render(
        Func<HttpRequestMessage, Task<HttpResponseMessage>> answer, TimeSpan? slow = null, TimeSpan? stop = null)
    {
        var server = new Scripted(answer);
        _ui.JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(sp => new ReviewsApi(
            new HttpClient(server) { BaseAddress = new Uri("http://localhost/") }, sp.GetRequiredService<IStringLocalizer<UiText>>()));
        var panel = _ui.Render<ReviewAnalysisPanel>(p =>
        {
            p.Add(c => c.ParkingId, ParkingId);
            if (slow is { } s)
            {
                p.Add(c => c.SlowAfter, s);
            }

            if (stop is { } t)
            {
                p.Add(c => c.StopAfter, t);
            }
        });
        return (panel, server);
    }

    [Fact]
    public void A_stored_ai_analysis_shows_at_once_with_the_ai_badge_and_no_ai_call()
    {
        var (panel, server) = Render(_ => Task.FromResult(Json(State(Analysis()))));

        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-result")), Wait);
        Assert.Equal(T(_ui, "ReviewAi_BadgeAi"), panel.Find(".badge-ai").TextContent.Trim());
        Assert.Empty(panel.FindAll(".badge-auto"));
        Assert.Equal(1, server.Gets);
        Assert.Equal(0, server.Posts);
        Assert.Empty(panel.FindAll("#review-ai-run"));
        Assert.Equal(2, panel.FindAll("#review-ai-themes li").Count);
        Assert.Equal(1, panel.FindAll("#review-ai-suggestions li").Count);
    }

    [Fact]
    public async Task The_summary_and_suggestions_follow_the_page_language_without_a_new_call()
    {
        var (panel, server) = Render(_ => Task.FromResult(Json(State(Analysis()))));
        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-summary")), Wait);
        (string, string) Read() => (panel.Find("#review-ai-summary").TextContent, panel.Find("#review-ai-suggestions li").TextContent);

        var french = ((string, string))default;
        var english = ((string, string))default;
        await InCultureAsync("fr", () =>
        {
            panel.Render();
            french = Read();
            return Task.CompletedTask;
        });
        await InCultureAsync("en", () =>
        {
            panel.Render();
            english = Read();
            return Task.CompletedTask;
        });

        Assert.Equal(("Résumé français des avis.", "Nettoyer l'entrée."), french);
        Assert.Equal(("English summary of the reviews.", "Clean the entrance."), english);
        Assert.Equal(1, server.Gets);
        Assert.Equal(0, server.Posts);
    }

    [Fact]
    public void An_automatic_analysis_has_the_automatic_badge_a_note_and_no_summary_box()
    {
        var (panel, _) = Render(_ => Task.FromResult(Json(State(Analysis("rules", "ai_off", summary: false)))));

        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-result")), Wait);
        Assert.Equal(T(_ui, "ReviewAi_BadgeAuto"), panel.Find(".badge-auto").TextContent.Trim());
        Assert.Empty(panel.FindAll(".badge-ai"));
        Assert.Equal(T(_ui, "ReviewAi_NoteAiOff"), panel.Find("#review-ai-note").TextContent.Trim());
        Assert.Empty(panel.FindAll("#review-ai-summary"));
        Assert.NotEmpty(panel.FindAll("#review-ai-no-summary"));
        Assert.Empty(panel.FindAll("#review-ai-suggestions"));
    }

    [Theory]
    [InlineData("ai_busy", "ReviewAi_NoteAiBusy")]
    [InlineData("ai_failed", "ReviewAi_NoteAiFailed")]
    [InlineData("ai_timeout", "ReviewAi_NoteAiTimeout")]
    public void Each_note_code_has_its_own_calm_text(string code, string key)
    {
        var (panel, _) = Render(_ => Task.FromResult(Json(State(Analysis("rules", code, summary: false)))));

        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-note")), Wait);
        Assert.Equal(T(_ui, key), panel.Find("#review-ai-note").TextContent.Trim());
    }

    [Fact]
    public void Under_the_minimum_the_count_is_shown_and_the_button_is_disabled()
    {
        var (panel, _) = Render(_ => Task.FromResult(Json(State(null, commented: 4))));

        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-not-enough")), Wait);
        Assert.Equal(string.Format(System.Globalization.CultureInfo.CurrentCulture, T(_ui, "ReviewAi_NotEnoughCount"), 4, 5), panel.Find("#review-ai-not-enough").TextContent.Trim());
        Assert.True(panel.Find("#review-ai-run").HasAttribute("disabled"));
        Assert.Equal(T(_ui, "ReviewAi_Analyse"), panel.Find("#review-ai-run").TextContent.Trim());
    }

    [Fact]
    public void Analysing_shows_the_waiting_text_then_the_result_and_the_button_goes_away()
    {
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        var (panel, server) = Render(request => request.Method == HttpMethod.Post ? gate.Task : Task.FromResult(Json(State(null))));
        panel.WaitForAssertion(() => Assert.False(panel.Find("#review-ai-run").HasAttribute("disabled")), Wait);

        panel.Find("#review-ai-run").Click();

        panel.WaitForAssertion(() => Assert.Equal(T(_ui, "ReviewAi_Analysing"), panel.Find("#review-ai-run").TextContent.Trim()), Wait);
        Assert.True(panel.Find("#review-ai-run").HasAttribute("disabled"));
        Assert.Equal(T(_ui, "ReviewAi_Analysing"), panel.Find("#review-ai-status").TextContent.Trim());

        gate.SetResult(Json(State(Analysis())));

        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-result")), Wait);
        Assert.Empty(panel.FindAll("#review-ai-run"));
        Assert.Equal(1, server.Posts);
    }

    [Fact]
    public void After_a_while_a_calm_line_replaces_the_waiting_text()
    {
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        var (panel, _) = Render(request => request.Method == HttpMethod.Post ? gate.Task : Task.FromResult(Json(State(null))), slow: TimeSpan.FromMilliseconds(50));
        panel.WaitForAssertion(() => Assert.False(panel.Find("#review-ai-run").HasAttribute("disabled")), Wait);

        panel.Find("#review-ai-run").Click();

        panel.WaitForAssertion(() => Assert.Equal(T(_ui, "ReviewAi_SlowLine"), panel.Find("#review-ai-status").TextContent.Trim()), Wait);
        gate.SetResult(Json(State(Analysis())));
        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-result")), Wait);
    }

    [Fact]
    public void A_server_that_never_answers_is_given_up_on_and_the_button_comes_back()
    {
        var (panel, _) = Render(
            request => request.Method == HttpMethod.Post ? new TaskCompletionSource<HttpResponseMessage>().Task : Task.FromResult(Json(State(null))),
            slow: TimeSpan.FromMilliseconds(20), stop: TimeSpan.FromMilliseconds(150));
        panel.WaitForAssertion(() => Assert.False(panel.Find("#review-ai-run").HasAttribute("disabled")), Wait);

        panel.Find("#review-ai-run").Click();

        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-error")), Wait);
        Assert.Equal(T(_ui, "ReviewAi_SlowLine"), panel.Find("#review-ai-error").TextContent.Trim());
        Assert.False(panel.Find("#review-ai-run").HasAttribute("disabled"));
    }

    [Fact]
    public void Reanalyse_is_offered_only_when_the_server_says_so()
    {
        var (without, _) = Render(_ => Task.FromResult(Json(State(Analysis(), canReanalyse: false))));
        without.WaitForAssertion(() => Assert.NotEmpty(without.FindAll("#review-ai-result")), Wait);
        Assert.Empty(without.FindAll("#review-ai-run"));
        Assert.Empty(without.FindAll("#review-ai-new"));

        using var second = new BunitContext();
        second.JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        second.Services.AddMudServices();
        second.Services.AddLocalization();
        var server = new Scripted(_ => Task.FromResult(Json(State(Analysis(), canReanalyse: true, newReviews: 2, changed: 1))));
        second.Services.AddSingleton(sp => new ReviewsApi(
            new HttpClient(server) { BaseAddress = new Uri("http://localhost/") }, sp.GetRequiredService<IStringLocalizer<UiText>>()));
        var with = second.Render<ReviewAnalysisPanel>(p => p.Add(c => c.ParkingId, ParkingId));

        with.WaitForAssertion(() => Assert.NotEmpty(with.FindAll("#review-ai-run")), Wait);
        Assert.Equal(T(second, "ReviewAi_Reanalyse"), with.Find("#review-ai-run").TextContent.Trim());
        Assert.NotEmpty(with.FindAll("#review-ai-new"));
        Assert.NotEmpty(with.FindAll("#review-ai-changed"));
    }

    [Fact]
    public void A_failed_reanalysis_that_replaced_an_ai_analysis_says_so()
    {
        var (panel, _) = Render(_ => Task.FromResult(Json(State(Analysis("rules", "ai_failed", summary: false), replaced: true))));

        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-replaced")), Wait);
        Assert.Equal(T(_ui, "ReviewAi_NoteReplaced"), panel.Find("#review-ai-replaced").TextContent.Trim());
    }

    [Fact]
    public void A_409_during_the_run_is_a_calm_line_and_the_button_stays()
    {
        var (panel, _) = Render(request => Task.FromResult(request.Method == HttpMethod.Post
            ? Problem(HttpStatusCode.Conflict, ReviewAnalysisRules.AnalysisRunning)
            : Json(State(null))));
        panel.WaitForAssertion(() => Assert.False(panel.Find("#review-ai-run").HasAttribute("disabled")), Wait);

        panel.Find("#review-ai-run").Click();

        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-error")), Wait);
        Assert.Equal(T(_ui, "Feedback_Error_analysis_running"), panel.Find("#review-ai-error").TextContent.Trim());
        Assert.False(panel.Find("#review-ai-run").HasAttribute("disabled"));
    }

    [Fact]
    public void A_404_on_load_is_a_calm_line_not_an_exception()
    {
        var (panel, _) = Render(_ => Task.FromResult(Problem(HttpStatusCode.NotFound, "not_found")));

        panel.WaitForAssertion(() => Assert.NotEmpty(panel.FindAll("#review-ai-load-error")), Wait);
        Assert.Empty(panel.FindAll("#review-ai-result"));
        Assert.Empty(panel.FindAll("#review-ai-run"));
    }

    [Fact]
    public void An_unreachable_server_is_a_calm_line_on_load()
    {
        var (panel, _) = Render(_ => throw new HttpRequestException("down"));

        panel.WaitForAssertion(() => Assert.Equal(T(_ui, "Common_Unreachable"), panel.Find("#review-ai-load-error").TextContent.Trim()), Wait);
    }
}
