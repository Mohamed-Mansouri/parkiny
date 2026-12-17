using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// <c>GET /api/bookings/search</c> (004 T022, US1; FR-001–FR-005). Each test searches around its own
/// point (far from the others' parkings), because the database is shared.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SearchEndpointsTests : IDisposable
{
    private static int _points;

    private readonly ParkinyApiFactory _api;
    private readonly double _lat;
    private readonly double _lng;

    public SearchEndpointsTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);

        // A point of its own for each test, at least 30 km from any other test's (the database is shared
        // and only emptied once per run).
        var n = Interlocked.Increment(ref _points);
        _lat = 31.0 + ((n % 20) * 0.3);
        _lng = 7.6 + ((n / 20) * 0.4);
    }

    public void Dispose() => _api.Dispose();

    private async Task<HttpClient> DriverAsync() => _api.CreateUserClient((await _api.SeedDriverAsync()).Id);

    private string Url((string, string, string, string)? slot = null, int? radius = null, bool place = true) =>
        "/api/bookings/search?" + SlotQuery(slot ?? Tomorrow)
        + (place ? string.Create(CultureInfo.InvariantCulture, $"&lat={_lat}&lng={_lng}") : "")
        + (radius is { } r ? $"&radiusKm={r}" : "");

    private Task<TestParking> SeedAtAsync(double km, string name, ParkingStatus status = ParkingStatus.Published,
        IReadOnlyList<DayPeriod>? hours = null, IReadOnlyList<SpaceSeed>? spaces = null, bool withRates = true) =>
        SeedAtAsync(null, km, name, status, hours, spaces, withRates);

    private async Task<TestParking> SeedAtAsync(Guid? owner, double km, string name, ParkingStatus status = ParkingStatus.Published,
        IReadOnlyList<DayPeriod>? hours = null, IReadOnlyList<SpaceSeed>? spaces = null, bool withRates = true) =>
        await _api.SeedBookingParkingAsync(
            owner ?? await _api.SeedOwnerAsync(), status, name, _lat + (km * OneKmLatitude), _lng, hours, spaces: spaces, withRates: withRates);

    private async Task<SearchResponse> SearchAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SearchResponse>())!;
    }

    [Fact]
    public async Task Only_published_parkings_open_for_the_whole_slot_are_listed_nearest_first()
    {
        var far = await SeedAtAsync(3, "Far");
        var near = await SeedAtAsync(1, "Near");
        await SeedAtAsync(0.5, "Draft", ParkingStatus.Draft);
        await SeedAtAsync(0.5, "Archived", ParkingStatus.Archived);
        await SeedAtAsync(0.5, "Closed on Tuesday", hours: [new DayPeriod(0, new TimeOnly(7, 0), new TimeOnly(22, 0))]);
        await SeedAtAsync(7, "Outside 5 km");

        var result = await SearchAsync(await DriverAsync(), Url());

        Assert.Equal([near.Id, far.Id], result.Results.Select(r => r.Id));
        Assert.False(result.More);
        var first = result.Results[0];
        Assert.InRange(first.DistanceKm!.Value, 0.95, 1.05);
        // 005: every type is rated 2,000 TND/h (seeding), so the 2 h slot costs 4,000 TND for all of them.
        Assert.Equal((9, false, true, PriceNote.Price, 4000, false),
            (first.FreeSpaces, first.Full, first.AlwaysOpen, first.PriceNote, first.PriceFromMillimes, first.PriceVaries));
    }

    [Fact]
    public async Task The_radius_widens_the_search_to_10_km()
    {
        var seven = await SeedAtAsync(7, "Seven");

        Assert.DoesNotContain((await SearchAsync(await DriverAsync(), Url(radius: 5))).Results, r => r.Id == seven.Id);
        Assert.Contains((await SearchAsync(await DriverAsync(), Url(radius: 10))).Results, r => r.Id == seven.Id);
    }

    [Fact]
    public async Task Free_counts_subtract_overlapping_bookings_and_out_of_service_spaces()
    {
        var parking = await SeedAtAsync(1, "Counted");
        var driver = await _api.SeedDriverAsync(plates: ["111TU1111"]);
        await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 9), Utc(1, 11)); // overlaps 10–12
        await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(1, 11, 30), Utc(1, 13));
        await _api.SeedBookingAsync(parking, parking.Space("A03"), driver, Utc(1, 8), Utc(1, 10)); // ends at 10: touching
        await _api.SeedBookingAsync(parking, parking.Space("A04"), driver, Utc(1, 10), Utc(1, 12), BookingState.Cancelled);

        var result = await SearchAsync(await DriverAsync(), Url());

        // 10 spaces, 1 out of service, 2 overlapping active bookings.
        Assert.Equal(7, Assert.Single(result.Results).FreeSpaces);
    }

    [Fact]
    public async Task A_full_parking_is_listed_last_as_full()
    {
        var full = await SeedAtAsync(0.5, "Full", spaces: [new SpaceSeed("A01")]);
        var other = await SeedAtAsync(2, "Other");
        var driver = await _api.SeedDriverAsync(plates: ["222TU2222"]);
        await _api.SeedBookingAsync(full, full.Space("A01"), driver, Utc(1, 9), Utc(1, 13));

        var result = await SearchAsync(await DriverAsync(), Url());

        Assert.Equal([other.Id, full.Id], result.Results.Select(r => r.Id));
        Assert.True(result.Results[1].Full);
        Assert.Equal(0, result.Results[1].FreeSpaces);
    }

    [Fact]
    public async Task A_period_after_midnight_is_found_for_a_slot_across_midnight()
    {
        // Friday 18:00–02:00 (Friday is 18 December 2026).
        var friday = await SeedAtAsync(1, "Friday night", hours: [new DayPeriod(4, new TimeOnly(18, 0), new TimeOnly(2, 0))]);
        var client = await DriverAsync();

        Assert.Contains((await SearchAsync(client, Url(("2026-12-18", "23:00", "2026-12-19", "01:30")))).Results, r => r.Id == friday.Id);
        Assert.DoesNotContain((await SearchAsync(client, Url(("2026-12-18", "01:00", "2026-12-18", "03:00")))).Results, r => r.Id == friday.Id);
    }

    [Fact]
    public async Task At_most_20_parkings_are_listed_and_more_is_said()
    {
        var owner = await _api.SeedOwnerAsync();
        for (var i = 0; i < 21; i++)
        {
            await SeedAtAsync(owner, 0.1 + (i * 0.1), $"P{i:00}", spaces: [new SpaceSeed("A01")]);
        }

        var result = await SearchAsync(await DriverAsync(), Url());

        Assert.Equal(20, result.Results.Count);
        Assert.True(result.More);
        Assert.Equal("P00", result.Results[0].Name);
    }

    [Theory]
    [InlineData("2026-12-14", "11:00", "2026-12-14", "13:00", BookingProblemTypes.SlotPast)]
    [InlineData("2027-01-14", "10:00", "2027-01-14", "12:00", BookingProblemTypes.SlotTooFar)]
    [InlineData("2026-12-15", "10:00", "2026-12-16", "10:15", BookingProblemTypes.SlotTooLong)]
    [InlineData("2026-12-15", "10:00", "2026-12-15", "10:00", ProblemTypes.Validation)]
    [InlineData("2026-12-15", "10:10", "2026-12-15", "12:00", ProblemTypes.Validation)]
    [InlineData("15/12/2026", "10:00", "2026-12-15", "12:00", ProblemTypes.Validation)]
    public async Task Refused_slots_say_why(string startDate, string start, string endDate, string end, string type)
    {
        var response = await (await DriverAsync()).GetAsync(Url((startDate, start, endDate, end)));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, type);
    }

    [Theory]
    [InlineData("&radiusKm=3")]
    [InlineData("&lat=95&lng=10")]
    [InlineData("&lat=36.8")]
    public async Task A_wrong_radius_or_place_is_refused(string extra)
    {
        var response = await (await DriverAsync()).GetAsync("/api/bookings/search?" + SlotQuery(Tomorrow) + extra);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, ProblemTypes.Validation);
    }

    // ---- 007 US3 (T026): free PMR spaces and « Recommandé » ----

    [Fact]
    public async Task Each_result_counts_its_free_pmr_spaces_and_the_nearest_is_recommended()
    {
        var near = await SeedAtAsync(1, "Near");
        await SeedAtAsync(3, "Far");
        var driver = await _api.SeedDriverAsync(plates: ["777TU7777"]);
        await _api.SeedBookingAsync(near, near.Space("A07"), driver, Utc(1, 9), Utc(1, 13)); // one of its 2 PMR spaces

        var result = await SearchAsync(await DriverAsync(), Url());

        Assert.Equal([1, 2], result.Results.Select(r => r.FreePmrSpaces));
        Assert.Equal(new Recommendation(near.Id, AssistRules.ReasonNearest, false), result.Recommended);
    }

    [Fact]
    public async Task With_pmr_a_parking_with_a_free_pmr_space_wins_over_a_nearer_one()
    {
        await SeedAtAsync(1, "Near, no PMR", spaces: [new SpaceSeed("A01"), new SpaceSeed("A02")]);
        var pmr = await SeedAtAsync(3, "Far with PMR");

        var result = await SearchAsync(await DriverAsync(), Url() + "&pmr=true");

        Assert.Equal(new Recommendation(pmr.Id, AssistRules.ReasonNearest, true), result.Recommended);
    }

    // ---- 005 US2 (T024): « Recommandé » skips parkings without rates ----

    [Fact]
    public async Task A_parking_without_rates_is_listed_with_no_price_but_never_recommended()
    {
        var unrated = await SeedAtAsync(1, "Nearest, no rates", withRates: false);
        var near = await SeedAtAsync(2, "Near");
        await SeedAtAsync(3, "Far");

        var result = await SearchAsync(await DriverAsync(), Url());

        var first = result.Results[0];
        Assert.Equal((unrated.Id, PriceNote.RatesNotSet, (int?)null, false), (first.Id, first.PriceNote, first.PriceFromMillimes, first.PriceVaries));
        Assert.Equal(9, first.FreeSpaces); // still listed and visible
        Assert.Equal(new Recommendation(near.Id, AssistRules.ReasonNearest, false), result.Recommended);
    }

    [Fact]
    public async Task Without_two_rated_parkings_with_free_spaces_nothing_is_recommended()
    {
        await SeedAtAsync(1, "No rates", withRates: false);
        await SeedAtAsync(2, "Rated");

        Assert.Null((await SearchAsync(await DriverAsync(), Url())).Recommended);
    }

    [Fact]
    public async Task A_single_parking_with_free_spaces_is_not_recommended()
    {
        await SeedAtAsync(1, "Alone");

        Assert.Null((await SearchAsync(await DriverAsync(), Url())).Recommended);
    }

    [Fact]
    public async Task A_wrong_pmr_value_is_refused()
    {
        var response = await (await DriverAsync()).GetAsync(Url() + "&pmr=maybe");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, ProblemTypes.Validation);
    }

    [Fact]
    public async Task Without_a_place_the_list_is_sorted_by_name_with_no_distance()
    {
        await SeedAtAsync(1, "Zz place-free check");

        var result = await SearchAsync(await DriverAsync(), Url(place: false));

        Assert.All(result.Results, r => Assert.Null(r.DistanceKm));
        var open = result.Results.Where(r => !r.Full).Select(r => r.Name).ToList();
        Assert.Equal(open.Order(StringComparer.CurrentCulture), open);
    }
}
