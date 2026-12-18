extern alias client;

using System.Globalization;
using Bunit;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using ReviewsSection = client::Parkiny.Client.Modules.Reviews.Components.ReviewsSection;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// The reviews of a parking on its booking page (006 T021, US2): « Pas encore d'avis », the summary and the star filter (the totals
/// stay those of the parking), newest first, « Voir plus » by 20, the loading and error states, French and English.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReviewsSectionTests : IAsyncDisposable
{
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public ReviewsSectionTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public async ValueTask DisposeAsync()
    {
        await _ui.DisposeAsync();
        await _api.DisposeAsync();
    }

    private async Task<TestParking> ArrangeAsync(HttpClient? reviewsHttp = null, ParkingStatus status = ParkingStatus.Published)
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), status);
        SetUp(_ui, _api, await _api.SeedUserAsync([Parkiny.Shared.Core.Role.Driver]), reviewsHttp);
        return parking;
    }

    private IRenderedComponent<ReviewsSection> Render(Guid parkingId) => _ui.Render<ReviewsSection>(p => p.Add(x => x.ParkingId, parkingId));

    [Fact]
    public async Task A_parking_without_review_says_so_and_has_no_summary_or_filter()
    {
        var parking = await ArrangeAsync();

        var page = Render(parking.Id);

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Reviews_None"), page.Find("#reviews-none").TextContent.Trim()), Wait);
        Assert.Empty(page.FindAll("#reviews-summary"));
        Assert.Empty(page.FindAll(".reviews-filter"));
        Assert.Empty(page.FindAll(".review-card"));
    }

    [Fact]
    public async Task The_summary_and_the_filter_show_the_totals_and_keep_them_when_filtering()
    {
        var parking = await ArrangeAsync();
        var five = await _api.SeedReviewForParkingAsync(parking.Id, 5, "Excellent", createdAt: BookingTestData.Now.AddDays(-2));
        await _api.SeedReviewForParkingAsync(parking.Id, 4, null, createdAt: BookingTestData.Now.AddDays(-1));
        await _api.SeedReviewForParkingAsync(parking.Id, 4, "Bien", createdAt: BookingTestData.Now);
        var summary = string.Format(CultureInfo.CurrentCulture, T(_ui, "Reviews_Summary"), Avg(4.3), 3);

        var page = Render(parking.Id);

        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll(".review-card").Count), Wait);
        Assert.Equal(summary, page.Find("#reviews-summary strong").TextContent.Trim());
        Assert.Contains("(1)", page.Find("#filter-5").TextContent); // one 5-star review
        Assert.Contains("(2)", page.Find("#filter-4").TextContent);
        Assert.Equal("true", page.Find("#filter-all").GetAttribute("aria-pressed"));

        page.Find("#filter-5").Click();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card")), Wait);
        Assert.Equal(five.Id.ToString(), page.Find(".review-card").GetAttribute("data-review"));
        Assert.Equal(summary, page.Find("#reviews-summary strong").TextContent.Trim()); // the totals are the parking's
        Assert.Equal("true", page.Find("#filter-5").GetAttribute("aria-pressed"));
        Assert.Equal("false", page.Find("#filter-all").GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task Reviews_come_newest_first_with_the_edited_mark_the_reply_and_an_anonymous_name()
    {
        var parking = await ArrangeAsync();
        var older = await _api.SeedReviewForParkingAsync(parking.Id, 3, "Moyen", createdAt: BookingTestData.Now.AddDays(-3));
        var newer = await _api.SeedReviewForParkingAsync(parking.Id, 5, "Parfait", createdAt: BookingTestData.Now.AddDays(-1));
        await using (var db = _api.Sql.CreateFeedbackDbContext())
        {
            db.ReviewReplies.Add(new Parkiny.Api.Modules.Reviews.Data.ReviewReply
            {
                Id = Guid.NewGuid(), ReviewId = newer.Id, OwnerId = parking.OwnerId, Text = "Merci de votre visite", CreatedAt = BookingTestData.Now,
            });
            db.Reviews.Update(older);
            older.EditedAt = BookingTestData.Now;
            await db.SaveChangesAsync();
        }

        var page = Render(parking.Id);

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".review-card").Count), Wait);
        Assert.Equal([newer.Id.ToString(), older.Id.ToString()], page.FindAll(".review-card").Select(c => c.GetAttribute("data-review")!));
        var cards = page.FindAll(".review-card");
        Assert.Equal(T(_ui, "Reviews_Anonymous"), cards[0].QuerySelector(".review-author")!.TextContent.Trim());
        Assert.Contains("Parfait", cards[0].TextContent);
        Assert.Contains("Merci de votre visite", cards[0].QuerySelector(".reply")!.TextContent);
        Assert.Null(cards[0].QuerySelector(".review-edited"));
        Assert.Contains(T(_ui, "Reviews_Edited"), cards[1].QuerySelector(".review-edited")!.TextContent);
        Assert.Empty(cards[1].QuerySelectorAll(".reply"));
    }

    [Fact]
    public async Task Twenty_reviews_come_first_and_voir_plus_adds_the_rest()
    {
        var parking = await ArrangeAsync();
        for (var i = 0; i < 25; i++)
        {
            await _api.SeedReviewForParkingAsync(parking.Id, (i % 5) + 1, $"Avis {i}", createdAt: BookingTestData.Now.AddMinutes(-i));
        }

        var page = Render(parking.Id);

        page.WaitForAssertion(() => Assert.Equal(20, page.FindAll(".review-card").Count), Wait);
        Assert.Equal(T(_ui, "Reviews_Load_More"), page.Find("#reviews-more").TextContent.Trim());

        page.Find("#reviews-more").Click();

        page.WaitForAssertion(() => Assert.Equal(25, page.FindAll(".review-card").Count), Wait);
        Assert.Empty(page.FindAll("#reviews-more"));
    }

    [Fact]
    public async Task While_the_server_has_not_answered_the_section_says_loading()
    {
        var parking = await ArrangeAsync(Hanging());

        var page = Render(parking.Id);

        Assert.Equal(T(_ui, "Common_Loading"), page.Find("#reviews-loading").TextContent.Trim());
        Assert.Empty(page.FindAll(".review-card"));
    }

    [Fact]
    public async Task When_the_server_cannot_be_reached_the_section_shows_a_message()
    {
        var parking = await ArrangeAsync(Failing());

        var page = Render(parking.Id);

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Common_Unreachable"), page.Find("#reviews-error").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task A_parking_that_is_not_published_shows_the_not_found_message()
    {
        var parking = await ArrangeAsync(status: ParkingStatus.Draft);

        var page = Render(parking.Id);

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Feedback_Error_not_found"), page.Find("#reviews-error").TextContent.Trim()), Wait);
    }

    [Theory]
    [InlineData("fr-FR", "Avis", "Pas encore d'avis")]
    [InlineData("en", "Reviews", "No reviews yet")]
    public async Task The_section_is_in_French_and_English(string culture, string heading, string none)
    {
        await InCultureAsync(culture, async () =>
        {
            var parking = await ArrangeAsync();

            var page = Render(parking.Id);

            page.WaitForAssertion(() => Assert.Equal(none, page.Find("#reviews-none").TextContent.Trim()), Wait);
            Assert.Equal(heading, page.Find("#reviews-heading").TextContent.Trim());
        });
    }
}
