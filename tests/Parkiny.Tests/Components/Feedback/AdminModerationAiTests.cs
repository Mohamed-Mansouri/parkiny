extern alias client;

using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor;
using MudBlazor.Services;
using Parkiny.Shared.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using AdminModeration = client::Parkiny.Client.Modules.Reviews.Pages.AdminModeration;
using ReviewsApi = client::Parkiny.Client.Modules.Reviews.ReviewsApi;
using UiText = client::Parkiny.Client.Resources.UiText;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// 009 T016 (US3): the Administrator's moderation list with the « Signalé par l'IA » badge and reason in the page language, the
/// « Signalés par l'IA » filter, the calm line when a parking has no AI analysis, and no badge without a flag. The server is scripted.
/// </summary>
public sealed class AdminModerationAiTests : IAsyncDisposable
{
    private static readonly Guid Parking = Guid.Parse("00000000-0000-4000-8000-0000000000b1");
    private readonly BunitContext _ui = new();

    public ValueTask DisposeAsync() => _ui.DisposeAsync();

    private sealed class Scripted(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.PathAndQuery);
            return Task.FromResult(answer(request));
        }
    }

    private static AdminReviewDto Review(string id, string comment, ReviewAiFlagDto? flag = null, bool analysed = true, bool hidden = false) => new(
        Guid.Parse(id), Parking, "Parking Lac 1", "Sami", 1, comment, DateTimeOffset.Parse("2026-12-10T10:00:00Z"), hidden, null, flag, analysed);

    private static readonly ReviewAiFlagDto Insult = new("insulting", "Insulte l'équipe.", "Insults the staff.");

    private Scripted Render(out IRenderedComponent<AdminModeration> page, params AdminReviewDto[] all)
    {
        var server = new Scripted(request => request.RequestUri!.Query.Contains("aiFlagged=true")
            ? JsonResponse(all.Where(r => r.AiFlag is not null).ToList())
            : JsonResponse(all.ToList()));
        _ui.JSInterop.Mode = JSRuntimeMode.Loose;
        _ui.Services.AddMudServices();
        _ui.Services.AddLocalization();
        _ui.Services.AddSingleton(sp => new ReviewsApi(
            new HttpClient(server) { BaseAddress = new Uri("http://localhost/") }, sp.GetRequiredService<IStringLocalizer<UiText>>()));
        _ui.Render<MudPopoverProvider>();
        _ui.Render<MudDialogProvider>();
        page = _ui.Render<AdminModeration>();
        return server;
    }

    private static HttpResponseMessage JsonResponse(List<AdminReviewDto> body) => new(System.Net.HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    [Fact]
    public async Task A_flagged_review_shows_the_badge_and_the_reason_in_the_page_language()
    {
        await InCultureAsync("fr", () =>
        {
            Render(out var page, Review("00000000-0000-4000-8000-000000000001", "Idiots", Insult), Review("00000000-0000-4000-8000-000000000002", "Correct"));

            page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".review-card").Count), Wait);
            var flagged = page.Find(".review-card[data-review='00000000-0000-4000-8000-000000000001']");
            Assert.Equal(T(_ui, "ReviewAi_AdminBadge"), flagged.QuerySelector(".review-ai-flag")!.TextContent.Trim());
            Assert.Contains("Insulte l'équipe.", flagged.QuerySelector(".review-ai-flag-reason")!.TextContent);
            Assert.DoesNotContain("Insults the staff.", flagged.TextContent);
            Assert.Contains(T(_ui, "ReviewAi_Flag_Insulting"), flagged.QuerySelector(".review-ai-flag-reason")!.TextContent);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void In_English_the_reason_is_the_English_text()
    {
        InCultureAsync("en", () =>
        {
            Render(out var page, Review("00000000-0000-4000-8000-000000000001", "Idiots", Insult));

            page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".review-ai-flag-reason")), Wait);
            Assert.Contains("Insults the staff.", page.Find(".review-ai-flag-reason").TextContent);
            Assert.DoesNotContain("Insulte l'équipe.", page.Markup);
            Assert.Equal(T(_ui, "ReviewAi_AdminBadge"), page.Find(".review-ai-flag").TextContent.Trim());
            return Task.CompletedTask;
        }).GetAwaiter().GetResult();
    }

    [Fact]
    public void A_review_without_a_flag_has_no_badge_and_no_reason()
    {
        Render(out var page, Review("00000000-0000-4000-8000-000000000002", "Correct"));

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card")), Wait);
        Assert.Empty(page.FindAll(".review-ai-flag"));
        Assert.Empty(page.FindAll(".review-ai-flag-reason"));
    }

    [Fact]
    public void The_filter_asks_the_server_for_flagged_reviews_only()
    {
        var server = Render(out var page, Review("00000000-0000-4000-8000-000000000001", "Idiots", Insult), Review("00000000-0000-4000-8000-000000000002", "Correct"));
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".review-card").Count), Wait);

        page.Find("#moderation-ai-filter").Change(true);

        page.WaitForAssertion(() => Assert.Equal("00000000-0000-4000-8000-000000000001", Assert.Single(page.FindAll(".review-card")).GetAttribute("data-review")), Wait);
        Assert.Contains(server.Urls, u => u.Contains("aiFlagged=true"));
    }

    [Fact]
    public async Task A_parking_without_ai_analysis_gets_the_calm_line_and_none_when_all_are_analysed()
    {
        Render(out var without, Review("00000000-0000-4000-8000-000000000002", "Correct", analysed: false));
        without.WaitForAssertion(() => Assert.NotEmpty(without.FindAll("#moderation-ai-none")), Wait);
        Assert.Equal(T(_ui, "ReviewAi_AdminNoAnalysis"), without.Find("#moderation-ai-none").TextContent.Trim());

        await using var other = new BunitContext();
        other.JSInterop.Mode = JSRuntimeMode.Loose;
        other.Services.AddMudServices();
        other.Services.AddLocalization();
        var server = new Scripted(_ => JsonResponse([Review("00000000-0000-4000-8000-000000000003", "Correct")]));
        other.Services.AddSingleton(sp => new ReviewsApi(
            new HttpClient(server) { BaseAddress = new Uri("http://localhost/") }, sp.GetRequiredService<IStringLocalizer<UiText>>()));
        other.Render<MudPopoverProvider>();
        other.Render<MudDialogProvider>();
        var analysed = other.Render<AdminModeration>();

        analysed.WaitForAssertion(() => Assert.Single(analysed.FindAll(".review-card")), Wait);
        Assert.Empty(analysed.FindAll("#moderation-ai-none"));
    }

    [Fact]
    public void The_hide_button_is_unchanged_on_a_flagged_review()
    {
        Render(out var page, Review("00000000-0000-4000-8000-000000000001", "Idiots", Insult));

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".hide-review")), Wait);
        Assert.Empty(page.FindAll(".restore-review"));
    }
}
