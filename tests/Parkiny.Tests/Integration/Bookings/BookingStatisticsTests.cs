using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// 008 T008: M2's <see cref="IBookingStatistics"/> on a known set (contracts/services.md; FR-002a; decisions D3 and
/// D4). The parking is open 24/7 with 6 standard spaces in service (A10 is out of service), 2 PMR and 1 electric;
/// the window is Monday 14 December 2026 in Tunis (24 h), so a space-hour is 1/24 of a space-day.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BookingStatisticsTests : IDisposable
{
    private static readonly DateTime From = Utc(0, 0);
    private static readonly DateTime To = Utc(1, 0);
    private const double Tolerance = 1e-9;

    private readonly ParkinyApiFactory _api;

    public BookingStatisticsTests(SqlServerFixture sql)
    {
        _api = new ParkinyApiFactory(sql);
    }

    public void Dispose() => _api.Dispose();

    private async Task<BookingStatisticsResult> StatsAsync(Guid parkingId)
    {
        using var scope = _api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IBookingStatistics>().GetAsync(parkingId, From, To);
    }

    private async Task<(TestParking Parking, SeededDriver Driver)> ArrangeAsync(ParkingStatus status = ParkingStatus.Published)
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), status);
        var driver = await _api.SeedDriverAsync(displayName: "Samia Ben Salah", plates: "123TU4567");
        return (parking, driver);
    }

    private Task SeedAsync(TestParking parking, SeededDriver driver, string space, int startHour, int endHour, BookingState state, int dayOffset = 0) =>
        _api.SeedBookingAsync(parking, parking.Space(space), driver, Utc(dayOffset, startHour), Utc(dayOffset, endHour), state);

    [Fact]
    public async Task Pending_cancelled_and_expired_are_counted_but_not_occupied_and_out_of_service_is_out_of_the_denominator()
    {
        var (parking, driver) = await ArrangeAsync();
        await SeedAsync(parking, driver, "A01", 10, 12, BookingState.Pending);
        await SeedAsync(parking, driver, "A02", 10, 12, BookingState.Cancelled);
        await SeedAsync(parking, driver, "A03", 10, 12, BookingState.Expired);
        await SeedAsync(parking, driver, "A04", 10, 12, BookingState.Confirmed);

        var stats = await StatsAsync(parking.Id);

        Assert.Equal(4, stats.Bookings);
        Assert.Equal(1, stats.Cancelled);
        Assert.Equal(1, stats.Expired);
        // 2 occupied space-hours of 6 spaces × 24 h (A10 is out of service, not 7).
        Assert.Equal(2d / (6 * 24), stats.OccupancyByType[SpaceType.Standard], Tolerance);
        Assert.Equal(0, stats.OccupancyByType[SpaceType.Pmr], Tolerance);
        Assert.Equal(3, stats.OccupancyByType.Count);
    }

    [Fact]
    public async Task A_booking_straddling_the_window_edges_is_clipped()
    {
        var (parking, driver) = await ArrangeAsync();
        // Sunday 22:00 → Monday 02:00: 2 h inside the window, started before it (not in Bookings).
        await SeedAsync(parking, driver, "A01", 22, 26, BookingState.CheckedIn, dayOffset: -1);
        // Monday 23:00 → Tuesday 03:00: 1 h inside the window, starts inside it.
        await SeedAsync(parking, driver, "A02", 23, 27, BookingState.Confirmed);

        var stats = await StatsAsync(parking.Id);

        Assert.Equal(1, stats.Bookings);
        Assert.Equal(3d / (6 * 24), stats.OccupancyByType[SpaceType.Standard], Tolerance);
        Assert.All(stats.OccupancyByType.Values, v => Assert.InRange(v, 0, 1));
    }

    [Fact]
    public async Task Occupancy_per_hour_and_per_weekday_on_a_known_set()
    {
        var (parking, driver) = await ArrangeAsync();
        await SeedAsync(parking, driver, "A01", 10, 12, BookingState.Confirmed); // Monday, 2 h
        await SeedAsync(parking, driver, "A07", 11, 12, BookingState.CheckedIn); // PMR, Monday, 1 h

        var stats = await StatsAsync(parking.Id);

        Assert.Equal(BookingStatisticsResult.Hours, stats.OccupancyByHour.Count);
        Assert.Equal(BookingStatisticsResult.Weekdays, stats.OccupancyByWeekday.Count);
        // 9 spaces in service; hour 10 holds 1 space-hour, hour 11 holds 2.
        Assert.Equal(1d / 9, stats.OccupancyByHour[10], Tolerance);
        Assert.Equal(2d / 9, stats.OccupancyByHour[11], Tolerance);
        Assert.Equal(0, stats.OccupancyByHour[9], Tolerance);
        // Monday first: 3 space-hours of 9 spaces × 24 h; the other days are outside the window.
        Assert.Equal(3d / (9 * 24), stats.OccupancyByWeekday[0], Tolerance);
        Assert.All(stats.OccupancyByWeekday.Skip(1), v => Assert.Equal(0, v));
        Assert.Equal(1d / (2 * 24), stats.OccupancyByType[SpaceType.Pmr], Tolerance);
    }

    [Fact]
    public async Task An_unpublished_parking_gives_zeros()
    {
        var (parking, driver) = await ArrangeAsync(ParkingStatus.Draft);
        await SeedAsync(parking, driver, "A01", 10, 12, BookingState.Confirmed);

        var stats = await StatsAsync(parking.Id);

        Assert.Equal(0, stats.Bookings);
        Assert.Empty(stats.OccupancyByType);
        Assert.All(stats.OccupancyByHour, v => Assert.Equal(0, v));
    }

    [Fact]
    public async Task The_result_holds_no_id_plate_or_name()
    {
        var (parking, driver) = await ArrangeAsync();
        await SeedAsync(parking, driver, "A01", 10, 12, BookingState.Confirmed);

        var json = JsonSerializer.Serialize(await StatsAsync(parking.Id));

        Assert.DoesNotContain("123TU4567", json);
        Assert.DoesNotContain("Samia", json);
        Assert.DoesNotContain(driver.Id.ToString(), json);
        Assert.DoesNotContain(parking.Id.ToString(), json);
    }
}
