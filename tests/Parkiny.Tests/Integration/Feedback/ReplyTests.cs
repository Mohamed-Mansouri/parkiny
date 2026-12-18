using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// The Owner's reply (006 T024, FR-006, calls #11–#12): one reply per review, the second call edits it; only the parking's Owner;
/// no Owner call edits or deletes a review; the reply shows on the public list with the Owner's name; it goes with its review;
/// a hidden review takes no reply; the field errors. Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReplyTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ReplyTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private static string ReplyUrl(Guid reviewId) => $"/api/feedback/owner/reviews/{reviewId}/reply";

    private async Task<(FeedbackActors Actors, TestParking Parking, Review Review)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        return (actors, parking, await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 4, "Bien"));
    }

    private async Task<List<ReviewReply>> RepliesAsync()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        return await db.ReviewReplies.AsNoTracking().ToListAsync();
    }

    [Fact]
    public async Task The_first_call_creates_the_reply_and_the_second_edits_it()
    {
        var (actors, _, review) = await ArrangeAsync();
        var owner = _api.CreateUserClient(actors.Owner);

        var first = await owner.PutAsJsonAsync(ReplyUrl(review.Id), new ReplyRequest("  Merci de votre visite  "));
        var second = await owner.PutAsJsonAsync(ReplyUrl(review.Id), new ReplyRequest("Merci, à bientôt"));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var created = (await first.Content.ReadFromJsonAsync<ReplyDto>())!;
        Assert.Equal(("Test User", "Merci de votre visite", false), (created.OwnerName, created.Text, created.Edited));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var edited = (await second.Content.ReadFromJsonAsync<ReplyDto>())!;
        Assert.Equal(("Merci, à bientôt", true), (edited.Text, edited.Edited));
        var stored = Assert.Single(await RepliesAsync());
        Assert.Equal(("Merci, à bientôt", true), (stored.Text, stored.EditedAt is not null));
    }

    [Fact]
    public async Task Two_first_replies_at_once_store_one()
    {
        var (actors, _, review) = await ArrangeAsync();
        var owner = _api.CreateUserClient(actors.Owner);

        var responses = await Task.WhenAll(Enumerable.Range(1, 4).Select(i => owner.PutAsJsonAsync(ReplyUrl(review.Id), new ReplyRequest($"Réponse {i}"))));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Single(await RepliesAsync());
    }

    [Fact]
    public async Task Another_owner_gets_404_a_driver_or_an_administrator_403_and_nothing_is_stored()
    {
        var (actors, _, review) = await ArrangeAsync();
        var suspendedOwner = await _api.SeedUserAsync([Role.ParkingOwner], UserStatus.Suspended);
        var body = new ReplyRequest("Merci");

        Assert.Equal(HttpStatusCode.NotFound, (await _api.CreateUserClient(actors.OtherOwner).PutAsJsonAsync(ReplyUrl(review.Id), body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.CreateUserClient(actors.Owner).PutAsJsonAsync(ReplyUrl(Guid.NewGuid()), body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(actors.Driver.Id).PutAsJsonAsync(ReplyUrl(review.Id), body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(actors.Admin).PutAsJsonAsync(ReplyUrl(review.Id), body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient(suspendedOwner).PutAsJsonAsync(ReplyUrl(review.Id), body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateAnonymousClient().PutAsJsonAsync(ReplyUrl(review.Id), body)).StatusCode);
        Assert.Empty(await RepliesAsync());
    }

    [Fact]
    public async Task No_owner_call_edits_or_deletes_a_review()
    {
        var (actors, _, review) = await ArrangeAsync();
        var owner = _api.CreateUserClient(actors.Owner);

        // The Driver routes refuse the Owner, and no Owner route exists for the review itself.
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync($"/api/feedback/driver/reviews/{review.Id}", new ReviewRequest(1, "x"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.DeleteAsync($"/api/feedback/driver/reviews/{review.Id}")).StatusCode);
        Assert.Contains((await owner.PutAsJsonAsync($"/api/feedback/owner/reviews/{review.Id}", new ReviewRequest(1, "x"))).StatusCode,
            new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        Assert.Contains((await owner.DeleteAsync($"/api/feedback/owner/reviews/{review.Id}")).StatusCode,
            new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        await using var db = _sql.CreateFeedbackDbContext();
        var kept = await db.Reviews.SingleAsync();
        Assert.Equal((4, "Bien", null), (kept.Stars, kept.Comment, kept.EditedAt));
    }

    [Fact]
    public async Task The_reply_shows_on_the_public_list_with_the_owners_name_and_goes_with_the_review()
    {
        var (actors, parking, review) = await ArrangeAsync();
        await _api.CreateUserClient(actors.Owner).PutAsJsonAsync(ReplyUrl(review.Id), new ReplyRequest("Merci"));
        var driver = _api.CreateUserClient(actors.Driver.Id);

        var page = (await _api.CreateUserClient(actors.OtherDriver.Id).GetFromJsonAsync<ReviewPage>($"/api/feedback/parkings/{parking.Id}/reviews"))!;

        var shown = Assert.Single(page.Items).Reply!;
        Assert.Equal(("Test User", "Merci"), (shown.OwnerName, shown.Text));
        Assert.Equal(HttpStatusCode.NoContent, (await driver.DeleteAsync($"/api/feedback/driver/reviews/{review.Id}")).StatusCode);
        Assert.Empty(await RepliesAsync());
    }

    [Fact]
    public async Task A_hidden_review_takes_no_reply_and_keeps_its_old_one()
    {
        var (actors, _, review) = await ArrangeAsync();
        var owner = _api.CreateUserClient(actors.Owner);
        await owner.PutAsJsonAsync(ReplyUrl(review.Id), new ReplyRequest("Merci"));
        await using (var db = _sql.CreateFeedbackDbContext())
        {
            await db.Reviews.Where(r => r.Id == review.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.IsHidden, true));
        }

        var response = await owner.PutAsJsonAsync(ReplyUrl(review.Id), new ReplyRequest("Changé"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(FeedbackProblemTypes.ReviewHidden, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal("Merci", Assert.Single(await RepliesAsync()).Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("TOO_LONG")]
    public async Task A_reply_must_hold_one_to_five_hundred_characters(string? text)
    {
        var (actors, _, review) = await ArrangeAsync();
        text = text == "TOO_LONG" ? new string('a', FeedbackRules.MaxReply + 1) : text;

        var response = await _api.CreateUserClient(actors.Owner).PutAsJsonAsync(ReplyUrl(review.Id), new ReplyRequest(text));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(FeedbackProblemTypes.Invalid, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal(FeedbackProblemTypes.ReplyLength, doc.RootElement.GetProperty("errors").GetProperty("text")[0].GetString());
        Assert.Empty(await RepliesAsync());

        var exact = await _api.CreateUserClient(actors.Owner).PutAsJsonAsync(ReplyUrl(review.Id), new ReplyRequest(new string('a', FeedbackRules.MaxReply)));
        Assert.Equal(HttpStatusCode.OK, exact.StatusCode);
    }

    [Fact]
    public async Task The_owners_parkings_lists_the_active_ones_with_their_open_complaints()
    {
        var (actors, parking, _) = await ArrangeAsync();
        var archived = await _api.SeedBookingParkingAsync(actors.Owner, ParkingStatus.Archived, name: "Archivé");
        var second = await _api.SeedBookingParkingAsync(actors.Owner, ParkingStatus.Draft, name: "Brouillon");
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.OtherDriver);
        await _api.SeedComplaintAsync(bookings[BookingStatus.Ended]);
        await _api.SeedComplaintAsync(bookings[BookingStatus.Upcoming], status: ComplaintStatus.Resolved);

        var list = (await _api.CreateUserClient(actors.Owner).GetFromJsonAsync<List<OwnerParkingDto>>("/api/feedback/owner/parkings"))!;

        Assert.DoesNotContain(list, p => p.Id == archived.Id);
        Assert.Contains(list, p => p.Id == second.Id && p.OpenComplaints == 0);
        Assert.Equal(1, list.Single(p => p.Id == parking.Id).OpenComplaints);
        Assert.Empty((await _api.CreateUserClient(actors.OtherOwner).GetFromJsonAsync<List<OwnerParkingDto>>("/api/feedback/owner/parkings"))!);
    }
}
