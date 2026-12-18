extern alias client;

using Bunit;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using OwnerFeedback = client::Parkiny.Client.Modules.Reviews.Pages.OwnerFeedback;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// The Owner's « Avis &amp; réclamations » page (006 T026, US3): the selector of active parkings, the reviews with their reply form,
/// posting and editing a reply, an empty text refused, the empty, loading and error states, French and English.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class OwnerFeedbackTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public OwnerFeedbackTests(SqlServerFixture sql)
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

    private async Task<(Guid Owner, TestParking Parking)> ArrangeAsync(HttpClient? reviewsHttp = null)
    {
        await _sql.ResetAsync();
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner, name: "Parking Lac 1");
        SetUp(_ui, _api, owner, reviewsHttp);
        return (owner, parking);
    }

    [Fact]
    public async Task The_selector_lists_the_active_parkings_and_the_reviews_of_the_first_show()
    {
        var (owner, parking) = await ArrangeAsync();
        await _api.SeedBookingParkingAsync(owner, ParkingStatus.Archived, name: "Archivé");
        await _api.SeedReviewForParkingAsync(parking.Id, 5, "Excellent");

        var page = _ui.Render<OwnerFeedback>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card")), Wait);
        Assert.Equal(["Parking Lac 1"], page.FindAll("#owner-parking option").Select(o => o.TextContent.Trim()));
        Assert.Contains("Excellent", page.Find(".review-card").TextContent);
        Assert.Equal(T(_ui, "Owner_Reply"), page.Find(".reply-open").TextContent.Trim());
    }

    [Fact]
    public async Task Choosing_another_parking_loads_its_reviews()
    {
        var (owner, first) = await ArrangeAsync();
        var second = await _api.SeedBookingParkingAsync(owner, name: "Parking Menzah");
        await _api.SeedReviewForParkingAsync(first.Id, 4, "Premier");
        await _api.SeedReviewForParkingAsync(second.Id, 2, "Second");
        var page = _ui.Render<OwnerFeedback>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("#owner-parking option").Count), Wait);

        page.Find("#owner-parking").Change(second.Id.ToString());

        page.WaitForAssertion(() => Assert.Contains("Second", page.Find(".review-card").TextContent), Wait);
        Assert.DoesNotContain("Premier", page.Markup);
    }

    [Fact]
    public async Task Posting_a_reply_shows_it_and_the_button_becomes_edit_then_the_edit_is_marked()
    {
        var (_, parking) = await ArrangeAsync();
        await _api.SeedReviewForParkingAsync(parking.Id, 3, "Moyen");
        var page = _ui.Render<OwnerFeedback>();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card")), Wait);

        page.Find(".reply-open").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#reply-text")), Wait);
        Assert.Equal(T(_ui, "Owner_ReplySend"), page.Find("#reply-submit").TextContent.Trim());
        page.Find("#reply-text").Input("Merci pour votre retour");
        await page.Find(".reply-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Contains("Merci pour votre retour", page.Find(".reply").TextContent), Wait);
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".reply-form")), Wait);
        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Owner_ReplyEdit"), page.Find(".reply-open").TextContent.Trim()), Wait);
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            Assert.Equal("Merci pour votre retour", (await db.ReviewReplies.SingleAsync()).Text);
        }

        page.Find(".reply-open").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#reply-text")), Wait);
        Assert.Equal("Merci pour votre retour", page.Find("#reply-text").GetAttribute("value") ?? page.Find("#reply-text").TextContent);
        Assert.Equal(T(_ui, "Owner_ReplySave"), page.Find("#reply-submit").TextContent.Trim());
        page.Find("#reply-text").Input("Merci, à bientôt");
        await page.Find(".reply-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Contains("Merci, à bientôt", page.Find(".reply").TextContent), Wait);
        page.WaitForAssertion(() => Assert.Contains(T(_ui, "Reviews_Edited"), page.Find(".reply .reply-head").TextContent), Wait);
        await using var check = _sql.CreateFeedbackDbContext();
        Assert.Single(check.ReviewReplies);
    }

    [Fact]
    public async Task An_empty_reply_is_refused_without_a_call_and_cancel_closes_the_form()
    {
        var (_, parking) = await ArrangeAsync();
        await _api.SeedReviewForParkingAsync(parking.Id, 3, "Moyen");
        var page = _ui.Render<OwnerFeedback>();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card")), Wait);

        page.Find(".reply-open").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#reply-text")), Wait);
        page.Find("#reply-text").Input("   ");
        await page.Find(".reply-form").SubmitAsync();

        Assert.Equal(T(_ui, "Feedback_Error_reply_length"), page.Find("#reply-error").TextContent.Trim());
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            Assert.Empty(db.ReviewReplies);
        }

        page.Find("#reply-cancel").Click();
        Assert.Empty(page.FindAll(".reply-form"));
    }

    [Fact]
    public async Task A_hidden_review_is_not_listed_and_the_complaints_tab_says_there_is_none()
    {
        var (_, parking) = await ArrangeAsync();
        await _api.SeedReviewForParkingAsync(parking.Id, 1, "Caché", hidden: true);
        var page = _ui.Render<OwnerFeedback>();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Owner_NoReviews"), page.Find("#owner-no-reviews").TextContent.Trim()), Wait);
        page.Find("#tab-complaints").Click();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Owner_NoComplaints"), page.Find("#owner-no-complaints").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task An_owner_without_active_parking_sees_the_empty_state()
    {
        await _sql.ResetAsync();
        SetUp(_ui, _api, await _api.SeedOwnerAsync());

        var page = _ui.Render<OwnerFeedback>();

        page.WaitForAssertion(() => Assert.Equal(T(_ui, "Owner_NoParkings"), page.Find("#owner-feedback-empty p").TextContent.Trim()), Wait);
    }

    [Fact]
    public async Task While_loading_the_page_says_so_and_when_unreachable_it_shows_a_message()
    {
        await ArrangeAsync(Hanging());
        var loading = _ui.Render<OwnerFeedback>();
        Assert.Equal(T(_ui, "Common_Loading"), loading.Find("#owner-feedback-loading").TextContent.Trim());

        await using var other = new BunitContext();
        SetUp(other, _api, Guid.NewGuid(), Failing());
        var failed = other.Render<OwnerFeedback>();
        failed.WaitForAssertion(() => Assert.Equal(T(other, "Common_Unreachable"), failed.Find("#owner-feedback-error").TextContent.Trim()), Wait);
    }

    [Theory]
    [InlineData("fr-FR", "Avis & réclamations", "Répondre")]
    [InlineData("en", "Reviews & complaints", "Reply")]
    public async Task The_page_is_in_French_and_English(string culture, string heading, string reply)
    {
        await InCultureAsync(culture, async () =>
        {
            var (_, parking) = await ArrangeAsync();
            await _api.SeedReviewForParkingAsync(parking.Id, 4, "Bien");

            var page = _ui.Render<OwnerFeedback>();

            page.WaitForAssertion(() => Assert.Equal(reply, page.Find(".reply-open").TextContent.Trim()), Wait);
            Assert.Equal(heading, page.Find("h1").TextContent.Trim());
        });
    }
}
