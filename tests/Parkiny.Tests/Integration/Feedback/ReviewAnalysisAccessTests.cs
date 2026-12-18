using System.Net;
using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Tests.Integration.Bookings;

namespace Parkiny.Tests.Integration.Feedback;

/// <summary>
/// 009 access (T012): who may read and run the analysis of a parking (calls #24 and #25), the CSRF header, the limit of 5 a minute
/// and the places where the analysis, the tags and the flags must never appear.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReviewAnalysisAccessTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ReviewAnalysisAccessTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(BookingTestData.Now);
    }

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Each_caller_gets_the_status_of_the_matrix_on_both_calls()
    {
        await _sql.ResetAsync();
        var a = await _api.ArrangeAsync();
        var actors = await _api.SeedActorsAsync();
        var suspendedOwner = await _api.SeedUserAsync([Role.ParkingOwner], UserStatus.Suspended);
        var url = ReviewAnalysisTestData.Url(a.Parking.Id);

        // (caller, GET, POST)
        var rows = new (string Who, HttpClient Client, HttpStatusCode Get, HttpStatusCode Post)[]
        {
            ("anonymous", _api.CreateAnonymousClient(), HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized),
            ("driver", _api.CreateUserClient(actors.Driver.Id), HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
            ("administrator", _api.CreateUserClient(actors.Admin), HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
            ("suspended owner", _api.CreateUserClient(suspendedOwner), HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
            ("other owner", _api.CreateUserClient(actors.OtherOwner), HttpStatusCode.NotFound, HttpStatusCode.NotFound),
            ("the owner", a.Client, HttpStatusCode.OK, HttpStatusCode.OK),
        };

        foreach (var (who, client, get, post) in rows)
        {
            Assert.True(get == (await client.GetAsync(url)).StatusCode, $"GET as {who}");
            Assert.True(post == (await client.PostAsync(url, null)).StatusCode, $"POST as {who}");
        }

        // Only the owner's run reached the model (once); everyone else was refused before it.
        Assert.Equal(1, _api.Assistant.Calls);
    }

    [Fact]
    public async Task A_post_without_the_csrf_header_is_refused()
    {
        await _sql.ResetAsync();
        var a = await _api.ArrangeAsync();

        var response = await _api.CreateUserClient(a.Owner, csrf: false).PostAsync(ReviewAnalysisTestData.Url(a.Parking.Id), null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, _api.Assistant.Calls);
        Assert.Null(await _sql.StoredAsync(a.Parking.Id));
    }

    [Fact]
    public async Task The_sixth_post_of_a_user_within_a_minute_is_429()
    {
        await _sql.ResetAsync();
        var a = await _api.ArrangeAsync(commented: 2); // each run answers 422 at once, but it counts

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.Client.PostAsync(ReviewAnalysisTestData.Url(a.Parking.Id), null)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await a.Client.PostAsync(ReviewAnalysisTestData.Url(a.Parking.Id), null)).StatusCode);
        // The limit is per user: another Owner is not slowed down, and reading is free.
        Assert.Equal(HttpStatusCode.OK, (await a.Client.GetAsync(ReviewAnalysisTestData.Url(a.Parking.Id))).StatusCode);
    }

    [Fact]
    public async Task An_archived_parking_is_404_on_both_calls()
    {
        await _sql.ResetAsync();
        var a = await _api.ArrangeAsync(status: ParkingStatus.Archived);

        Assert.Equal(HttpStatusCode.NotFound, (await a.Client.GetAsync(ReviewAnalysisTestData.Url(a.Parking.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.Client.PostAsync(ReviewAnalysisTestData.Url(a.Parking.Id), null)).StatusCode);
        Assert.Equal(0, _api.Assistant.Calls);
    }

    [Fact]
    public async Task The_analysis_tags_and_flags_appear_in_no_driver_public_or_other_owner_response()
    {
        await _sql.ResetAsync();
        var a = await _api.ArrangeAsync();
        var actors = await _api.SeedActorsAsync();
        _api.Assistant.Answer = ReviewAnalysisTestData.Answer(6, flagged: 3);
        var state = await a.Client.RunAsync(a.Parking.Id);
        Assert.NotNull(state.Analysis);

        var others = new[]
        {
            (_api.CreateUserClient(actors.Driver.Id), $"/api/feedback/parkings/{a.Parking.Id}/reviews"),
            (_api.CreateUserClient(actors.Driver.Id), "/api/feedback/driver/reviews"),
            (_api.CreateUserClient(actors.OtherOwner), "/api/feedback/owner/parkings"),
            (_api.CreateUserClient(a.Owner), "/api/feedback/owner/parkings"),
            (_api.CreateUserClient(actors.Driver.Id), "/api/feedback/driver/booking-states"),
        };
        var secrets = new[] { "insulting", "Propos injurieux", "Insulting words", "Le parking est propre", "Revoir les tarifs", "aiFlag", "shares", "suggestions" };
        foreach (var (client, path) in others)
        {
            var body = await (await client.GetAsync(path)).Content.ReadAsStringAsync();
            foreach (var secret in secrets)
            {
                Assert.DoesNotContain(secret, body, StringComparison.Ordinal);
            }
        }
    }
}
