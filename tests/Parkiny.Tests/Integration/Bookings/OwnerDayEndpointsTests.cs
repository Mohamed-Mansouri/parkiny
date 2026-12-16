using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// The Owner's day view and cancel (004 T050, US5; FR-021, FR-021a): the day's bookings of the Owner's
/// parkings only, grouped by parking and ordered by start, a booking across midnight on both days, the
/// parking filter, Driver names without contact details; cancelling an upcoming booking with a required
/// reason the Driver then sees. Now is Monday 12:00 in Tunis.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class OwnerDayEndpointsTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public OwnerDayEndpointsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private static string Day(int day) => new DateOnly(2026, 12, 14).AddDays(day).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task The_day_lists_the_owners_bookings_by_parking_and_start()
    {
        var owner = await _api.SeedOwnerAsync();
        var lac1 = await _api.SeedBookingParkingAsync(owner, name: "Parking Lac 1");
        var lac2 = await _api.SeedBookingParkingAsync(owner, name: "Parking Lac 2");
        var foreign = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), name: "Parking Autre");
        var driver = await _api.SeedDriverAsync("Salma Ben Ali", plates: ["111TU1"]);

        var late = await _api.SeedBookingAsync(lac1, lac1.Space("A02"), driver, Utc(0, 16), Utc(0, 18));
        var early = await _api.SeedBookingAsync(lac1, lac1.Space("A05"), driver, Utc(0, 8), Utc(0, 10), BookingState.CheckedIn, plate: "111TU1");
        var sameStart = await _api.SeedBookingAsync(lac1, lac1.Space("A01"), driver, Utc(0, 16), Utc(0, 17), BookingState.Cancelled);
        var night = await _api.SeedBookingAsync(lac2, lac2.Space("A01"), driver, Utc(0, 23), Utc(1, 1, 30));
        await _api.SeedBookingAsync(lac1, lac1.Space("A03"), driver, Utc(1, 10), Utc(1, 11)); // tomorrow
        await _api.SeedBookingAsync(foreign, foreign.Space("A01"), driver, Utc(0, 10), Utc(0, 11));

        var response = await _api.CreateUserClient(owner).GetAsync($"/api/bookings/owner/day?date={Day(0)}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("email", text, StringComparison.OrdinalIgnoreCase);
        var day = (await response.Content.ReadFromJsonAsync<List<OwnerDayParking>>())!;
        Assert.Equal(["Parking Lac 1", "Parking Lac 2"], day.Select(g => g.Parking.Name));
        Assert.Equal([early.Id, sameStart.Id, late.Id], day[0].Bookings.Select(b => b.Id));
        Assert.Equal([BookingStatus.Ended, BookingStatus.Cancelled, BookingStatus.Upcoming], day[0].Bookings.Select(b => b.Status));
        Assert.Equal([night.Id], day[1].Bookings.Select(b => b.Id));
        Assert.Equal(("Salma Ben Ali", "111TU1"), (day[0].Bookings[0].DriverName, day[0].Bookings[0].Plate));
    }

    [Fact]
    public async Task A_booking_across_midnight_is_on_both_days_and_the_filter_keeps_one_parking()
    {
        var owner = await _api.SeedOwnerAsync();
        var lac1 = await _api.SeedBookingParkingAsync(owner, name: "Parking Lac 1");
        var lac2 = await _api.SeedBookingParkingAsync(owner, name: "Parking Lac 2");
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        var night = await _api.SeedBookingAsync(lac2, lac2.Space("A01"), driver, Utc(0, 23), Utc(1, 1, 30));
        await _api.SeedBookingAsync(lac1, lac1.Space("A01"), driver, Utc(1, 9), Utc(1, 10));
        var client = _api.CreateUserClient(owner);

        var monday = (await client.GetFromJsonAsync<List<OwnerDayParking>>($"/api/bookings/owner/day?date={Day(0)}"))!;
        var tuesday = (await client.GetFromJsonAsync<List<OwnerDayParking>>($"/api/bookings/owner/day?date={Day(1)}"))!;
        var filtered = (await client.GetFromJsonAsync<List<OwnerDayParking>>($"/api/bookings/owner/day?date={Day(1)}&parkingId={lac2.Id}"))!;

        Assert.Equal([night.Id], monday.SelectMany(g => g.Bookings).Select(b => b.Id));
        Assert.Equal(["Parking Lac 1", "Parking Lac 2"], tuesday.Select(g => g.Parking.Name));
        Assert.Equal([night.Id], filtered.Single().Bookings.Select(b => b.Id));
        Assert.Empty((await client.GetFromJsonAsync<List<OwnerDayParking>>($"/api/bookings/owner/day?date={Day(5)}"))!);
    }

    [Fact]
    public async Task The_filter_on_another_owners_parking_shows_nothing()
    {
        var owner = await _api.SeedOwnerAsync();
        var foreign = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        await _api.SeedBookingAsync(foreign, foreign.Space("A01"), driver, Utc(0, 13), Utc(0, 14));

        var day = await _api.CreateUserClient(owner).GetFromJsonAsync<List<OwnerDayParking>>($"/api/bookings/owner/day?date={Day(0)}&parkingId={foreign.Id}");

        Assert.Empty(day!);
    }

    [Theory]
    [InlineData("date=")]
    [InlineData("date=14/12/2026")]
    [InlineData("date=2026-12-14&parkingId=abc")]
    public async Task A_bad_day_or_parking_is_a_validation_problem(string query) =>
        await AssertProblemAsync(
            await _api.CreateUserClient(await _api.SeedOwnerAsync()).GetAsync($"/api/bookings/owner/day?{query}"),
            HttpStatusCode.BadRequest, ProblemTypes.Validation);

    [Fact]
    public async Task The_filter_lists_the_owners_parkings()
    {
        var owner = await _api.SeedOwnerAsync();
        await _api.SeedBookingParkingAsync(owner, name: "Parking B");
        await _api.SeedBookingParkingAsync(owner, name: "Parking A", status: Parkiny.Shared.ParkingBuilder.ParkingStatus.Draft);
        await _api.SeedBookingParkingAsync(owner, name: "Parking Archivé", status: Parkiny.Shared.ParkingBuilder.ParkingStatus.Archived);
        await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), name: "Parking Autre");

        var parkings = (await _api.CreateUserClient(owner).GetFromJsonAsync<List<BookingParking>>("/api/bookings/owner/parkings"))!;

        Assert.Equal(["Parking A", "Parking B"], parkings.Select(p => p.Name).Order());
    }

    [Fact]
    public async Task Cancelling_an_upcoming_booking_with_a_reason_shows_it_to_the_driver()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 12));

        var response = await _api.CreateUserClient(owner).PostAsJsonAsync($"/api/bookings/owner/{booking.Id}/cancel", new OwnerCancelRequest("  Barrière en panne  "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<OwnerBookingDto>())!;
        Assert.Equal((BookingStatus.Cancelled, CancelledBy.Owner, "Barrière en panne"), (dto.Status, dto.CancelledBy, dto.CancelReason));
        var seen = (await _api.CreateUserClient(driver.Id).GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!;
        Assert.Equal((BookingStatus.Cancelled, CancelledBy.Owner, "Barrière en panne"), (seen.Status, seen.CancelledBy, seen.CancelReason));
        await using var db = _sql.CreateBookingsDbContext();
        Assert.NotNull((await db.Bookings.SingleAsync(b => b.Id == booking.Id)).CancelledAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(201)]
    public async Task The_reason_is_required_and_short(object? reason)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 12));
        var text = reason is int length ? new string('x', length) : (string?)reason;

        await AssertProblemAsync(
            await _api.CreateUserClient(owner).PostAsJsonAsync($"/api/bookings/owner/{booking.Id}/cancel", new OwnerCancelRequest(text)),
            HttpStatusCode.BadRequest, ProblemTypes.Validation);
        await using var db = _sql.CreateBookingsDbContext();
        Assert.Equal(BookingState.Confirmed, (await db.Bookings.SingleAsync(b => b.Id == booking.Id)).Status);
    }

    [Theory]
    [InlineData(0, 11, 0, 13, BookingState.Confirmed)] // current
    [InlineData(0, 11, 0, 13, BookingState.CheckedIn)]
    [InlineData(-1, 10, -1, 11, BookingState.Confirmed)] // no-show
    [InlineData(1, 10, 1, 11, BookingState.Cancelled)]
    public async Task Only_upcoming_bookings_can_be_cancelled(int startDay, int startHour, int endDay, int endHour, BookingState state)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(startDay, startHour), Utc(endDay, endHour), state);

        await AssertProblemAsync(
            await _api.CreateUserClient(owner).PostAsJsonAsync($"/api/bookings/owner/{booking.Id}/cancel", new OwnerCancelRequest("Travaux")),
            HttpStatusCode.Conflict, BookingProblemTypes.NotCancellable);
    }

    [Fact]
    public async Task Another_owners_booking_is_not_found_for_cancelling()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: ["111TU1"]);
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 12));
        var other = _api.CreateUserClient(await _api.SeedOwnerAsync());

        await AssertProblemAsync(await other.PostAsJsonAsync($"/api/bookings/owner/{booking.Id}/cancel", new OwnerCancelRequest("Travaux")), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await other.PostAsJsonAsync($"/api/bookings/owner/{Guid.NewGuid()}/cancel", new OwnerCancelRequest("Travaux")), HttpStatusCode.NotFound, ProblemTypes.NotFound);
    }
}
