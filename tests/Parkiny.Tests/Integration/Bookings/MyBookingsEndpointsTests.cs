using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// « Mes réservations » (004 T039, US3; FR-016, FR-017): groups and order, own bookings only, cancelling
/// an upcoming booking, the QR image, at a fixed "now" (Monday 12:00).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class MyBookingsEndpointsTests : IDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public MyBookingsEndpointsTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private async Task<(TestParking Parking, SeededDriver Driver, HttpClient Client)> ArrangeAsync()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: ["111TU1", "222TU2", "333TU3"]);
        return (parking, driver, _api.CreateUserClient(driver.Id));
    }

    [Fact]
    public async Task Bookings_are_grouped_and_ordered()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var later = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(3, 10), Utc(3, 11));
        var sooner = await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(1, 10), Utc(1, 11));
        var current = await _api.SeedBookingAsync(parking, parking.Space("A03"), driver, Utc(0, 11), Utc(0, 13), vehicle: 1);
        var checkedIn = await _api.SeedBookingAsync(parking, parking.Space("A04"), driver, Utc(0, 11, 30), Utc(0, 14), BookingState.CheckedIn, vehicle: 2);
        var noShow = await _api.SeedBookingAsync(parking, parking.Space("A05"), driver, Utc(-2, 10), Utc(-2, 11));
        var ended = await _api.SeedBookingAsync(parking, parking.Space("A06"), driver, Utc(-1, 10), Utc(-1, 11), BookingState.CheckedIn);
        var cancelled = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(2, 10), Utc(2, 11), BookingState.Cancelled);

        var mine = (await client.GetFromJsonAsync<MyBookings>("/api/bookings/mine"))!;

        Assert.Equal([sooner.Id, later.Id], mine.Upcoming.Select(b => b.Id));
        Assert.Equal([current.Id, checkedIn.Id], mine.Current.Select(b => b.Id));
        Assert.Equal([BookingStatus.Current, BookingStatus.CheckedIn], mine.Current.Select(b => b.Status));
        Assert.Equal([cancelled.Id, ended.Id, noShow.Id], mine.Past.Select(b => b.Id)); // most recent first
        Assert.Equal([BookingStatus.Cancelled, BookingStatus.Ended, BookingStatus.NoShow], mine.Past.Select(b => b.Status));
        Assert.Equal(("Parking Lac 1", "Rue du Lac Léman, Les Berges du Lac, Tunis"), (mine.Upcoming[0].Parking.Name, mine.Upcoming[0].Parking.Address));
    }

    [Fact]
    public async Task Another_drivers_booking_is_not_found_for_reading_or_cancelling()
    {
        var (parking, driver, _) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 11));
        var other = _api.CreateUserClient((await _api.SeedDriverAsync()).Id);

        await AssertProblemAsync(await other.GetAsync($"/api/bookings/{booking.Id}"), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await other.PostAsync($"/api/bookings/{booking.Id}/cancel", null), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        Assert.Empty((await other.GetFromJsonAsync<MyBookings>("/api/bookings/mine"))!.Upcoming);
    }

    [Fact]
    public async Task Cancelling_an_upcoming_booking_frees_the_space()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 12));

        var response = await client.PostAsync($"/api/bookings/{booking.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cancelled = (await response.Content.ReadFromJsonAsync<BookingDto>())!;
        Assert.Equal((BookingStatus.Cancelled, CancelledBy.Driver), (cancelled.Status, cancelled.CancelledBy));
        Assert.Null(cancelled.CancelReason);

        var other = await _api.SeedDriverAsync(plates: ["999TU9999"]);
        var rebook = await _api.CreateUserClient(other.Id).PostAsJsonAsync("/api/bookings",
            Request(parking.Id, parking.Space("A01").Id, other.VehicleIds[0]));
        Assert.Equal(HttpStatusCode.Created, rebook.StatusCode);
    }

    [Theory]
    [InlineData(0, 11, 0, 13, BookingState.Confirmed)] // current
    [InlineData(-1, 10, -1, 11, BookingState.Confirmed)] // no-show
    [InlineData(1, 10, 1, 11, BookingState.Cancelled)]
    [InlineData(0, 11, 0, 13, BookingState.CheckedIn)]
    public async Task Current_past_or_cancelled_bookings_are_not_cancellable(int startDay, int startHour, int endDay, int endHour, BookingState state)
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(startDay, startHour), Utc(endDay, endHour), state);

        await AssertProblemAsync(await client.PostAsync($"/api/bookings/{booking.Id}/cancel", null), HttpStatusCode.Conflict, BookingProblemTypes.NotCancellable);
        await using var db = _sql.CreateBookingsDbContext();
        Assert.Equal(state, (await db.Bookings.SingleAsync(b => b.Id == booking.Id)).Status);
    }

    [Fact]
    public async Task An_owner_cancelled_booking_shows_who_and_why()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 11));
        await using (var db = _sql.CreateBookingsDbContext())
        {
            await db.Bookings.Where(b => b.Id == booking.Id).ExecuteUpdateAsync(s => s
                .SetProperty(b => b.Status, BookingState.Cancelled)
                .SetProperty(b => b.CancelledBy, CancelledBy.Owner)
                .SetProperty(b => b.CancelReason, "Barrière en panne"));
        }

        var dto = (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{booking.Id}"))!;

        Assert.Equal((BookingStatus.Cancelled, CancelledBy.Owner, "Barrière en panne"), (dto.Status, dto.CancelledBy, dto.CancelReason));
    }

    [Fact]
    public async Task A_booking_keeps_its_plate_after_the_vehicle_is_deleted()
    {
        var (parking, driver, client) = await ArrangeAsync();
        var created = await client.PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, driver.VehicleIds[0]));
        var id = (await created.Content.ReadFromJsonAsync<BookingDto>())!.Id;

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/core/me/vehicles/{driver.VehicleIds[0]}")).StatusCode);

        Assert.Equal("111TU1", (await client.GetFromJsonAsync<BookingDto>($"/api/bookings/{id}"))!.Plate);
    }

    [Fact]
    public async Task The_booking_detail_holds_its_qr_code_as_svg_for_its_driver_and_is_never_cached()
    {
        // P-0101: the QR code comes inline in the detail (an <img> request can't send the CSRF header).
        var (parking, driver, client) = await ArrangeAsync();
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(1, 10), Utc(1, 11));

        var response = await client.GetAsync($"/api/bookings/{booking.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((true, true), (response.Headers.CacheControl?.Private, response.Headers.CacheControl?.NoStore));
        var detail = (await response.Content.ReadFromJsonAsync<BookingDto>())!;
        Assert.StartsWith("<svg", detail.QrSvg?.TrimStart(), StringComparison.Ordinal);
        Assert.Contains("</svg>", detail.QrSvg, StringComparison.Ordinal);
        Assert.DoesNotContain(booking.Id.ToString(), detail.QrSvg, StringComparison.OrdinalIgnoreCase);

        // Lists don't carry it, and there is no separate image URL any more.
        Assert.Null((await client.GetFromJsonAsync<MyBookings>("/api/bookings/mine"))!.Upcoming.Single().QrSvg);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/bookings/{booking.Id}/qr.svg")).StatusCode);
    }

    [Fact]
    public async Task An_unknown_booking_is_not_found() =>
        await AssertProblemAsync(
            await _api.CreateUserClient((await _api.SeedDriverAsync()).Id).GetAsync($"/api/bookings/{Guid.NewGuid()}"),
            HttpStatusCode.NotFound, ProblemTypes.NotFound);
}
