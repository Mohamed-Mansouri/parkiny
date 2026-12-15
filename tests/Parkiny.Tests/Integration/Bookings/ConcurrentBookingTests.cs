using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Bookings;
using static Parkiny.Tests.Integration.Bookings.BookingTestData;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// Requests sent at the same moment (004 T031; SC-003, FR-009a, FR-010, FR-011; D1): exactly one wins on
/// one space or one vehicle, and one Driver never gets more than 3. The rate limit is raised for these
/// tests, and they run alone so the 20 requests really overlap.
/// </summary>
[Collection(ConcurrencyCollection.Name)]
public sealed class ConcurrentBookingTests : IDisposable
{
    private const int Requests = 20;

    private readonly SqlServerFixture _sql;
    private readonly ParkinyApiFactory _api;

    public ConcurrentBookingTests(SqlServerFixture sql)
    {
        _sql = sql;
        _api = new ParkinyApiFactory(sql) { BookingPermitsPerMinute = 1000 };
        _api.Clock.Set(Now);
    }

    public void Dispose() => _api.Dispose();

    private static async Task<HttpStatusCode[]> SendTogetherAsync(IEnumerable<Func<Task<HttpResponseMessage>>> sends)
    {
        var start = new TaskCompletionSource();
        var tasks = sends.Select(async send =>
        {
            await start.Task;
            using var response = await send();
            return response.StatusCode;
        }).ToList();
        start.SetResult();
        return await Task.WhenAll(tasks);
    }

    private static IEnumerable<SpaceSeed> Spaces(int count) =>
        Enumerable.Range(1, count).Select(i => new SpaceSeed($"A{i:00}"));

    [Fact]
    public async Task Twenty_drivers_on_one_space_give_exactly_one_booking()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), spaces: [.. Spaces(1)]);
        var drivers = new List<SeededDriver>();
        for (var i = 0; i < Requests; i++)
        {
            drivers.Add(await _api.SeedDriverAsync(plates: [$"{i:000}TU1000"]));
        }

        var statuses = await SendTogetherAsync(drivers.Select(d => (Func<Task<HttpResponseMessage>>)(() =>
            _api.CreateUserClient(d.Id).PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Space("A01").Id, d.VehicleIds[0])))));

        Assert.Equal(1, statuses.Count(s => s == HttpStatusCode.Created));
        Assert.All(statuses.Where(s => s != HttpStatusCode.Created), s => Assert.Equal(HttpStatusCode.Conflict, s));
        await using var db = _sql.CreateBookingsDbContext();
        Assert.Equal(1, await db.Bookings.CountAsync(b => b.ParkingId == parking.Id));
    }

    [Fact]
    public async Task One_vehicle_on_twenty_spaces_gives_exactly_one_booking()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), spaces: [.. Spaces(Requests)]);
        var driver = await _api.SeedDriverAsync(plates: ["123TU4567"]);
        var client = _api.CreateUserClient(driver.Id);

        var statuses = await SendTogetherAsync(parking.Spaces.Select(s => (Func<Task<HttpResponseMessage>>)(() =>
            client.PostAsJsonAsync("/api/bookings", Request(parking.Id, s.Id, driver.VehicleIds[0])))));

        Assert.Equal(1, statuses.Count(s => s == HttpStatusCode.Created));
        Assert.All(statuses.Where(s => s != HttpStatusCode.Created), s => Assert.Equal(HttpStatusCode.Conflict, s));
    }

    [Fact]
    public async Task One_driver_with_four_vehicles_gets_at_most_three()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), spaces: [.. Spaces(4)]);
        var driver = await _api.SeedDriverAsync(plates: ["111TU1", "222TU2", "333TU3", "444TU4"]);
        var client = _api.CreateUserClient(driver.Id);

        var statuses = await SendTogetherAsync(Enumerable.Range(0, 4).Select(i => (Func<Task<HttpResponseMessage>>)(() =>
            client.PostAsJsonAsync("/api/bookings", Request(parking.Id, parking.Spaces[i].Id, driver.VehicleIds[i])))));

        Assert.Equal(BookingRules.MaxActiveBookings, statuses.Count(s => s == HttpStatusCode.Created));
        await using var db = _sql.CreateBookingsDbContext();
        Assert.Equal(BookingRules.MaxActiveBookings, await db.Bookings.CountAsync(b => b.DriverId == driver.Id));
    }

    [Fact]
    public async Task Eight_pick_for_me_requests_on_five_spaces_fill_each_space_once()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), spaces: [.. Spaces(5)]);
        var drivers = new List<SeededDriver>();
        for (var i = 0; i < 8; i++)
        {
            drivers.Add(await _api.SeedDriverAsync(plates: [$"{i:000}TU2000"]));
        }

        var statuses = await SendTogetherAsync(drivers.Select(d => (Func<Task<HttpResponseMessage>>)(() =>
            _api.CreateUserClient(d.Id).PostAsJsonAsync("/api/bookings", Request(parking.Id, null, d.VehicleIds[0], pickForMe: true)))));

        Assert.Equal(5, statuses.Count(s => s == HttpStatusCode.Created));
        await using var db = _sql.CreateBookingsDbContext();
        var spaces = await db.Bookings.Where(b => b.ParkingId == parking.Id).Select(b => b.SpaceId).ToListAsync();
        Assert.Equal(5, spaces.Distinct().Count());
    }
}

/// <summary>Concurrency tests: same database fixture, never run in parallel with anything.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ConcurrencyCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server, concurrency (alone)";
}
