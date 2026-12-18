using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Reviews.Contracts;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// The Administrator's moderation (006 T039, FR-017–FR-019, SC-003, calls #16–#19): the reason is required (5–300), a hidden review
/// leaves the public list, the count, the average and <see cref="IReviewTexts"/>, its author sees it hidden with the reason, cannot
/// edit it but can delete it, the Owner cannot reply to it, restoring brings it back with its reply, the history lists the hides and
/// restores oldest first and survives the deletion of the review. Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ModerationTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ModerationTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private const string Admin = "/api/feedback/admin";

    private static string HideUrl(Guid id) => $"{Admin}/reviews/{id}/hide";

    private static string RestoreUrl(Guid id) => $"{Admin}/reviews/{id}/restore";

    private static string HistoryUrl(Guid id) => $"{Admin}/reviews/{id}/history";

    private async Task<(FeedbackActors Actors, TestParking Parking, IReadOnlyDictionary<BookingStatus, Booking> Bookings, Review Review)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        var bookings = await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver);
        return (actors, parking, bookings, await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 2, "Bruyant"));
    }

    private async Task<int> HistoryCountAsync()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        return await db.ReviewModerations.CountAsync();
    }

    private Task<HttpResponseMessage> HideAsync(Guid admin, Guid reviewId, string reason = "Propos injurieux") =>
        _api.CreateUserClient(admin).PostAsJsonAsync(HideUrl(reviewId), new HideReviewRequest(reason));

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public async Task The_reason_must_be_5_to_300_characters(int length, bool accepted)
    {
        var (actors, _, _, review) = await ArrangeAsync();

        var response = await HideAsync(actors.Admin, review.Id, new string('x', length));

        Assert.Equal(accepted ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
        if (!accepted)
        {
            Assert.Equal(FeedbackProblemTypes.ReasonLength, (await ComplaintTests.FieldErrorsAsync(response))["reason"]);
            Assert.Equal(0, await HistoryCountAsync());
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("      ")]
    public async Task A_blank_reason_is_refused(string reason)
    {
        var (actors, _, _, review) = await ArrangeAsync();

        var response = await HideAsync(actors.Admin, review.Id, reason);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await HistoryCountAsync());
    }

    [Fact]
    public async Task A_hidden_review_leaves_the_public_list_the_count_the_average_and_the_texts()
    {
        var (actors, parking, bookings, review) = await ArrangeAsync();
        var other = await _api.SeedReviewAsync(bookings[BookingStatus.Upcoming], 5, "Parfait", createdAt: BookingTestData.Now.AddMinutes(-1), authorId: actors.OtherDriver.Id);
        var driver = _api.CreateUserClient(actors.Driver.Id);
        var url = $"/api/feedback/parkings/{parking.Id}/reviews";
        var before = (await driver.GetFromJsonAsync<ReviewPage>(url))!;
        Assert.Equal((2, 3.5), (before.Summary.Count, before.Summary.Average));

        var hidden = await HideAsync(actors.Admin, review.Id);

        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        var after = (await driver.GetFromJsonAsync<ReviewPage>(url))!;
        Assert.Equal([other.Id], after.Items.Select(r => r.Id));
        Assert.Equal((1, 5.0), (after.Summary.Count, after.Summary.Average));
        Assert.Equal(1, after.Summary.PerStar[4]);
        Assert.Equal(0, after.Summary.PerStar[1]);

        await using var scope = _api.Services.CreateAsyncScope();
        var rating = (await scope.ServiceProvider.GetRequiredService<IReviewsDirectory>().GetRatingsAsync([parking.Id]))[parking.Id];
        Assert.Equal((5.0, 1), (rating.Average, rating.Count));
        var texts = await scope.ServiceProvider.GetRequiredService<IReviewTexts>().GetAsync(parking.Id);
        Assert.Equal(["Parfait"], texts.Select(t => t.Comment));
    }

    [Fact]
    public async Task The_author_sees_the_review_hidden_with_the_reason_cannot_edit_it_but_can_delete_it()
    {
        var (actors, _, _, review) = await ArrangeAsync();
        await HideAsync(actors.Admin, review.Id, "Propos injurieux");
        var driver = _api.CreateUserClient(actors.Driver.Id);

        var mine = (await driver.GetFromJsonAsync<List<MyReviewDto>>("/api/feedback/driver/reviews"))!;
        var edit = await driver.PutAsJsonAsync($"/api/feedback/driver/reviews/{review.Id}", new ReviewRequest(5, "Mieux"));
        var delete = await driver.DeleteAsync($"/api/feedback/driver/reviews/{review.Id}");

        var shown = Assert.Single(mine);
        Assert.Equal((true, "Propos injurieux"), (shown.Hidden, shown.HiddenReason));
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal(FeedbackProblemTypes.ReviewHidden, await ComplaintTests.TypeAsync(edit));
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    [Fact]
    public async Task The_owner_cannot_reply_to_a_hidden_review()
    {
        var (actors, _, _, review) = await ArrangeAsync();
        await HideAsync(actors.Admin, review.Id);

        var reply = await _api.CreateUserClient(actors.Owner).PutAsJsonAsync($"/api/feedback/owner/reviews/{review.Id}/reply", new ReplyRequest("Merci"));

        Assert.Equal(HttpStatusCode.Conflict, reply.StatusCode);
        Assert.Equal(FeedbackProblemTypes.ReviewHidden, await ComplaintTests.TypeAsync(reply));
    }

    [Fact]
    public async Task Restoring_brings_the_review_back_with_its_reply()
    {
        var (actors, parking, _, review) = await ArrangeAsync();
        await _api.CreateUserClient(actors.Owner).PutAsJsonAsync($"/api/feedback/owner/reviews/{review.Id}/reply", new ReplyRequest("Merci du retour"));
        await HideAsync(actors.Admin, review.Id);
        var driver = _api.CreateUserClient(actors.Driver.Id);
        var url = $"/api/feedback/parkings/{parking.Id}/reviews";
        Assert.Empty((await driver.GetFromJsonAsync<ReviewPage>(url))!.Items);

        var restored = await _api.CreateUserClient(actors.Admin).PostAsync(RestoreUrl(review.Id), null);

        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        Assert.False((await restored.Content.ReadFromJsonAsync<AdminReviewDto>())!.Hidden);
        var page = (await driver.GetFromJsonAsync<ReviewPage>(url))!;
        var back = Assert.Single(page.Items);
        Assert.Equal(("Merci du retour", 1), (back.Reply!.Text, page.Summary.Count));
        Assert.False((await driver.GetFromJsonAsync<List<MyReviewDto>>("/api/feedback/driver/reviews"))![0].Hidden);
    }

    [Fact]
    public async Task Restoring_a_visible_review_and_hiding_a_hidden_one_are_refused_and_add_no_history()
    {
        var (actors, _, _, review) = await ArrangeAsync();
        var admin = _api.CreateUserClient(actors.Admin);

        var restoreVisible = await admin.PostAsync(RestoreUrl(review.Id), null);
        await HideAsync(actors.Admin, review.Id);
        var hideAgain = await HideAsync(actors.Admin, review.Id, "Un autre motif");

        Assert.Equal(HttpStatusCode.Conflict, restoreVisible.StatusCode);
        Assert.Equal(FeedbackProblemTypes.ReviewNotHidden, await ComplaintTests.TypeAsync(restoreVisible));
        Assert.Equal(HttpStatusCode.Conflict, hideAgain.StatusCode);
        Assert.Equal(FeedbackProblemTypes.AlreadyHidden, await ComplaintTests.TypeAsync(hideAgain));
        Assert.Equal(1, await HistoryCountAsync());
    }

    [Fact]
    public async Task Hiding_at_once_stores_one_entry()
    {
        var (actors, _, _, review) = await ArrangeAsync();

        var responses = await Task.WhenAll(Enumerable.Range(1, 4).Select(_ => HideAsync(actors.Admin, review.Id)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1, await HistoryCountAsync());
    }

    [Fact]
    public async Task An_unknown_review_is_404_for_every_call()
    {
        var (actors, _, _, _) = await ArrangeAsync();
        var admin = _api.CreateUserClient(actors.Admin);
        var unknown = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await HideAsync(actors.Admin, unknown)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync(RestoreUrl(unknown), null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(HistoryUrl(unknown))).StatusCode);
    }

    [Fact]
    public async Task The_history_lists_hide_and_restore_oldest_first_with_the_administrators_name()
    {
        var (actors, _, _, review) = await ArrangeAsync();
        var admin = _api.CreateUserClient(actors.Admin);
        _api.Clock.Set(BookingTestData.Now.AddHours(1));
        await HideAsync(actors.Admin, review.Id, "Premier motif");
        _api.Clock.Set(BookingTestData.Now.AddHours(2));
        await admin.PostAsync(RestoreUrl(review.Id), null);
        _api.Clock.Set(BookingTestData.Now.AddHours(3));
        await HideAsync(actors.Admin, review.Id, "Second motif");

        var history = (await admin.GetFromJsonAsync<List<ModerationEntryDto>>(HistoryUrl(review.Id)))!;

        Assert.Equal([ModerationAction.Hidden, ModerationAction.Restored, ModerationAction.Hidden], history.Select(h => h.Action));
        Assert.Equal(["Premier motif", null, "Second motif"], history.Select(h => h.Reason));
        Assert.All(history, h => Assert.False(string.IsNullOrEmpty(h.AdminName)));
        Assert.Equal(history.Select(h => h.At).Order(), history.Select(h => h.At));
    }

    [Fact]
    public async Task The_history_survives_the_deletion_of_the_review()
    {
        var (actors, _, _, review) = await ArrangeAsync();
        await HideAsync(actors.Admin, review.Id, "Propos injurieux");
        await _api.CreateUserClient(actors.Driver.Id).DeleteAsync($"/api/feedback/driver/reviews/{review.Id}");

        var history = await _api.CreateUserClient(actors.Admin).GetAsync(HistoryUrl(review.Id));

        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        var entry = Assert.Single((await history.Content.ReadFromJsonAsync<List<ModerationEntryDto>>())!);
        Assert.Equal(("Propos injurieux", ModerationAction.Hidden), (entry.Reason, entry.Action));
    }

    [Fact]
    public async Task The_list_filters_by_visibility_and_parking_newest_first()
    {
        var (actors, parking, bookings, review) = await ArrangeAsync();
        var newer = await _api.SeedReviewAsync(bookings[BookingStatus.Upcoming], 5, "Top", createdAt: BookingTestData.Now.AddHours(1), authorId: actors.OtherDriver.Id);
        var elsewhere = await _api.SeedReviewForParkingAsync(Guid.NewGuid(), 3, "Ailleurs");
        await HideAsync(actors.Admin, review.Id);
        var admin = _api.CreateUserClient(actors.Admin);

        var all = (await admin.GetFromJsonAsync<List<AdminReviewDto>>($"{Admin}/reviews"))!;
        var hidden = (await admin.GetFromJsonAsync<List<AdminReviewDto>>($"{Admin}/reviews?hidden=true"))!;
        var visible = (await admin.GetFromJsonAsync<List<AdminReviewDto>>($"{Admin}/reviews?hidden=false&parkingId={parking.Id}"))!;

        Assert.Equal(new[] { review.Id, newer.Id, elsewhere.Id }.Order(), all.Select(r => r.Id).Order());
        Assert.Equal(newer.Id, all[0].Id);
        Assert.Equal([review.Id], hidden.Select(r => r.Id));
        Assert.Equal([newer.Id], visible.Select(r => r.Id));
        Assert.Equal("Parking Lac 1", visible[0].ParkingName);
        Assert.Equal("Leila Trabelsi", visible[0].AuthorName);
    }

    [Fact]
    public async Task Only_an_active_administrator_moderates()
    {
        var (actors, _, _, review) = await ArrangeAsync();
        var suspendedAdmin = await _api.SeedUserAsync([Role.Administrator], UserStatus.Suspended);
        var body = new HideReviewRequest("Propos injurieux");

        foreach (var caller in new[] { actors.Driver.Id, actors.Owner, suspendedAdmin })
        {
            var client = _api.CreateUserClient(caller);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{Admin}/reviews")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(HideUrl(review.Id), body)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(RestoreUrl(review.Id), null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(HistoryUrl(review.Id))).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateAnonymousClient().GetAsync($"{Admin}/reviews")).StatusCode);
        Assert.Equal(0, await HistoryCountAsync());
    }
}
