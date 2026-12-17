using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Payments;

/// <summary>
/// 005 US2 (T022; FR-005, FR-007–FR-010): what the Driver sees and pays for a slot. M2's search, parking page
/// and booking read rates and prices through M3 only: the price of a slot in 15-minute steps (« à partir de »
/// when the free types differ), « Tarifs non définis » for a parking or a type without a rate (clarification Q1,
/// refused with <c>409 rates_not_set</c>), and a price fixed when the booking is made, whatever the Owner does
/// to the rate afterwards. "Now" is Monday 12:00 in Tunis; slots are on Tuesday 15 December.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PricingTests : IDisposable
{
    private static readonly (string, string, string, string) NineToTenThirty = ("2026-12-15", "09:00", "2026-12-15", "10:30");
    private static readonly (string, string, string, string) OneHourFortyFive = ("2026-12-15", "10:00", "2026-12-15", "11:45");
    private static readonly (string, string, string, string) Overnight = ("2026-12-15", "22:00", "2026-12-16", "01:30");
    private static readonly (string, string, string, string) OneQuarter = ("2026-12-15", "10:00", "2026-12-15", "10:15");
    private static readonly (string, string, string, string) Afternoon = ("2026-12-15", "13:00", "2026-12-15", "15:00");

    private static int _points;

    private readonly ParkinyApiFactory _api;
    private readonly double _lat;
    private readonly double _lng;

    public PricingTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);

        // A search point of its own (the database is shared): far from the other test classes' points.
        var n = Interlocked.Increment(ref _points);
        _lat = 31.0 + ((n % 20) * 0.3);
        _lng = 3.0 + ((n / 20) * 0.4);
    }

    public void Dispose() => _api.Dispose();

    private async Task<TestParking> SeedAsync(Guid owner, double km = 0, string name = "Parking Prix", bool withRates = false, IReadOnlyList<SpaceSeed>? spaces = null) =>
        await _api.SeedBookingParkingAsync(owner, name: name, latitude: _lat + (km * OneKmLatitude), longitude: _lng, spaces: spaces, withRates: withRates);

    private async Task<(TestParking Parking, Guid Owner, SeededDriver Driver, HttpClient Client)> ArrangeAsync(
        params (SpaceType Type, int Hourly)[] rates)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await SeedAsync(owner);
        if (rates.Length > 0)
        {
            await _api.SeedRatesAsync(parking, rates);
        }

        var driver = await _api.SeedDriverAsync(plates: ["123TU4567"]);
        return (parking, owner, driver, _api.CreateUserClient(driver.Id));
    }

    private async Task<ParkingResult> SearchOneAsync(HttpClient client, Guid parkingId, (string, string, string, string)? slot = null)
    {
        var url = "/api/bookings/search?" + SlotQuery(slot ?? Tomorrow)
            + string.Create(CultureInfo.InvariantCulture, $"&lat={_lat}&lng={_lng}&radiusKm=5");
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SearchResponse>())!.Results.Single(r => r.Id == parkingId);
    }

    private static async Task<ParkingAvailability> PageAsync(HttpClient client, Guid parkingId, (string, string, string, string)? slot = null)
    {
        var response = await client.GetAsync($"/api/bookings/parkings/{parkingId}?{SlotQuery(slot ?? Tomorrow)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ParkingAvailability>())!;
    }

    private static Task<HttpResponseMessage> BookAsync(HttpClient client, CreateBookingRequest request) =>
        client.PostAsJsonAsync("/api/bookings", request);

    private static async Task<BookingDto> BookedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BookingDto>())!;
    }

    // ---- search ----

    [Fact]
    public async Task A_search_result_shows_the_price_of_the_slot()
    {
        var (parking, _, _, client) = await ArrangeAsync((SpaceType.Standard, 2000), (SpaceType.Pmr, 2000), (SpaceType.Electric, 2000));

        var result = await SearchOneAsync(client, parking.Id, NineToTenThirty);

        Assert.Equal((PriceNote.Price, 3000, false), (result.PriceNote, result.PriceFromMillimes, result.PriceVaries)); // 6 quarters × 0,500
    }

    [Fact]
    public async Task Different_rates_show_the_lowest_of_the_free_types_as_from_price()
    {
        var (parking, _, _, client) = await ArrangeAsync((SpaceType.Standard, 2000), (SpaceType.Pmr, 1000), (SpaceType.Electric, 3000));

        var result = await SearchOneAsync(client, parking.Id, NineToTenThirty);

        Assert.Equal((PriceNote.Price, 1500, true), (result.PriceNote, result.PriceFromMillimes, result.PriceVaries));
    }

    [Fact]
    public async Task A_type_with_no_free_space_does_not_lower_the_from_price()
    {
        var (parking, _, driver, client) = await ArrangeAsync((SpaceType.Standard, 2000), (SpaceType.Pmr, 1000));
        foreach (var code in new[] { "A07", "A08" }) // both PMR spaces taken for the slot
        {
            await _api.SeedBookingAsync(parking, parking.Space(code), driver, Utc(1, 9), Utc(1, 11));
        }

        var result = await SearchOneAsync(client, parking.Id, NineToTenThirty);

        Assert.Equal((3000, false), (result.PriceFromMillimes, result.PriceVaries)); // Pmr (1,000) has no free space
    }

    [Fact]
    public async Task A_parking_without_any_rate_is_listed_with_no_price()
    {
        var (parking, _, _, client) = await ArrangeAsync();

        var result = await SearchOneAsync(client, parking.Id);

        Assert.Equal((PriceNote.RatesNotSet, (int?)null, false, 9), (result.PriceNote, result.PriceFromMillimes, result.PriceVaries, result.FreeSpaces));
    }

    [Fact]
    public async Task Partial_rates_show_the_price_of_the_rated_types()
    {
        var (parking, _, _, client) = await ArrangeAsync((SpaceType.Pmr, 1000));

        var result = await SearchOneAsync(client, parking.Id);

        Assert.Equal((PriceNote.Price, 2000, false), (result.PriceNote, result.PriceFromMillimes, result.PriceVaries));
    }

    // ---- the parking page ----

    [Fact]
    public async Task The_page_prices_each_type_and_makes_the_spaces_of_an_unrated_type_unavailable()
    {
        var (parking, _, _, client) = await ArrangeAsync((SpaceType.Standard, 2000)); // Pmr and Electric unrated (Q1)

        var page = await PageAsync(client, parking.Id);

        Assert.Equal(PriceNote.Price, page.PriceNote);
        Assert.Equal(
            new Dictionary<SpaceType, int?> { [SpaceType.Standard] = 4000, [SpaceType.Pmr] = null, [SpaceType.Electric] = null },
            page.Prices);
        var states = page.Levels.Single().Spaces;
        Assert.All(new[] { "A01", "A06" }, code => Assert.Equal(SpaceAvailability.Free, states[parking.Space(code).Id]));
        Assert.All(new[] { "A07", "A08", "A09", "A10" }, code => Assert.Equal(SpaceAvailability.Unavailable, states[parking.Space(code).Id]));
    }

    [Fact]
    public async Task A_parking_without_rates_has_every_space_unavailable()
    {
        var (parking, _, _, client) = await ArrangeAsync();

        var page = await PageAsync(client, parking.Id);

        Assert.Equal(PriceNote.RatesNotSet, page.PriceNote);
        Assert.All(page.Prices!.Values, price => Assert.Null(price));
        Assert.All(page.Levels.Single().Spaces.Values, state => Assert.Equal(SpaceAvailability.Unavailable, state));
    }

    // ---- booking ----

    [Fact]
    public async Task A_booking_carries_the_price_of_its_slot_and_stores_it()
    {
        var (parking, _, driver, client) = await ArrangeAsync((SpaceType.Standard, 2000));

        var booking = await BookedAsync(await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0], OneHourFortyFive)));

        Assert.Equal((PriceNote.Price, 3500), (booking.PriceNote, booking.PriceMillimes)); // 7 quarters × 0,500
        await using var db = _api.Sql.CreatePaymentsDbContext();
        var charge = await db.BookingCharges.SingleAsync(c => c.BookingId == booking.Id);
        Assert.Equal((driver.Id, parking.Id, SpaceType.Standard, 2000, 7, 3500), (charge.DriverId, charge.ParkingId, charge.SpaceType, charge.HourlyMillimes, charge.Quarters, charge.AmountMillimes));

        var mine = (await client.GetFromJsonAsync<MyBookings>("/api/bookings/mine"))!;
        Assert.Equal(3500, mine.Upcoming.Single().PriceMillimes);
        Assert.Equal(3500, (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!.PriceMillimes);
    }

    [Fact]
    public async Task A_slot_over_midnight_is_priced_on_its_whole_duration()
    {
        var (parking, _, driver, client) = await ArrangeAsync((SpaceType.Standard, 2000));

        var booking = await BookedAsync(await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0], Overnight)));

        Assert.Equal(7000, booking.PriceMillimes); // 3 h 30
    }

    [Fact]
    public async Task The_price_is_rounded_to_the_millime_half_up()
    {
        var (parking, _, driver, client) = await ArrangeAsync((SpaceType.Standard, 1002));

        var booking = await BookedAsync(await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0], OneQuarter)));

        Assert.Equal(251, booking.PriceMillimes); // 250,5 → 251
    }

    [Fact]
    public async Task A_rate_change_never_touches_a_booking_already_made_but_prices_the_next_ones()
    {
        var (parking, owner, driver, client) = await ArrangeAsync((SpaceType.Standard, 2000));
        var first = await BookedAsync(await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0])));
        Assert.Equal(4000, first.PriceMillimes);

        var ownerClient = _api.CreateUserClient(owner);
        var saved = await ownerClient.PutAsJsonAsync(
            $"/api/payments/owner/parkings/{parking.Id}/rates",
            new SaveRatesRequest([new RateDto(SpaceType.Standard, 5000)]));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        Assert.Equal(4000, (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{first.Id}"))!.PriceMillimes);
        Assert.Equal(4000, (await client.GetFromJsonAsync<MyBookings>("/api/bookings/mine"))!.Upcoming.Single().PriceMillimes);
        var second = await BookedAsync(await BookAsync(client, Request(parking.Id, parking.Space("A02").Id, driver.VehicleIds[0], Afternoon)));
        Assert.Equal(10_000, second.PriceMillimes);

        // Clearing the rate leaves both bookings as they are, and new ones are refused.
        await ownerClient.PutAsJsonAsync($"/api/payments/owner/parkings/{parking.Id}/rates", new SaveRatesRequest([new RateDto(SpaceType.Standard, null)]));
        Assert.Equal(4000, (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{first.Id}"))!.PriceMillimes);
        Assert.Equal(10_000, (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{second.Id}"))!.PriceMillimes);
    }

    [Fact]
    public async Task A_space_of_an_unrated_type_is_refused_with_rates_not_set_and_nothing_is_stored()
    {
        var (parking, _, driver, client) = await ArrangeAsync((SpaceType.Standard, 2000));

        foreach (var code in new[] { "A07", "A09" }) // PMR (card confirmed, so only the rate can refuse) and electric
        {
            var response = await BookAsync(client, Request(parking.Id, parking.Space(code).Id, driver.VehicleIds[0], pmrCard: true));
            await AssertProblemAsync(response, HttpStatusCode.Conflict, PaymentProblemTypes.RatesNotSet);
        }

        await using var bookings = _api.Sql.CreateBookingsDbContext();
        Assert.False(await bookings.Bookings.AnyAsync(b => b.ParkingId == parking.Id));
        await using var payments = _api.Sql.CreatePaymentsDbContext();
        Assert.False(await payments.BookingCharges.AnyAsync(c => c.ParkingId == parking.Id));
    }

    [Fact]
    public async Task A_parking_without_rates_can_not_be_booked_even_with_pick_for_me()
    {
        var (parking, _, driver, client) = await ArrangeAsync();

        await AssertProblemAsync(
            await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0])), HttpStatusCode.Conflict, PaymentProblemTypes.RatesNotSet);
        await AssertProblemAsync(
            await BookAsync(client, Request(parking.Id, null, driver.VehicleIds[0], pickForMe: true)), HttpStatusCode.Conflict, PaymentProblemTypes.RatesNotSet);
    }

    [Fact]
    public async Task Pick_for_me_only_chooses_among_the_rated_types()
    {
        // Electric A01 comes first by code but has no rate: the pick must skip it for Standard A02.
        var owner = await _api.SeedOwnerAsync();
        var parking = await SeedAsync(owner, spaces: [new("A01", SpaceType.Electric), new("A02"), new("A03", SpaceType.Pmr)]);
        await _api.SeedRatesAsync(parking, (SpaceType.Standard, 2000));
        var driver = await _api.SeedDriverAsync(plates: ["123TU4567"]);
        var client = _api.CreateUserClient(driver.Id);

        var booking = await BookedAsync(await BookAsync(client, Request(parking.Id, null, driver.VehicleIds[0], pickForMe: true)));

        Assert.Equal(("A02", 4000), (booking.SpaceCode, booking.PriceMillimes));

        // « Place PMR » with no rate for PMR: nothing to pick, and the reason is the missing rate.
        var other = await _api.SeedDriverAsync(plates: ["222TU2222"]);
        await AssertProblemAsync(
            await BookAsync(_api.CreateUserClient(other.Id), Request(parking.Id, null, other.VehicleIds[0], pickForMe: true, pmr: true, pmrCard: true)),
            HttpStatusCode.Conflict,
            PaymentProblemTypes.RatesNotSet);
    }

    [Fact]
    public async Task Pick_for_me_with_no_space_left_still_says_no_space_fits()
    {
        var (parking, _, driver, client) = await ArrangeAsync((SpaceType.Standard, 2000));
        var other = await _api.SeedDriverAsync(plates: ["333TU3333"]);
        // Every non-PMR space is taken, the unrated electric one included: nothing would fit even with a rate.
        foreach (var code in new[] { "A01", "A02", "A03", "A04", "A05", "A06", "A09" })
        {
            await _api.SeedBookingAsync(parking, parking.Space(code), other, Utc(1, 9), Utc(1, 13));
        }

        await AssertProblemAsync(
            await BookAsync(client, Request(parking.Id, null, driver.VehicleIds[0], pickForMe: true)), HttpStatusCode.Conflict, BookingProblemTypes.NoSpaceFits);
    }
}
