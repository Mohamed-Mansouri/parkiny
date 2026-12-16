using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// Check-in (004 T044, US4; FR-018–FR-020): the lookup shows the booking and its state, the window opens
/// 15 minutes before the start and closes at the end, one check-in only, a suspended Driver can't be
/// checked in, another Owner's code is "not found", the lookup is limited to 10 per minute. Now is
/// Monday 12:00 in Tunis.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class CheckInEndpointsTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public CheckInEndpointsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private async Task<(TestParking Parking, SeededDriver Driver, HttpClient Owner)> ArrangeAsync(UserStatus driverStatus = UserStatus.Active)
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(owner);
        var driver = await _api.SeedDriverAsync("Salma Ben Ali", driverStatus, "111TU1");
        return (parking, driver, _api.CreateUserClient(owner));
    }

    [Fact]
    public async Task The_lookup_shows_the_booking_without_driver_contact_details()
    {
        var (parking, driver, owner) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A03"), driver, Utc(0, 12, 10), Utc(0, 14), plate: "111TU1");

        var response = await owner.GetAsync($"/api/bookings/owner/checkin/{booking.Code}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("email", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("phone", text, StringComparison.OrdinalIgnoreCase);
        var found = (await response.Content.ReadFromJsonAsync<CheckInLookup>())!;
        Assert.Equal(CheckInState.Open, found.CheckIn);
        Assert.Equal(("A03", "Niveau 0", "111TU1", "Salma Ben Ali"), (found.Booking.SpaceCode, found.Booking.LevelName, found.Booking.Plate, found.Booking.DriverName));
        Assert.Equal(("2026-12-14T12:10", "2026-12-14T14:00"), (found.Booking.StartLocal, found.Booking.EndLocal));
    }

    [Fact]
    public async Task A_typed_code_is_read_without_case_or_dash()
    {
        var (parking, driver, owner) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 12, 10), Utc(0, 14));

        var typed = CheckInCode.Display(booking.Code).ToLowerInvariant();
        var scanned = Uri.EscapeDataString(CheckInCode.QrPrefix + booking.Code); // the QR code's text

        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/bookings/owner/checkin/{typed}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/bookings/owner/checkin/{scanned}")).StatusCode);
    }

    [Fact]
    public async Task Checking_in_inside_the_window_records_who_and_when_once()
    {
        var (parking, driver, owner) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 12, 15), Utc(0, 14));

        var response = await owner.PostAsync($"/api/bookings/owner/checkin/{booking.Code}", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = (await response.Content.ReadFromJsonAsync<OwnerBookingDto>())!;
        Assert.Equal(BookingStatus.CheckedIn, dto.Status);
        Assert.Equal(Now, dto.CheckedInAt);
        await using (var db = _sql.CreateBookingsDbContext())
        {
            var stored = await db.Bookings.SingleAsync(b => b.Id == booking.Id);
            Assert.Equal((BookingState.CheckedIn, parking.OwnerId), (stored.Status, stored.CheckedInBy));
        }

        await AssertProblemAsync(await owner.PostAsync($"/api/bookings/owner/checkin/{booking.Code}", null), HttpStatusCode.Conflict, BookingProblemTypes.AlreadyCheckedIn);
        Assert.Equal(CheckInState.Already, (await owner.GetFromJsonAsync<CheckInLookup>($"/api/bookings/owner/checkin/{booking.Code}"))!.CheckIn);
    }

    [Theory]
    [InlineData(0, 12, 16, 0, 14, BookingState.Confirmed, CheckInState.TooEarly, BookingProblemTypes.CheckInNotOpen)]
    [InlineData(-1, 10, 0, -1, 12, BookingState.Confirmed, CheckInState.Ended, BookingProblemTypes.CheckInClosed)]
    [InlineData(1, 10, 0, 1, 12, BookingState.Cancelled, CheckInState.Cancelled, BookingProblemTypes.BookingCancelled)]
    public async Task Outside_the_window_or_cancelled_the_check_in_is_refused(
        int startDay, int startHour, int startMinute, int endDay, int endHour,
        BookingState state, CheckInState expected, string problem)
    {
        var (parking, driver, owner) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(startDay, startHour, startMinute), Utc(endDay, endHour), state);

        Assert.Equal(expected, (await owner.GetFromJsonAsync<CheckInLookup>($"/api/bookings/owner/checkin/{booking.Code}"))!.CheckIn);
        await AssertProblemAsync(await owner.PostAsync($"/api/bookings/owner/checkin/{booking.Code}", null), HttpStatusCode.Conflict, problem);
        await AssertProblemAsync(await owner.PostAsync($"/api/bookings/owner/{booking.Id}/checkin", null), HttpStatusCode.Conflict, problem);
    }

    [Fact]
    public async Task A_current_booking_can_be_checked_in_from_the_day_view_by_id()
    {
        var (parking, driver, owner) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 11), Utc(0, 13));

        var response = await owner.PostAsync($"/api/bookings/owner/{booking.Id}/checkin", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(BookingStatus.CheckedIn, (await response.Content.ReadFromJsonAsync<OwnerBookingDto>())!.Status);
    }

    [Fact]
    public async Task A_suspended_driver_cannot_be_checked_in()
    {
        var (parking, driver, owner) = await ArrangeAsync(UserStatus.Suspended);
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 12), Utc(0, 14));

        Assert.Equal(CheckInState.DriverSuspended, (await owner.GetFromJsonAsync<CheckInLookup>($"/api/bookings/owner/checkin/{booking.Code}"))!.CheckIn);
        await AssertProblemAsync(await owner.PostAsync($"/api/bookings/owner/checkin/{booking.Code}", null), HttpStatusCode.Conflict, BookingProblemTypes.DriverSuspended);
    }

    [Fact]
    public async Task Another_owners_code_or_an_unknown_code_is_not_found()
    {
        var (parking, driver, _) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(0, 12), Utc(0, 14));
        var other = _api.CreateUserClient(await _api.SeedOwnerAsync());

        await AssertProblemAsync(await other.GetAsync($"/api/bookings/owner/checkin/{booking.Code}"), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await other.PostAsync($"/api/bookings/owner/checkin/{booking.Code}", null), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await other.PostAsync($"/api/bookings/owner/{booking.Id}/checkin", null), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await other.GetAsync("/api/bookings/owner/checkin/ZZZZZZZZZZ"), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await other.GetAsync("/api/bookings/owner/checkin/not-a-code"), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await using var db = _sql.CreateBookingsDbContext();
        Assert.Equal(BookingState.Confirmed, (await db.Bookings.SingleAsync(b => b.Id == booking.Id)).Status);
    }

    [Fact]
    public async Task The_lookup_is_limited_to_ten_a_minute_per_owner()
    {
        var (_, _, owner) = await ArrangeAsync();

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/bookings/owner/checkin/ZZZZZZZZZZ")).StatusCode);
        }

        await AssertProblemAsync(await owner.GetAsync("/api/bookings/owner/checkin/ZZZZZZZZZZ"), HttpStatusCode.TooManyRequests, BookingProblemTypes.TooManyRequests);
    }
}
