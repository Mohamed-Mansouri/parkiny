extern alias client;

using Bunit;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using ReviewForm = client::Parkiny.Client.Modules.Reviews.Components.ReviewForm;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// The review form (006 T021, FR-001–FR-004, FR-010): stars required, the comment counter, send and save, the server's refusals
/// shown with their own text, cancel, French and English.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReviewFormTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public ReviewFormTests(SqlServerFixture sql)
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

    private async Task<(FeedbackActors Actors, IReadOnlyDictionary<BookingStatus, Parkiny.Api.Modules.Bookings.Data.Booking> Bookings)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        SetUp(_ui, _api, actors.Driver.Id);
        return (actors, bookings);
    }

    private async Task<int> CountAsync()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        return await db.Reviews.CountAsync();
    }

    [Fact]
    public async Task Without_stars_the_form_refuses_and_sends_nothing()
    {
        var (_, bookings) = await ArrangeAsync();
        var page = _ui.Render<ReviewForm>(p => p.Add(x => x.BookingId, bookings[BookingStatus.Ended].Id));

        await page.Find("#review-form").SubmitAsync();

        Assert.Equal(T(_ui, "Feedback_Error_stars_range"), page.Find("#review-stars-error").TextContent.Trim());
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task The_counter_follows_the_comment_and_stops_at_500()
    {
        await ArrangeAsync();
        var page = _ui.Render<ReviewForm>(p => p.Add(x => x.BookingId, Guid.NewGuid()));

        page.Find("#review-comment").Input("Très bien");

        Assert.Equal("500", page.Find("#review-comment").GetAttribute("maxlength"));
        Assert.Equal(string.Format(T(_ui, "Reviews_CommentHint"), 9, 500), page.Find("#review-count").TextContent.Trim());
    }

    [Fact]
    public async Task Sending_stores_the_review_and_reports_it()
    {
        var (_, bookings) = await ArrangeAsync();
        MyReviewDto? saved = null;
        var page = _ui.Render<ReviewForm>(p => p
            .Add(x => x.BookingId, bookings[BookingStatus.Ended].Id)
            .Add(x => x.OnSaved, (MyReviewDto r) => saved = r));

        page.Find("[data-star='4']").Click();
        page.Find("#review-comment").Input("  Facile d'accès  ");
        await page.Find("#review-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.NotNull(saved), Wait);
        Assert.Equal((4, "Facile d'accès"), (saved!.Stars, saved.Comment));
        Assert.Equal(1, await CountAsync());
        Assert.Equal(T(_ui, "Reviews_Send"), page.Find("#review-submit").TextContent.Trim());
    }

    [Fact]
    public async Task Editing_starts_from_the_review_and_saves_it()
    {
        var (_, bookings) = await ArrangeAsync();
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 2, "Moyen");
        var dto = new MyReviewDto(review.Id, review.ParkingId, "Parking Lac 1", 2, "Moyen", review.BookingStartUtc, review.BookingEndUtc, review.CreatedAt, false, false, null, null);
        MyReviewDto? saved = null;
        var page = _ui.Render<ReviewForm>(p => p.Add(x => x.Review, dto).Add(x => x.OnSaved, (MyReviewDto r) => saved = r));

        Assert.Equal("Moyen", page.Find("#review-comment").GetAttribute("value") ?? page.Find("#review-comment").TextContent);
        Assert.Equal(T(_ui, "Reviews_Save"), page.Find("#review-submit").TextContent.Trim());
        page.Find("[data-star='5']").Click();
        await page.Find("#review-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.NotNull(saved), Wait);
        Assert.True(saved!.Edited);
        Assert.Equal(5, saved.Stars);
    }

    [Fact]
    public async Task A_booking_that_is_not_ended_shows_the_not_reviewable_message_and_can_be_retried()
    {
        var (_, bookings) = await ArrangeAsync();
        var page = _ui.Render<ReviewForm>(p => p.Add(x => x.BookingId, bookings[BookingStatus.Upcoming].Id));

        page.Find("[data-star='3']").Click();
        await page.Find("#review-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Feedback_Error_not_reviewable"), page.Find("#review-error").TextContent.Trim()), Wait);
        Assert.False(page.Find("#review-submit").HasAttribute("disabled"));
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task A_booking_already_reviewed_shows_that_message()
    {
        var (_, bookings) = await ArrangeAsync();
        await _api.SeedReviewAsync(bookings[BookingStatus.Ended]);
        var page = _ui.Render<ReviewForm>(p => p.Add(x => x.BookingId, bookings[BookingStatus.Ended].Id));

        page.Find("[data-star='5']").Click();
        await page.Find("#review-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Feedback_Error_already_reviewed"), page.Find("#review-error").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task Cancel_calls_back_and_stores_nothing()
    {
        var (_, bookings) = await ArrangeAsync();
        var cancelled = false;
        var page = _ui.Render<ReviewForm>(p => p
            .Add(x => x.BookingId, bookings[BookingStatus.Ended].Id)
            .Add(x => x.OnCancel, () => cancelled = true));

        page.Find("#review-cancel").Click();

        Assert.True(cancelled);
        Assert.Equal(0, await CountAsync());
    }

    [Theory]
    [InlineData("fr-FR", "Envoyer mon avis", "Annuler")]
    [InlineData("en", "Send my review", "Cancel")]
    public async Task The_form_is_in_French_and_English(string culture, string send, string cancel)
    {
        await InCultureAsync(culture, async () =>
        {
            await ArrangeAsync();

            var page = _ui.Render<ReviewForm>(p => p.Add(x => x.BookingId, Guid.NewGuid()));

            Assert.Equal(send, page.Find("#review-submit").TextContent.Trim());
            Assert.Equal(cancel, page.Find("#review-cancel").TextContent.Trim());
        });
    }
}
