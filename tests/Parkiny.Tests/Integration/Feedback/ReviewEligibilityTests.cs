using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Reviews.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Feedback;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// Who may review what (006 T015, FR-001–FR-004, SC-001, SC-002): only an <c>Ended</c> booking of the caller is reviewable, among
/// the eight display states; another Driver's booking is 404; a second review is 409 <c>already_reviewed</c>; two requests at
/// once store one; the field errors; an empty comment is stored as none. Now is Monday 14 December 2026.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReviewEligibilityTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ReviewEligibilityTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    private static string Url(Guid bookingId) => $"/api/feedback/driver/bookings/{bookingId}/review";

    private static async Task<(string? Type, Dictionary<string, string> Errors)> ProblemAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var type = doc.RootElement.TryGetProperty("type", out var t) ? t.GetString() : null;
        var errors = new Dictionary<string, string>();
        if (doc.RootElement.TryGetProperty("errors", out var e))
        {
            foreach (var field in e.EnumerateObject())
            {
                errors[field.Name] = field.Value[0].GetString()!;
            }
        }

        return (type, errors);
    }

    private async Task<(FeedbackActors Actors, TestParking Parking, IReadOnlyDictionary<BookingStatus, Booking> Bookings)> ArrangeAsync()
    {
        await _sql.ResetAsync();
        var actors = await _api.SeedActorsAsync();
        var parking = await _api.SeedBookingParkingAsync(actors.Owner);
        return (actors, parking, await _api.SeedBookingsInEveryStatusAsync(parking, actors.Driver));
    }

    private async Task<int> CountReviewsAsync()
    {
        await using var db = _sql.CreateFeedbackDbContext();
        return await db.Reviews.CountAsync();
    }

    [Theory]
    [MemberData(nameof(FeedbackTestData.EveryStatusData), MemberType = typeof(FeedbackTestData))]
    public async Task Only_an_ended_booking_is_accepted_the_others_are_not_reviewable_and_store_nothing(BookingStatus status)
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var client = _api.CreateUserClient(actors.Driver.Id);

        var response = await client.PostAsJsonAsync(Url(bookings[status].Id), new ReviewRequest(5, "Très bien"));

        if (FeedbackTestData.IsReviewable(status))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.Equal(1, await CountReviewsAsync());
        }
        else
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal(FeedbackProblemTypes.NotReviewable, (await ProblemAsync(response)).Type);
            Assert.Equal(0, await CountReviewsAsync());
        }
    }

    [Fact]
    public async Task Another_drivers_or_an_unknown_booking_is_not_found()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var other = _api.CreateUserClient(actors.OtherDriver.Id);

        var theirs = await other.PostAsJsonAsync(Url(bookings[BookingStatus.Ended].Id), new ReviewRequest(5, null));
        var unknown = await other.PostAsJsonAsync(Url(Guid.NewGuid()), new ReviewRequest(5, null));

        Assert.Equal(HttpStatusCode.NotFound, theirs.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(0, await CountReviewsAsync());
    }

    [Fact]
    public async Task A_second_review_of_the_same_booking_is_already_reviewed()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var client = _api.CreateUserClient(actors.Driver.Id);
        var ended = bookings[BookingStatus.Ended].Id;

        var first = await client.PostAsJsonAsync(Url(ended), new ReviewRequest(5, "Parfait"));
        var second = await client.PostAsJsonAsync(Url(ended), new ReviewRequest(1, "Autre avis"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(FeedbackProblemTypes.AlreadyReviewed, (await ProblemAsync(second)).Type);
        Assert.Equal(1, await CountReviewsAsync());
    }

    [Fact]
    public async Task Two_simultaneous_requests_store_exactly_one_review()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var client = _api.CreateUserClient(actors.Driver.Id);
        var ended = bookings[BookingStatus.Ended].Id;

        var responses = await Task.WhenAll(Enumerable.Range(1, 4).Select(i => client.PostAsJsonAsync(Url(ended), new ReviewRequest(i, $"Avis {i}"))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1, await CountReviewsAsync());
    }

    [Theory]
    [InlineData(0, "ok", "stars", FeedbackProblemTypes.StarsRange)]
    [InlineData(6, "ok", "stars", FeedbackProblemTypes.StarsRange)]
    [InlineData(-1, null, "stars", FeedbackProblemTypes.StarsRange)]
    public async Task Stars_outside_one_to_five_are_a_field_error(int stars, string? comment, string field, string code)
    {
        var (actors, _, bookings) = await ArrangeAsync();

        var response = await _api.CreateUserClient(actors.Driver.Id).PostAsJsonAsync(Url(bookings[BookingStatus.Ended].Id), new ReviewRequest(stars, comment));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var (type, errors) = await ProblemAsync(response);
        Assert.Equal(FeedbackProblemTypes.Invalid, type);
        Assert.Equal(code, errors[field]);
        Assert.Equal(0, await CountReviewsAsync());
    }

    [Fact]
    public async Task A_comment_of_501_characters_is_refused_and_500_is_kept()
    {
        var (actors, _, bookings) = await ArrangeAsync();
        var client = _api.CreateUserClient(actors.Driver.Id);
        var ended = Url(bookings[BookingStatus.Ended].Id);

        var tooLong = await client.PostAsJsonAsync(ended, new ReviewRequest(4, new string('a', FeedbackRules.MaxComment + 1)));

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(FeedbackProblemTypes.CommentTooLong, (await ProblemAsync(tooLong)).Errors["comment"]);
        Assert.Equal(0, await CountReviewsAsync());

        var exact = await client.PostAsJsonAsync(ended, new ReviewRequest(4, new string('a', FeedbackRules.MaxComment)));

        Assert.Equal(HttpStatusCode.Created, exact.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task An_empty_comment_is_stored_as_none(string? comment)
    {
        var (actors, _, bookings) = await ArrangeAsync();

        var response = await _api.CreateUserClient(actors.Driver.Id).PostAsJsonAsync(Url(bookings[BookingStatus.Ended].Id), new ReviewRequest(3, comment));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null((await response.Content.ReadFromJsonAsync<MyReviewDto>())!.Comment);
        await using var db = _sql.CreateFeedbackDbContext();
        Assert.Null((await db.Reviews.SingleAsync()).Comment);
    }
}
