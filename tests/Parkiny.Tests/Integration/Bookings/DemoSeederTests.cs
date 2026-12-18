using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;
using Parkiny.Tests.Integration.Payments;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>A host environment with a name, so the seeder can be tried in Development without starting a Development host.</summary>
public sealed class FakeHostEnvironment(string name) : IHostEnvironment
{
    public string EnvironmentName { get; set; } = name;

    public string ApplicationName { get; set; } = "Parkiny.Tests";

    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

/// <summary>
/// 008 US5 (T041): M2's <see cref="DemoBookingSeeder"/>. The seeder is built by hand with the fixture's databases, the
/// test clock and a Development (or Testing) environment; the clock is fixed on <see cref="Now"/> (Monday 14 Dec 2026).
/// The parking has 6 standard spaces in service, 2 PMR, 1 electric and an out-of-service standard space.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class DemoSeederTests : IAsyncDisposable
{
    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public DemoSeederTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql);
        _api.Clock.Set(Now);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private DemoBookingSeeder Seeder(BookingsDbContext db, string environment = "Development") =>
        new(db, new ParkingDirectory(_sql.CreateBuilderDbContext()), new FakeHostEnvironment(environment), _api.Clock);

    private async Task<TestParking> ParkingAsync(ParkingStatus status = ParkingStatus.Published, Guid? owner = null) =>
        await _api.SeedBookingParkingAsync(owner ?? await _api.SeedOwnerAsync(), status, withRates: false);

    private async Task<List<Booking>> DemoRowsAsync(Guid parkingId)
    {
        await using var db = _sql.CreateBookingsDbContext();
        return await db.Bookings.AsNoTracking().Where(b => b.ParkingId == parkingId && b.DriverId == DemoBookings.DriverId).ToListAsync();
    }

    [Fact]
    public async Task The_rows_are_labelled_past_and_on_the_spaces_in_service()
    {
        var parking = await ParkingAsync();
        await using var db = _sql.CreateBookingsDbContext();

        var result = await Seeder(db).SeedAsync(parking.Id);

        var rows = await DemoRowsAsync(parking.Id);
        Assert.Equal(0, result.Removed);
        Assert.Equal(result.Created, rows.Count);
        Assert.True(rows.Count > 100, $"{rows.Count} rows");
        Assert.All(rows, r =>
        {
            Assert.StartsWith(DemoBookings.PlatePrefix, r.Plate);
            Assert.True(r.EndUtc <= Now.UtcDateTime, "past only");
            Assert.True(r.StartUtc >= Now.UtcDateTime.AddDays(-30), "inside the 30-day window");
            Assert.Contains(r.SpaceId, parking.Spaces.Where(s => !s.OutOfService).Select(s => s.Id));
        });
        Assert.Equal(rows.Count, rows.Select(r => r.Plate).Distinct().Count());
        Assert.Equal(rows.Count, rows.Select(r => r.Code).Distinct().Count());
        var cancelled = rows.Count(r => r.Status == BookingState.Cancelled) / (double)rows.Count;
        var expired = rows.Count(r => r.Status == BookingState.Expired) / (double)rows.Count;
        Assert.InRange(cancelled, 0.04, 0.13);
        Assert.InRange(expired, 0.01, 0.08);
        Assert.All(rows.Where(r => r.Status is BookingState.Confirmed or BookingState.CheckedIn), r => Assert.Null(r.CancelledAt));
    }

    [Fact]
    public async Task A_second_run_replaces_the_rows_with_the_same_ones()
    {
        var parking = await ParkingAsync();
        await using var db = _sql.CreateBookingsDbContext();
        var first = await Seeder(db).SeedAsync(parking.Id);
        var before = (await DemoRowsAsync(parking.Id)).Select(Key).Order().ToList();

        var second = await Seeder(db).SeedAsync(parking.Id);

        var after = (await DemoRowsAsync(parking.Id)).Select(Key).Order().ToList();
        Assert.Equal(first.Created, second.Removed);
        Assert.Equal(first.Created, second.Created);
        Assert.Equal(before, after);

        static string Key(Booking b) => $"{b.Plate}|{b.SpaceCode}|{b.StartUtc:O}|{b.EndUtc:O}|{b.Status}";
    }

    [Fact]
    public async Task Real_bookings_and_other_parkings_are_never_touched()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await ParkingAsync(owner: owner);
        var other = await ParkingAsync(owner: owner);
        var driver = await _api.SeedDriverAsync(plates: "123TU4567");
        var real = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, Utc(-3, 7), Utc(-3, 9));
        var lookalike = await _api.SeedBookingAsync(parking, parking.Space("A02"), driver, Utc(-3, 7), Utc(-3, 9), plate: "DEMO-0001");
        await using var db = _sql.CreateBookingsDbContext();
        await Seeder(db).SeedAsync(other.Id);
        var othersRows = (await DemoRowsAsync(other.Id)).Count;

        await Seeder(db).SeedAsync(parking.Id);
        await Seeder(db).SeedAsync(parking.Id);

        await using var check = _sql.CreateBookingsDbContext();
        Assert.NotNull(await check.Bookings.FindAsync(real.Id));
        Assert.NotNull(await check.Bookings.FindAsync(lookalike.Id)); // a real driver's plate that looks like a demo one
        Assert.Equal(othersRows, (await DemoRowsAsync(other.Id)).Count);
    }

    [Fact]
    public async Task Peak_slots_are_busy_and_nights_are_quiet_for_the_standard_type()
    {
        var parking = await ParkingAsync();
        await using var db = _sql.CreateBookingsDbContext();
        await Seeder(db).SeedAsync(parking.Id);
        var statistics = new BookingStatistics(db, new ParkingDirectory(_sql.CreateBuilderDbContext()));

        var tuesdayMorning = await statistics.GetAsync(parking.Id, Utc(-6, 7), Utc(-6, 10));
        var fridayEvening = await statistics.GetAsync(parking.Id, Utc(-3, 18), Utc(-3, 21));
        var tuesdayNight = await statistics.GetAsync(parking.Id, Utc(-6, 0), Utc(-6, 6));
        var fridayNight = await statistics.GetAsync(parking.Id, Utc(-3, 0), Utc(-3, 6));

        Assert.True(tuesdayMorning.OccupancyByType[SpaceType.Standard] > 0.8, $"{tuesdayMorning.OccupancyByType[SpaceType.Standard]}");
        Assert.True(fridayEvening.OccupancyByType[SpaceType.Standard] > 0.8, $"{fridayEvening.OccupancyByType[SpaceType.Standard]}");
        Assert.True(tuesdayNight.OccupancyByType[SpaceType.Standard] < 0.3);
        Assert.True(fridayNight.OccupancyByType[SpaceType.Standard] < 0.3);
    }

    [Fact]
    public async Task The_price_suggestion_then_has_enough_bookings_and_returns_rows()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await ParkingAsync(owner: owner);
        await _api.SetRatesAsync(parking, (SpaceType.Standard, 2000), (SpaceType.Pmr, 2000));
        await using (var db = _sql.CreateBookingsDbContext())
        {
            await Seeder(db).SeedAsync(parking.Id);
        }

        _api.Assistant.IsAvailable = true;
        _api.Assistant.Answer = """
            {"suggestions": [
              {"type": "standard", "rateTnd": 2.2, "reasonFr": "Fort.", "reasonEn": "High.", "confidence": "high"},
              {"type": "pmr", "rateTnd": 1.8, "reasonFr": "Faible.", "reasonEn": "Low.", "confidence": "low"}]}
            """;
        var response = await _api.CreateUserClient(owner).PostAsync($"/api/payments/owner/parkings/{parking.Id}/price-suggestions", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var run = (await response.Content.ReadFromJsonAsync<PriceSuggestionRunDto>())!;
        Assert.False(run.InsufficientData);
        Assert.Equal(2, run.Suggestions.Count);
        Assert.Equal(1, _api.Assistant.Calls);
        Assert.Contains("\"bookings\": ", _api.Assistant.LastPrompt);
    }

    [Theory]
    [InlineData("Testing")]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Outside_Development_the_seeder_refuses_and_changes_nothing(string environment)
    {
        var parking = await ParkingAsync();
        await using var db = _sql.CreateBookingsDbContext();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Seeder(db, environment).SeedAsync(parking.Id));

        Assert.Empty(await DemoRowsAsync(parking.Id));
    }

    [Fact]
    public async Task An_unpublished_or_unknown_parking_is_refused()
    {
        var draft = await ParkingAsync(ParkingStatus.Draft);
        await using var db = _sql.CreateBookingsDbContext();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Seeder(db).SeedAsync(draft.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Seeder(db).SeedAsync(Guid.NewGuid()));

        Assert.Empty(await DemoRowsAsync(draft.Id));
    }
}
