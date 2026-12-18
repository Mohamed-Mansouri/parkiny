using System.Net;
using System.Net.Http.Json;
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
/// The review calls #1–#6 (006 T016, FR-005–FR-013, SC-006): only the author edits or deletes, the public list (order, filter,
/// totals, pages), what a response shows (and never the e-mail, plate or ids of a person), the booking states, and the rights.
/// Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReviewEndpointsTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ReviewEndpointsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private static string PublicUrl(Guid parkingId, string query = "") => $"/api/feedback/parkings/{parkingId}/reviews{query}";

    private async Task<(FeedbackActors Actors, TestParking Parking, IReadOnlyDictionary<BookingStatus, Booking> Bookings)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        return (actors, parking, await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver));
    }

    private async Task<ReviewPage> PageAsync(HttpClient client, Guid parkingId, string query = "")
    {
        var response = await client.GetAsync(PublicUrl(parkingId, query));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReviewPage>())!;
    }

    private async Task<Review?> FindAsync(Guid id)
    {
        await using var db = _sql.CreateFeedbackDbContext();
        return await db.Reviews.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id);
    }

    // ---- Edit and delete: the author only ------------------------------------------------------------------

    [Fact]
    public async Task Another_driver_cannot_edit_or_delete_and_cannot_tell_the_review_exists()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 4, "Bien");
        var other = _api.CreateUserClient(actors.OtherDriver.Id);

        var edit = await other.PutAsJsonAsync($"/api/feedback/driver/reviews/{review.Id}", new ReviewRequest(1, "Nul"));
        var delete = await other.DeleteAsync($"/api/feedback/driver/reviews/{review.Id}");

        Assert.Equal(HttpStatusCode.NotFound, edit.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        var kept = await FindAsync(review.Id);
        Assert.Equal((4, "Bien", null), (kept!.Stars, kept.Comment, kept.EditedAt));
    }

    [Fact]
    public async Task An_owner_or_an_administrator_gets_403_on_edit_and_delete()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended]);

        foreach (var user in new[] { actors.Owner, actors.Admin })
        {
            var client = _api.CreateUserClient(user);

            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/feedback/driver/reviews/{review.Id}", new ReviewRequest(1, null))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/feedback/driver/reviews/{review.Id}")).StatusCode);
        }

        Assert.NotNull(await FindAsync(review.Id));
    }

    [Fact]
    public async Task Editing_sets_modified_and_keeps_the_place_in_the_list()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        var older = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 2, "Moyen", createdAt: BookingTestData.Now.AddDays(-2));
        var newer = await _api.SeedReviewForParkingAsync(parking.Id, 5, "Super", createdAt: BookingTestData.Now.AddDays(-1));
        var driver = _api.CreateUserClient(actors.Driver.Id);

        var response = await driver.PutAsJsonAsync($"/api/feedback/driver/reviews/{older.Id}", new ReviewRequest(4, "  Finalement bien  "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var edited = (await response.Content.ReadFromJsonAsync<MyReviewDto>())!;
        Assert.Equal((4, "Finalement bien", true), (edited.Stars, edited.Comment, edited.Edited));
        var page = await PageAsync(driver, parking.Id);
        Assert.Equal([newer.Id, older.Id], page.Items.Select(i => i.Id));
        Assert.Equal(new[] { false, true }, page.Items.Select(i => i.Edited));
        Assert.Equal((2, 4.5), (page.Summary.Count, page.Summary.Average));
    }

    [Fact]
    public async Task Editing_with_a_wrong_field_is_refused_and_keeps_the_review()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 4, "Bien");
        var driver = _api.CreateUserClient(actors.Driver.Id);

        var response = await driver.PutAsJsonAsync($"/api/feedback/driver/reviews/{review.Id}", new ReviewRequest(9, new string('x', 501)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal((4, "Bien"), ((await FindAsync(review.Id))!.Stars, (await FindAsync(review.Id))!.Comment));
    }

    [Fact]
    public async Task A_hidden_review_cannot_be_edited_but_can_be_deleted()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 1, "Mauvais", hidden: true);
        var driver = _api.CreateUserClient(actors.Driver.Id);

        var edit = await driver.PutAsJsonAsync($"/api/feedback/driver/reviews/{review.Id}", new ReviewRequest(5, "Changé"));
        var delete = await driver.DeleteAsync($"/api/feedback/driver/reviews/{review.Id}");

        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Null(await FindAsync(review.Id));
    }

    [Fact]
    public async Task Deleting_frees_the_booking_for_a_new_review()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        var ended = bookings[BookingStatus.Ended];
        var driver = _api.CreateUserClient(actors.Driver.Id);
        var created = await driver.PostAsJsonAsync($"/api/feedback/driver/bookings/{ended.Id}/review", new ReviewRequest(3, "Moyen"));
        var id = (await created.Content.ReadFromJsonAsync<MyReviewDto>())!.Id;

        var delete = await driver.DeleteAsync($"/api/feedback/driver/reviews/{id}");
        var again = await driver.PostAsJsonAsync($"/api/feedback/driver/bookings/{ended.Id}/review", new ReviewRequest(5, "Mieux"));

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal((1, 5.0), ((await PageAsync(driver, parking.Id)).Summary.Count, (await PageAsync(driver, parking.Id)).Summary.Average));
    }

    // ---- The public list ----------------------------------------------------------------------------------

    [Fact]
    public async Task The_public_list_is_newest_first_filters_by_stars_and_keeps_the_totals()
    {
        var (actors, parking, _) = await ArrangeAsync();
        var five = await _api.SeedReviewForParkingAsync(parking.Id, 5, "Excellent", createdAt: BookingTestData.Now.AddDays(-3));
        var three = await _api.SeedReviewForParkingAsync(parking.Id, 3, null, createdAt: BookingTestData.Now.AddDays(-2));
        var fiveToo = await _api.SeedReviewForParkingAsync(parking.Id, 5, "Top", createdAt: BookingTestData.Now.AddDays(-1));
        await _api.SeedReviewForParkingAsync(parking.Id, 1, "Caché", hidden: true);
        var client = _api.CreateUserClient(actors.OtherDriver.Id);

        var all = await PageAsync(client, parking.Id);
        var onlyFive = await PageAsync(client, parking.Id, "?stars=5");

        Assert.Equal([fiveToo.Id, three.Id, five.Id], all.Items.Select(i => i.Id));
        Assert.Equal([fiveToo.Id, five.Id], onlyFive.Items.Select(i => i.Id));
        Assert.Equal((4.3, 3), (all.Summary.Average, all.Summary.Count));
        Assert.Equal([0, 0, 1, 0, 2], all.Summary.PerStar);
        Assert.Equal((all.Summary.Average, all.Summary.Count), (onlyFive.Summary.Average, onlyFive.Summary.Count));
        Assert.Equal(all.Summary.PerStar, onlyFive.Summary.PerStar);
        Assert.False(all.HasMore);
    }

    [Fact]
    public async Task The_list_comes_twenty_at_a_time_with_has_more()
    {
        var (actors, parking, _) = await ArrangeAsync();
        for (var i = 0; i < 25; i++)
        {
            await _api.SeedReviewForParkingAsync(parking.Id, (i % 5) + 1, $"Avis {i}", createdAt: BookingTestData.Now.AddMinutes(-i));
        }

        var client = _api.CreateUserClient(actors.OtherDriver.Id);
        var first = await PageAsync(client, parking.Id);
        var second = await PageAsync(client, parking.Id, "?page=2");

        Assert.Equal((20, true), (first.Items.Count, first.HasMore));
        Assert.Equal((5, false), (second.Items.Count, second.HasMore));
        Assert.Equal(25, first.Items.Concat(second.Items).Select(i => i.Id).Distinct().Count());
        Assert.Equal(25, first.Summary.Count);
    }

    [Fact]
    public async Task An_invalid_star_filter_is_a_field_error()
    {
        var (actors, parking, _) = await ArrangeAsync();

        var response = await _api.CreateUserClient(actors.Driver.Id).GetAsync(PublicUrl(parking.Id, "?stars=7"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(ParkingStatus.Draft)]
    [InlineData(ParkingStatus.Archived)]
    public async Task The_list_of_a_draft_or_archived_parking_is_not_found(ParkingStatus status)
    {
        var (actors, _, _) = await ArrangeAsync();
        var hidden = await _api.SeedBookingParkingAsync(actors.Owner, status, name: "Pas public");
        await _api.SeedReviewForParkingAsync(hidden.Id, 5, "Invisible");

        var response = await _api.CreateUserClient(actors.Driver.Id).GetAsync(PublicUrl(hidden.Id));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_list_of_an_unknown_parking_is_not_found()
    {
        var (actors, _, _) = await ArrangeAsync();

        var response = await _api.CreateUserClient(actors.Driver.Id).GetAsync(PublicUrl(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_reviewer_is_shown_as_first_name_and_initial()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        await _api.SeedReviewAsync(bookings[BookingStatus.Ended]);

        var page = await PageAsync(_api.CreateUserClient(actors.OtherDriver.Id), parking.Id);

        Assert.Equal("Sami A.", page.Items.Single().AuthorName);
    }

    [Fact]
    public async Task No_response_shows_an_email_a_plate_a_user_id_or_a_booking_id()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        var ended = bookings[BookingStatus.Ended];
        var review = await _api.SeedReviewAsync(ended);
        var driver = _api.CreateUserClient(actors.Driver.Id);
        var other = _api.CreateUserClient(actors.OtherDriver.Id);
        await using var core = _sql.CreateDbContext();
        var email = await core.Users.Where(u => u.Id == actors.Driver.Id).Select(u => u.Email).SingleAsync();

        var responses = new[]
        {
            await other.GetStringAsync(PublicUrl(parking.Id)),
            await driver.GetStringAsync("/api/feedback/driver/reviews"),
            await driver.GetStringAsync($"/api/feedback/driver/booking-states?ids={ended.Id}"),
            await (await driver.PostAsJsonAsync($"/api/feedback/driver/bookings/{ended.Id}/review", new ReviewRequest(5, null))).Content.ReadAsStringAsync(),
            await (await driver.PutAsJsonAsync($"/api/feedback/driver/reviews/{review.Id}", new ReviewRequest(5, "ok"))).Content.ReadAsStringAsync(),
        };

        foreach (var (text, index) in responses.Select((t, i) => (t, i)))
        {
            Assert.DoesNotContain(email, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("111TU1111", text);
            Assert.DoesNotContain(actors.Driver.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Ben Ali", text);
            Assert.DoesNotContain("Sami Ben", text);
            if (index is 0)
            {
                // The public list also shows no booking id.
                Assert.DoesNotContain(ended.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    // ---- Mine and the booking states -----------------------------------------------------------------------

    [Fact]
    public async Task My_reviews_are_the_callers_own_newest_first_with_the_parking_and_the_slot()
    {
        var (actors, parking, bookings) = await ArrangeAsync();
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended], 5, "Très bien");
        await _api.SeedReviewForParkingAsync(parking.Id, 1, "Pas à moi");

        var mine = (await _api.CreateUserClient(actors.Driver.Id).GetFromJsonAsync<List<MyReviewDto>>("/api/feedback/driver/reviews"))!;

        var single = Assert.Single(mine);
        Assert.Equal((review.Id, parking.Id, "Parking Lac 1", 5, "Très bien"), (single.Id, single.ParkingId, single.ParkingName, single.Stars, single.Comment));
        Assert.Equal((bookings[BookingStatus.Ended].StartUtc, bookings[BookingStatus.Ended].EndUtc), (single.StartUtc, single.EndUtc));
        Assert.Empty((await _api.CreateUserClient(actors.OtherDriver.Id).GetFromJsonAsync<List<MyReviewDto>>("/api/feedback/driver/reviews"))!);
    }

    [Fact]
    public async Task Booking_states_answer_only_for_the_callers_own_bookings()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var ended = bookings[BookingStatus.Ended];
        var upcoming = bookings[BookingStatus.Upcoming];
        var review = await _api.SeedReviewAsync(ended);
        var complaint = await _api.SeedComplaintAsync(upcoming);
        var ids = $"{ended.Id},{upcoming.Id},{bookings[BookingStatus.Cancelled].Id}";

        var mine = (await _api.CreateUserClient(actors.Driver.Id).GetFromJsonAsync<List<BookingFeedbackState>>($"/api/feedback/driver/booking-states?ids={ids}"))!;
        var theirs = (await _api.CreateUserClient(actors.OtherDriver.Id).GetFromJsonAsync<List<BookingFeedbackState>>($"/api/feedback/driver/booking-states?ids={ids}"))!;

        Assert.Equal(2, mine.Count);
        Assert.Equal(review.Id, mine.Single(s => s.BookingId == ended.Id).ReviewId);
        Assert.Equal(complaint.Id, mine.Single(s => s.BookingId == upcoming.Id).OpenComplaintId);
        Assert.Empty(theirs);
    }

    [Fact]
    public async Task Booking_states_refuse_more_than_fifty_ids_and_a_wrong_id()
    {
        var (actors, _, _) = await ArrangeAsync();
        var client = _api.CreateUserClient(actors.Driver.Id);
        var many = string.Join(',', Enumerable.Range(0, 51).Select(_ => Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/feedback/driver/booking-states?ids={many}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/feedback/driver/booking-states?ids=not-a-guid")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/feedback/driver/booking-states")).StatusCode);
    }

    // ---- Rights --------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_suspended_driver_gets_403_on_every_driver_call()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var review = await _api.SeedReviewAsync(bookings[BookingStatus.Ended]);
        var client = _api.CreateUserClient(actors.SuspendedDriver.Id);
        var id = Guid.NewGuid();

        var responses = new[]
        {
            await client.GetAsync("/api/feedback/driver/reviews"),
            await client.PostAsJsonAsync($"/api/feedback/driver/bookings/{id}/review", new ReviewRequest(5, null)),
            await client.PutAsJsonAsync($"/api/feedback/driver/reviews/{review.Id}", new ReviewRequest(5, null)),
            await client.DeleteAsync($"/api/feedback/driver/reviews/{review.Id}"),
            await client.GetAsync($"/api/feedback/driver/booking-states?ids={id}"),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
    }

    [Fact]
    public async Task An_owner_or_an_administrator_without_the_driver_role_gets_403_on_the_driver_routes()
    {
        var (actors, _, _) = await ArrangeAsync();
        var id = Guid.NewGuid();

        foreach (var user in new[] { actors.Owner, actors.Admin })
        {
            var client = _api.CreateUserClient(user);

            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/feedback/driver/reviews")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/feedback/driver/bookings/{id}/review", new ReviewRequest(5, null))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/feedback/driver/booking-states?ids={id}")).StatusCode);
        }
    }

    [Fact]
    public async Task An_owner_and_an_anonymous_visitor_see_the_public_list_only_when_signed_in()
    {
        var (actors, parking, _) = await ArrangeAsync();

        Assert.Equal(HttpStatusCode.OK, (await _api.CreateUserClient(actors.Owner).GetAsync(PublicUrl(parking.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateAnonymousClient().GetAsync(PublicUrl(parking.Id))).StatusCode);
    }
}
