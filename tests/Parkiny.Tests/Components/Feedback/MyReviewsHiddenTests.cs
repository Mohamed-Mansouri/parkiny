extern alias client;

using System.Net.Http.Json;
using Bunit;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration;
using Parkiny.Tests.Integration.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Components.Feedback.FeedbackUi;
using MyReviews = client::Parkiny.Client.Modules.Reviews.Pages.MyReviews;

namespace Parkiny.Tests.Components.Feedback;

/// <summary>
/// What the author sees once the Administrator hid a review (006 T041, FR-018): « Masqué par l'administrateur » with the reason, no
/// edit button, the delete button, and the normal card again after the review is restored.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class MyReviewsHiddenTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;
    private readonly BunitContext _ui = new();

    public MyReviewsHiddenTests(SqlServerFixture sql)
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

    private async Task<(FeedbackActors Actors, Guid ReviewId)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 1, "Nul");
        return (actors, review.Id);
    }

    [Fact]
    public async Task After_the_administrator_hides_it_the_author_sees_the_notice_and_the_reason_and_can_only_delete()
    {
        var (actors, reviewId) = await ArrangeAsync();
        await _api.CreateUserClient(actors.Admin).PostAsJsonAsync($"/api/feedback/admin/reviews/{reviewId}/hide", new HideReviewRequest("Propos injurieux"));
        SetUp(_ui, _api, actors.Driver.Id);

        var page = _ui.Render<MyReviews>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card.hidden-review")), Wait);
        var notice = page.Find(".review-hidden").TextContent;
        Assert.Contains(T(_ui, "Reviews_HiddenNotice"), notice);
        Assert.Contains(string.Format(T(_ui, "Reviews_HiddenReason"), "Propos injurieux"), notice);
        Assert.Empty(page.FindAll(".edit-review"));
        Assert.Single(page.FindAll(".delete-review"));
    }

    [Fact]
    public async Task The_hidden_notice_is_the_administrators_in_both_languages()
    {
        var (actors, reviewId) = await ArrangeAsync();
        await _api.CreateUserClient(actors.Admin).PostAsJsonAsync($"/api/feedback/admin/reviews/{reviewId}/hide", new HideReviewRequest("Propos injurieux"));
        SetUp(_ui, _api, actors.Driver.Id);

        await InCultureAsync("fr", () =>
        {
            Assert.Equal("Masqué par l'administrateur", T(_ui, "Reviews_HiddenNotice"));
            return Task.CompletedTask;
        });
        await InCultureAsync("en", () =>
        {
            Assert.NotEqual("Masqué par l'administrateur", T(_ui, "Reviews_HiddenNotice"));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task After_the_restore_the_card_is_normal_again_with_the_edit_button()
    {
        var (actors, reviewId) = await ArrangeAsync();
        var admin = _api.CreateUserClient(actors.Admin);
        await admin.PostAsJsonAsync($"/api/feedback/admin/reviews/{reviewId}/hide", new HideReviewRequest("Propos injurieux"));
        await admin.PostAsync($"/api/feedback/admin/reviews/{reviewId}/restore", null);
        SetUp(_ui, _api, actors.Driver.Id);

        var page = _ui.Render<MyReviews>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".review-card")), Wait);
        Assert.Empty(page.FindAll(".review-card.hidden-review"));
        Assert.Empty(page.FindAll(".review-hidden"));
        Assert.Single(page.FindAll(".edit-review"));
        Assert.Single(page.FindAll(".delete-review"));
    }

    [Fact]
    public async Task The_page_shows_loading_then_an_error_when_the_server_cannot_be_reached()
    {
        var (actors, _) = await ArrangeAsync();
        SetUp(_ui, _api, actors.Driver.Id, Hanging());
        var loading = _ui.Render<MyReviews>();
        Assert.Equal(T(_ui, "Common_Loading"), loading.Find("#my-reviews-loading").TextContent.Trim());

        await using var other = new BunitContext();
        SetUp(other, _api, actors.Driver.Id, Failing());
        var failed = other.Render<MyReviews>();

        failed.WaitForAssertion(() => Assert.Equal(T(other, "Common_Unreachable"), failed.Find("#my-reviews-error").TextContent.Trim()), Wait);
    }
}
