using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Reviews.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Tests.Integration.Feedback;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// 006 US2 (T014, [M2]): the search results and the booking page carry the rating average and the number of reviews of a
/// parking; one without a review has none; a hidden review is not counted; when M4's directory fails, the search and the
/// booking page still work, without a rating (US2.5). Each test works around its own point (the database is shared).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SearchRatingTests : IDisposable
{
    private static int _points;

    private readonly SqlServerFixture _sql;
    private readonly double _lat;
    private readonly double _lng;
    private ParkinyApiFactory _api;

    public SearchRatingTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = Create(null);
        var n = Interlocked.Increment(ref _points);
        _lat = 32.0 + ((n % 20) * 0.3);
        _lng = 8.6 + ((n / 20) * 0.4);
    }

    public void Dispose() => _api.Dispose();

    private ParkinyApiFactory Create(Func<IServiceProvider, IReviewsDirectory>? directory)
    {
        var api = new ParkinyApiFactory(_sql) { ReviewsDirectory = directory };
        api.Clock.Set(Now);
        return api;
    }

    private async Task<TestParking> SeedAsync(string name) =>
        await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), name: name, latitude: _lat, longitude: _lng);

    private async Task<HttpClient> DriverAsync() => _api.CreateUserClient((await _api.SeedDriverAsync()).Id);

    private string SearchUrl() => "/api/bookings/search?" + SlotQuery(Tomorrow) + string.Create(CultureInfo.InvariantCulture, $"&lat={_lat}&lng={_lng}");

    private static string PageUrl(Guid id) => $"/api/bookings/parkings/{id}?" + SlotQuery(Tomorrow);

    private async Task<ParkingResult> SearchOneAsync(Guid id)
    {
        var response = await (await DriverAsync()).GetAsync(SearchUrl());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SearchResponse>())!.Results.Single(r => r.Id == id);
    }

    private async Task<ParkingAvailability> PageAsync(Guid id)
    {
        var response = await (await DriverAsync()).GetAsync(PageUrl(id));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ParkingAvailability>())!;
    }

    [Fact]
    public async Task Results_and_the_booking_page_carry_the_rating_and_the_count()
    {
        var parking = await SeedAsync("Rated");
        await _api.SeedReviewForParkingAsync(parking.Id, 5);
        await _api.SeedReviewForParkingAsync(parking.Id, 4);
        await _api.SeedReviewForParkingAsync(parking.Id, 4);

        var result = await SearchOneAsync(parking.Id);
        var page = await PageAsync(parking.Id);

        Assert.Equal((4.3, 3), (result.RatingAverage, result.ReviewCount));
        Assert.Equal((4.3, 3), (page.RatingAverage, page.ReviewCount));
    }

    [Fact]
    public async Task A_parking_without_review_has_no_rating()
    {
        var parking = await SeedAsync("Unrated");

        var result = await SearchOneAsync(parking.Id);
        var page = await PageAsync(parking.Id);

        Assert.Equal((null, 0), (result.RatingAverage, result.ReviewCount));
        Assert.Equal((null, 0), (page.RatingAverage, page.ReviewCount));
    }

    [Fact]
    public async Task A_hidden_review_is_not_counted()
    {
        var parking = await SeedAsync("Moderated");
        await _api.SeedReviewForParkingAsync(parking.Id, 5);
        await _api.SeedReviewForParkingAsync(parking.Id, 1, hidden: true);

        var result = await SearchOneAsync(parking.Id);
        var page = await PageAsync(parking.Id);

        Assert.Equal((5.0, 1), (result.RatingAverage, result.ReviewCount));
        Assert.Equal((5.0, 1), (page.RatingAverage, page.ReviewCount));
    }

    [Fact]
    public async Task When_the_directory_fails_search_and_the_booking_page_work_without_a_rating()
    {
        _api.Dispose();
        _api = Create(_ => new FailingDirectory());
        var parking = await SeedAsync("Directory down");
        await _api.SeedReviewForParkingAsync(parking.Id, 5);

        var result = await SearchOneAsync(parking.Id);
        var page = await PageAsync(parking.Id);

        Assert.Equal((null, 0), (result.RatingAverage, result.ReviewCount));
        Assert.Equal((null, 0), (page.RatingAverage, page.ReviewCount));
        Assert.Equal(parking.Id, page.Id);
    }

    private sealed class FailingDirectory : IReviewsDirectory
    {
        public Task<IReadOnlyDictionary<Guid, RatingSummary>> GetRatingsAsync(IReadOnlyCollection<Guid> parkingIds, CancellationToken ct = default) =>
            throw new InvalidOperationException("M4 is down");
    }
}
