extern alias client;

using Bunit;
using Microsoft.EntityFrameworkCore;
using MudBlazor;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using AdminModeration = client::Parkiny.Client.Modules.Reviews.Pages.AdminModeration;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// « Modération des avis » (006 T041, FR-017–FR-019): the list and its visibility filter, the hide dialog that needs a reason of 5 to
/// 300 characters, hide and restore, the history oldest first, and the loading, empty and error states.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminModerationTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();
    private IRenderedComponent<MudDialogProvider> _dialogs = null!;

    public AdminModerationTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    private async Task<(FeedbackActors Actors, Parkiny.Api.Modules.Reviews.Data.Review Visible, Parkiny.Api.Modules.Reviews.Data.Review Hidden)> ArrangeAsync(HttpClient? http = null)
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        var visible = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 5, "Super", createdAt: BookingTestData.Now);
        var hidden = await _api.SeedReviewAsync(bookings[BookingStatus.Upcoming], 1, "Nul", hidden: true, createdAt: BookingTestData.Now.AddMinutes(-5), authorId: actors.OtherDriver.Id);
        _dialogs = SetUp(_ui, _api, actors.Admin, http);
        return (actors, visible, hidden);
    }

    private async Task<List<Parkiny.Api.Modules.Reviews.Data.ReviewModeration>> HistoryAsync()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        return await db.ReviewModerations.AsNoTracking().OrderBy(m => m.At).ToListAsync();
    }

    [Fact]
    public async Task The_list_shows_each_review_with_the_right_button_and_the_filter_narrows_it()
    {
        var (_, visible, hidden) = await ArrangeAsync();

        var page = _ui.Render<AdminModeration>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".review-card").Count), Wait);
        Assert.Equal([visible.Id.ToString(), hidden.Id.ToString()], page.FindAll(".review-card").Select(c => c.GetAttribute("data-review")));
        Assert.Single(page.FindAll(".hide-review"));
        Assert.Single(page.FindAll(".restore-review"));
        Assert.Single(page.FindAll(".review-card.hidden-review"));

        page.Find("#moderation-filter").Change("true");
        page.WaitForAssertion(() => Assert.Equal(hidden.Id.ToString(), Assert.Single(page.FindAll(".review-card")).GetAttribute("data-review")), Wait);
        page.Find("#moderation-filter").Change("false");
        page.WaitForAssertion(() => Assert.Equal(visible.Id.ToString(), Assert.Single(page.FindAll(".review-card")).GetAttribute("data-review")), Wait);
    }

    [Fact]
    public async Task The_hide_dialog_needs_a_reason_and_cancel_hides_nothing()
    {
        await ArrangeAsync();
        var page = _ui.Render<AdminModeration>();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".hide-review")), Wait);

        page.Find(".hide-review").Click();
        _dialogs.WaitForAssertion(() => Assert.NotEmpty(_dialogs.FindAll("#hide-reason")), Wait);
        _dialogs.Find("#hide-reason").Input("nope");
        _dialogs.Find("#hide-confirm").Click();

        Assert.Equal(T(_ui, "Feedback_Error_reason_length"), _dialogs.Find("#hide-reason-error").TextContent.Trim());
        Assert.Empty(await HistoryAsync());
        _dialogs.Find("#hide-cancel").Click();
        _dialogs.WaitForAssertion(() => Assert.Empty(_dialogs.FindAll("#hide-reason")), Wait);
        Assert.Empty(await HistoryAsync());
        Assert.Single(page.FindAll(".hide-review"));
    }

    [Fact]
    public async Task Hiding_with_a_reason_hides_the_review_and_records_it()
    {
        var (actors, visible, _) = await ArrangeAsync();
        var page = _ui.Render<AdminModeration>();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".hide-review")), Wait);

        page.Find(".hide-review").Click();
        _dialogs.WaitForAssertion(() => Assert.NotEmpty(_dialogs.FindAll("#hide-reason")), Wait);
        _dialogs.Find("#hide-reason").Input("  Propos injurieux  ");
        _dialogs.Find("#hide-confirm").Click();

        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".hide-review")), Wait);
        Assert.Equal(2, page.FindAll(".restore-review").Count);
        var entry = Assert.Single(await HistoryAsync());
        Assert.Equal((visible.Id, ModerationAction.Hidden, "Propos injurieux", actors.Admin), (entry.ReviewId, entry.Action, entry.Reason, entry.AdminId));
    }

    [Fact]
    public async Task Restoring_brings_the_review_back_and_the_history_lists_both_actions_oldest_first()
    {
        var (_, _, hidden) = await ArrangeAsync();
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ReviewModerations.Add(new Parkiny.Api.Modules.Reviews.Data.ReviewModeration
            {
                Id = Guid.NewGuid(), ReviewId = hidden.Id, Action = ModerationAction.Hidden, Reason = "Propos injurieux", AdminId = Guid.NewGuid(), At = BookingTestData.Now.AddHours(-2),
            });
            await db.SaveChangesAsync();
        }

        var page = _ui.Render<AdminModeration>();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".restore-review")), Wait);
        page.Find(".restore-review").Click();

        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".restore-review")), Wait);
        Assert.Equal(2, page.FindAll(".hide-review").Count);
        page.Find($"[data-review='{hidden.Id}'] .history-review").Click();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("#moderation-history li").Count), Wait);
        Assert.Equal(["Hidden", "Restored"], page.FindAll("#moderation-history li").Select(li => li.GetAttribute("data-action")));
        Assert.Contains("Propos injurieux", page.FindAll("#moderation-history li")[0].TextContent);
    }

    [Fact]
    public async Task A_review_without_history_says_so()
    {
        var (_, visible, _) = await ArrangeAsync();
        var page = _ui.Render<AdminModeration>();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".history-review")), Wait);

        page.Find($"[data-review='{visible.Id}'] .history-review").Click();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Moderation_NoHistory"), page.Find("#history-empty").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task Without_review_the_page_says_so()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        SetUp(_ui, _api, actors.Admin);

        var page = _ui.Render<AdminModeration>();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Moderation_Empty"), page.Find("#moderation-empty").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task The_page_shows_loading_while_waiting_and_an_error_when_unreachable()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        SetUp(_ui, _api, actors.Admin, Hanging());
        var loading = _ui.Render<AdminModeration>();
        Assert.Equal(T(_ui, "Common_Loading"), loading.Find("#moderation-loading").TextContent.Trim());

        await using var other = new BunitContext();
        SetUp(other, _api, actors.Admin, Failing());
        var failed = other.Render<AdminModeration>();

        failed.WaitForAssertion(() => Assert.Equal(T(other, "Common_Unreachable"), failed.Find("#moderation-error").TextContent.Trim()), Wait);
    }
}
