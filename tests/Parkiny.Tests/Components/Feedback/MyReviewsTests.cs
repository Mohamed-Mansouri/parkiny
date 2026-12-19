extern alias client;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using MyReviews = client::Parkiny.Client.Modules.Reviews.Pages.MyReviews;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// « Mes avis » (006 T021, FR-009–FR-011): the empty state, the cards, edit, delete with its confirmation, a hidden review that can
/// only be deleted, the link from « Mes réservations », the error and loading states, French and English.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class MyReviewsTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();
    private Bunit.IRenderedComponent<MudBlazor.MudDialogProvider> _dialogs = null!;

    public MyReviewsTests(SqlServerFixture sql)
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

    private async Task<(FeedbackActors Actors, IReadOnlyDictionary<BookingStatus, Parkiny.Api.Modules.Bookings.Data.Booking> Bookings)> ArrangeAsync(HttpClient? reviewsHttp = null)
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        _dialogs = SetUp(_ui, _api, actors.Driver.Id, reviewsHttp);
        return (actors, bookings);
    }

    [Fact]
    public async Task The_reviews_are_cards_by_default_and_a_grid_when_chosen_with_the_edit_form_under_the_row()
    {
        var (_, bookings) = await ArrangeAsync();
        await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 4, "Très bien");
        _ui.JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        var cards = _ui.Render<MyReviews>();
        cards.WaitForAssertion(() => Assert.Single(cards.FindAll(".review-card")), Wait);
        Assert.Empty(cards.FindAll(".reviews-grid"));
        Assert.Equal("true", cards.Find(".view-cards").GetAttribute("aria-pressed"));

        _ui.JSInterop.Setup<string?>("localStorage.getItem", "parkiny.view.reviews-mine").SetResult("grid");
        var page = _ui.Render<MyReviews>();

        page.WaitForAssertion(() => Assert.NotNull(page.Find(".reviews-grid")), Wait);
        Assert.Empty(page.FindAll(".review-card"));
        Assert.Equal(
            [T(_ui, "Grid_Parking"), T(_ui, "Grid_When"), T(_ui, "Grid_Rating"), T(_ui, "Grid_Comment"), T(_ui, "Grid_Actions")],
            page.FindAll(".reviews-grid thead th").Select(h => h.TextContent.Trim()));
        Assert.Contains("Très bien", page.Find(".reviews-grid tbody").TextContent);

        page.Find(".reviews-grid .edit-review").Click();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".reviews-grid tr.grid-form")), Wait);
    }

    [Fact]
    public async Task Without_review_the_page_explains_how_to_leave_one()
    {
        await ArrangeAsync();

        var page = _ui.Render<MyReviews>();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Reviews_MineEmpty"), page.Find("#my-reviews-empty p").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task Each_card_shows_the_parking_the_stars_the_comment_the_reply_and_the_edited_mark()
    {
        var (actors, bookings) = await ArrangeAsync();
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 4, "Très bien");
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ReviewReplies.Add(new ReviewReply { Id = Guid.NewGuid(), ReviewId = review.Id, OwnerId = actors.Owner, Text = "À bientôt", CreatedAt = BookingTestData.Now });
            db.Reviews.Update(review);
            review.EditedAt = BookingTestData.Now;
            await db.SaveChangesAsync();
        }

        var page = _ui.Render<MyReviews>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card")), Wait);
        var card = page.Find(".review-card");
        Assert.Contains("Parking Lac 1", card.TextContent);
        Assert.Contains("Très bien", card.TextContent);
        Assert.Contains("À bientôt", card.QuerySelector(".reply")!.TextContent);
        Assert.Contains(T(_ui, "Reviews_Edited"), card.QuerySelector(".review-edited")!.TextContent);
        Assert.Equal(string.Format(T(_ui, "Reviews_StarLabel"), "4"), card.QuerySelector(".stars")!.GetAttribute("aria-label"));
    }

    [Fact]
    public async Task Editing_a_review_saves_it_and_shows_the_confirmation()
    {
        var (_, bookings) = await ArrangeAsync();
        await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 2, "Moyen");
        var page = _ui.Render<MyReviews>();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card")), Wait);

        page.Find(".edit-review").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#review-form")), Wait);
        page.Find("[data-star='5']").Click();
        page.Find("#review-comment").Input("Finalement très bien");
        await page.Find("#review-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Reviews_Saved"), page.Find("#reviews-saved").TextContent.Trim()), Wait);
        page.WaitForAssertion(() =>
        {
            Assert.Empty(page.FindAll("#review-form"));
            Assert.Contains("Finalement très bien", page.Find(".review-card").TextContent);
            Assert.Contains(T(_ui, "Reviews_Edited"), page.Find(".review-card").TextContent);
        }, Wait);
    }

    [Fact]
    public async Task Deleting_asks_first_and_cancelling_keeps_the_review()
    {
        var (_, bookings) = await ArrangeAsync();
        await _api.SeedReviewAsync(bookings[BookingStatus.Ended]);
        var page = _ui.Render<MyReviews>();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card")), Wait);

        page.Find(".delete-review").Click();

        _dialogs!.WaitForAssertion(() => Assert.NotEmpty(_dialogs.FindAll(".confirm-dialog")), Wait);
        Assert.Equal("Parking Lac 1", _dialogs.Find(".mud-dialog strong").TextContent.Trim());
        _dialogs.FindAll("button").First(b => b.TextContent.Trim() == T(_ui, "Common_Cancel")).Click();
        _dialogs.WaitForAssertion(() => Assert.Empty(_dialogs.FindAll(".confirm-dialog")), Wait);
        Assert.Single(page.FindAll(".review-card"));
    }

    [Fact]
    public async Task Confirming_the_deletion_removes_the_card_and_frees_the_booking()
    {
        var (_, bookings) = await ArrangeAsync();
        await _api.SeedReviewAsync(bookings[BookingStatus.Ended]);
        var page = _ui.Render<MyReviews>();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card")), Wait);

        page.Find(".delete-review").Click();
        _dialogs!.WaitForAssertion(() => Assert.NotEmpty(_dialogs.FindAll(".confirm-dialog")), Wait);
        _dialogs.FindAll("button").First(b => b.TextContent.Trim() == T(_ui, "Reviews_Delete")).Click();

        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".review-card")), Wait);
        await using var db = _sql.CreateFeedbackDbContext();
        Assert.Empty(db.Reviews);
    }

    [Fact]
    public async Task A_hidden_review_shows_its_reason_and_can_only_be_deleted()
    {
        var (_, bookings) = await ArrangeAsync();
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 1, "Nul", hidden: true);
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            db.ReviewModerations.Add(new ReviewModeration
            {
                Id = Guid.NewGuid(), ReviewId = review.Id, Action = ModerationAction.Hidden, Reason = "Propos injurieux", AdminId = Guid.NewGuid(), At = BookingTestData.Now,
            });
            await db.SaveChangesAsync();
        }

        var page = _ui.Render<MyReviews>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card.hidden-review")), Wait);
        Assert.Contains(T(_ui, "Reviews_HiddenNotice"), page.Find(".review-hidden").TextContent);
        Assert.Contains("Propos injurieux", page.Find(".review-hidden").TextContent);
        Assert.Empty(page.FindAll(".edit-review"));
        Assert.Single(page.FindAll(".delete-review"));
    }

    [Fact]
    public async Task The_link_from_mes_reservations_opens_the_form_of_that_review()
    {
        var (_, bookings) = await ArrangeAsync();
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 3, "Correct");
        _ui.Services.GetRequiredService<NavigationManager>().NavigateTo($"/mes-avis?edit={review.Id}");

        var page = _ui.Render<MyReviews>();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#review-form")), Wait);
    }

    [Fact]
    public async Task While_loading_the_page_says_so_and_when_unreachable_it_shows_a_message()
    {
        await ArrangeAsync(Hanging());
        var loading = _ui.Render<MyReviews>();
        Assert.Equal(T(_ui, "Common_Loading"), loading.Find("#my-reviews-loading").TextContent.Trim());

        await using var other = new BunitContext();
        SetUp(other, _api, Guid.NewGuid(), Failing());
        var failed = other.Render<MyReviews>();
        failed.WaitForAssertion(() => Assert.Equal(T(other, "Common_Unreachable"), failed.Find("#my-reviews-error").TextContent.Trim()), Wait);
    }

    [Theory]
    [InlineData("fr-FR", "Mes avis")]
    [InlineData("en", "My reviews")]
    public async Task The_page_is_in_French_and_English(string culture, string heading)
    {
        await InCultureAsync(culture, async () =>
        {
            await ArrangeAsync();

            var page = _ui.Render<MyReviews>();

            Assert.Equal(heading, page.Find("h1").TextContent.Trim());
        });
    }
}
