using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// <c>POST /api/bookings</c> and <c>GET /api/bookings/parkings/{id}</c> (004 T030, US2; FR-006–FR-015,
/// FR-009a): a booking and each refusal of contracts/api.md, at a fixed "now" (Monday 12:00).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BookingEndpointsTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public BookingEndpointsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private async Task<(TestParking Parking, SeededDriver Driver, HttpClient Client)> ArrangeAsync(
        IReadOnlyList<DayPeriod>? hours = null, ParkingStatus status = ParkingStatus.Published, params string[] plates)
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), status, openingPeriods: hours);
        var driver = await _api.SeedDriverAsync(plates: plates.Length == 0 ? ["123TU4567"] : plates);
        return (parking, driver, _api.CreateUserClient(driver.Id));
    }

    private static Task<HttpResponseMessage> BookAsync(HttpClient client, CreateBookingRequest request) =>
        client.PostAsJsonAsync("/api/bookings", request);

    [Fact]
    public async Task A_free_space_is_booked_with_its_code_and_copies()
    {
        var (parking, driver, client) = await ArrangeAsync();

        var response = await BookAsync(client, Request(parking.Id, parking.Space("A02").Id, driver.VehicleIds[0]));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var booking = (await response.Content.ReadFromJsonAsync<BookingDto>())!;
        // 005 (D10): a new booking is held for payment; it becomes « À venir » once paid (PaymentFlowTests).
        Assert.Equal(("A02", "Niveau 0", "123TU4567", "2026-12-15T10:00", "2026-12-15T12:00", BookingStatus.AwaitingPayment),
            (booking.SpaceCode, booking.LevelName, booking.Plate, booking.StartLocal, booking.EndLocal, booking.Status));
        Assert.Equal(Utc(1, 10), booking.StartUtc);
        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{5}-[0-9A-HJKMNP-TV-Z]{5}$", booking.Code);
        Assert.Equal((parking.Id, "Parking Lac 1"), (booking.Parking.Id, booking.Parking.Name));
        Assert.Equal((PriceNote.Price, 4000), (booking.PriceNote, booking.PriceMillimes)); // 2 h at 2,000 TND/h (005)
        Assert.Equal($"/api/bookings/{booking.Id}", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task The_page_shows_each_space_free_taken_or_unavailable_for_the_slot()
    {
        var (parking, driver, client) = await ArrangeAsync();
        await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 11), Utc(1, 13));

        var response = await client.GetAsync($"/api/bookings/parkings/{parking.Id}?{SlotQuery(Tomorrow)}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = (await response.Content.ReadFromJsonAsync<ParkingAvailability>())!;
        var level = Assert.Single(page.Levels);
        Assert.Equal(SpaceAvailability.Taken, level.Spaces[parking.Space("A01").Id]);
        Assert.Equal(SpaceAvailability.Unavailable, level.Spaces[parking.Space("A10").Id]);
        Assert.Equal(SpaceAvailability.Free, level.Spaces[parking.Space("A02").Id]);
        Assert.Equal(10, level.Layout.Spaces.Count);
        Assert.True(page.OpenForSlot);
    }

    [Theory]
    [InlineData(ParkingStatus.Draft)]
    [InlineData(ParkingStatus.Archived)]
    public async Task The_page_of_an_unpublished_parking_is_not_found(ParkingStatus status)
    {
        var (parking, _, client) = await ArrangeAsync(status: status);

        var response = await client.GetAsync($"/api/bookings/parkings/{parking.Id}?{SlotQuery(Tomorrow)}");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, ProblemTypes.NotFound);
    }

    [Fact]
    public async Task A_space_booked_for_an_overlapping_slot_is_taken()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var other = await _api.SeedDriverAsync(plates: ["999TU9999"]);
        await _api.SeedBookingAsync(parking, parking.Space("A01"), other, Utc(1, 11), Utc(1, 13));

        var response = await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0]));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, BookingProblemTypes.SpaceTaken);
    }

    [Fact]
    public async Task Touching_slots_and_cancelled_bookings_leave_the_space_free()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var other = await _api.SeedDriverAsync(plates: ["999TU9999"]);
        await _api.SeedBookingAsync(parking, parking.Space("A01"), other, Utc(1, 8), Utc(1, 10));
        await _api.SeedBookingAsync(parking, parking.Space("A01"), other, Utc(1, 10), Utc(1, 12), BookingState.Cancelled);

        var response = await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0]));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task An_out_of_service_or_unknown_space_is_unavailable()
    {
        var (parking, driver, client) = await ArrangeAsync();

        await AssertProblemAsync(
            await BookAsync(client, Request(parking.Id, parking.Space("A10").Id, driver.VehicleIds[0])),
            HttpStatusCode.Conflict, BookingProblemTypes.SpaceUnavailable);
        await AssertProblemAsync(
            await BookAsync(client, Request(parking.Id, Guid.NewGuid(), driver.VehicleIds[0])),
            HttpStatusCode.Conflict, BookingProblemTypes.SpaceUnavailable);
    }

    [Fact]
    public async Task A_vehicle_with_an_overlapping_booking_anywhere_is_busy()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var elsewhere = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), name: "Elsewhere");
        await _api.SeedBookingAsync(elsewhere, elsewhere.Space("A01"), driver, Utc(1, 11), Utc(1, 12));

        var response = await BookAsync(client, Request(parking.Id, parking.Space("A02").Id, driver.VehicleIds[0]));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, BookingProblemTypes.VehicleBusy);
    }

    [Fact]
    public async Task A_fourth_upcoming_or_current_booking_is_refused_until_one_is_cancelled()
    {
        var (parking, driver, client) = await ArrangeAsync(plates: ["111TU1", "222TU2", "333TU3", "444TU4"]);
        await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 11), Utc(0, 13), vehicle: 0); // current
        await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(2, 10), Utc(2, 11), vehicle: 1);
        var third = await _api.SeedBookingAsync(parking, parking.Space("A03"), driver, Utc(3, 10), Utc(3, 11), vehicle: 2);
        await _api.SeedBookingAsync(parking, parking.Space("A04"), driver, Utc(-1, 10), Utc(-1, 11), vehicle: 3); // ended: doesn't count
        var request = Request(parking.Id, parking.Space("A05").Id, driver.VehicleIds[3]);

        await AssertProblemAsync(await BookAsync(client, request), HttpStatusCode.Conflict, BookingProblemTypes.BookingLimit);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/bookings/{third.Id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await BookAsync(client, request)).StatusCode);
    }

    [Fact]
    public async Task A_slot_outside_the_opening_hours_is_refused()
    {
        // Open Tuesday 11:00–20:00 only: 10:00–12:00 starts before the opening.
        var (parking, driver, client) = await ArrangeAsync(hours: [new DayPeriod(1, new TimeOnly(11, 0), new TimeOnly(20, 0))]);

        var response = await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0]));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, BookingProblemTypes.OutsideOpeningHours);
    }

    [Theory]
    [InlineData(ParkingStatus.Draft)]
    [InlineData(ParkingStatus.Archived)]
    public async Task A_parking_no_longer_published_is_unavailable(ParkingStatus status)
    {
        var (parking, driver, client) = await ArrangeAsync(status: status);

        var response = await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0]));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, BookingProblemTypes.ParkingUnavailable);
    }

    [Theory]
    [InlineData("2026-12-14", "11:00", "2026-12-14", "13:00", BookingProblemTypes.SlotPast)]
    [InlineData("2027-01-14", "10:00", "2027-01-14", "12:00", BookingProblemTypes.SlotTooFar)]
    [InlineData("2026-12-15", "10:00", "2026-12-16", "10:15", BookingProblemTypes.SlotTooLong)]
    [InlineData("2026-12-15", "10:00", "2026-12-15", "10:00", ProblemTypes.Validation)]
    public async Task Refused_slots_say_why(string startDate, string start, string endDate, string end, string type)
    {
        var (parking, driver, client) = await ArrangeAsync();

        var response = await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0], (startDate, start, endDate, end)));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, type);
    }

    [Fact]
    public async Task A_24_hour_booking_with_the_next_day_as_end_date_is_accepted()
    {
        var (parking, driver, client) = await ArrangeAsync();

        var response = await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0], ("2026-12-15", "10:00", "2026-12-16", "10:00")));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task A_pmr_space_needs_the_card_box_and_records_it()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var pmr = parking.Space("A07").Id;

        await AssertProblemAsync(await BookAsync(client, Request(parking.Id, pmr, driver.VehicleIds[0])),
            HttpStatusCode.Conflict, BookingProblemTypes.PmrCardRequired);

        var response = await BookAsync(client, Request(parking.Id, pmr, driver.VehicleIds[0], pmrCard: true));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<BookingDto>())!.Id;
        await using var db = _sql.CreateBookingsDbContext();
        Assert.True((await db.Bookings.SingleAsync(b => b.Id == id)).PmrCardConfirmed);
    }

    [Fact]
    public async Task An_electric_space_is_open_to_any_vehicle_with_no_extra_step()
    {
        var (parking, driver, client) = await ArrangeAsync();

        var response = await BookAsync(client, Request(parking.Id, parking.Space("A09").Id, driver.VehicleIds[0]));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Pick_for_me_takes_the_first_free_standard_space_in_level_then_code_order()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var other = await _api.SeedDriverAsync(plates: ["999TU9999"]);
        await _api.SeedBookingAsync(parking, parking.Space("A01"), other, Utc(1, 9), Utc(1, 11));

        var response = await BookAsync(client, Request(parking.Id, null, driver.VehicleIds[0], pickForMe: true));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("A02", (await response.Content.ReadFromJsonAsync<BookingDto>())!.SpaceCode);
    }

    [Fact]
    public async Task Pick_for_me_tries_the_named_space_first_and_falls_back_when_it_was_taken()
    {
        var (parking, driver, client) = await ArrangeAsync();

        var named = await BookAsync(client, Request(parking.Id, parking.Space("A05").Id, driver.VehicleIds[0], pickForMe: true));
        Assert.Equal("A05", (await named.Content.ReadFromJsonAsync<BookingDto>())!.SpaceCode);

        var second = await _api.SeedDriverAsync(plates: ["555TU5555"]);
        var taken = await BookAsync(_api.CreateUserClient(second.Id), Request(parking.Id, parking.Space("A05").Id, second.VehicleIds[0], pickForMe: true));
        Assert.Equal(HttpStatusCode.Created, taken.StatusCode);
        Assert.Equal("A01", (await taken.Content.ReadFromJsonAsync<BookingDto>())!.SpaceCode);
    }

    [Fact]
    public async Task Pick_for_me_never_picks_pmr_unless_asked()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(),
            spaces: [new SpaceSeed("A01", SpaceType.Pmr), new SpaceSeed("A02")]);
        var driver = await _api.SeedDriverAsync(plates: ["123TU4567", "765TU4321"]);
        var other = await _api.SeedDriverAsync(plates: ["999TU9999"]);
        await _api.SeedBookingAsync(parking, parking.Space("A02"), other, Utc(1, 9), Utc(1, 13));
        var client = _api.CreateUserClient(driver.Id);

        await AssertProblemAsync(await BookAsync(client, Request(parking.Id, null, driver.VehicleIds[0], pickForMe: true)),
            HttpStatusCode.Conflict, BookingProblemTypes.NoSpaceFits);
        await AssertProblemAsync(await BookAsync(client, Request(parking.Id, null, driver.VehicleIds[0], pickForMe: true, pmr: true)),
            HttpStatusCode.Conflict, BookingProblemTypes.PmrCardRequired);

        var response = await BookAsync(client, Request(parking.Id, null, driver.VehicleIds[0], pickForMe: true, pmr: true, pmrCard: true));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("A01", (await response.Content.ReadFromJsonAsync<BookingDto>())!.SpaceCode);
    }

    [Fact]
    public async Task Another_drivers_vehicle_or_no_space_is_a_validation_error()
    {
        var (parking, _, client) = await ArrangeAsync();
        var other = await _api.SeedDriverAsync(plates: ["999TU9999"]);

        await AssertProblemAsync(await BookAsync(client, Request(parking.Id, parking.Space("A01").Id, other.VehicleIds[0])),
            HttpStatusCode.BadRequest, ProblemTypes.Validation);
        await AssertProblemAsync(await BookAsync(client, Request(parking.Id, null, other.VehicleIds[0])),
            HttpStatusCode.BadRequest, ProblemTypes.Validation);
    }

    [Fact]
    public async Task An_unknown_parking_is_not_found()
    {
        var (_, driver, client) = await ArrangeAsync();

        await AssertProblemAsync(await BookAsync(client, Request(Guid.NewGuid(), Guid.NewGuid(), driver.VehicleIds[0])),
            HttpStatusCode.NotFound, ProblemTypes.NotFound);
    }

    [Fact]
    public async Task The_eleventh_booking_request_in_a_minute_is_too_many()
    {
        var (_, _, client) = await ArrangeAsync();
        var invalid = new CreateBookingRequest(Guid.NewGuid(), null, false, false, Guid.NewGuid(), "", "", "", "", false);

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await BookAsync(client, invalid)).StatusCode);
        }

        await AssertProblemAsync(await BookAsync(client, invalid), HttpStatusCode.TooManyRequests, BookingProblemTypes.TooManyRequests);
    }
}
