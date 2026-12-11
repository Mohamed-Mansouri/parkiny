using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// Spaces with future bookings can't be removed (002 tasks.md T064; FR-017, SC-003; research.md B8), with
/// <see cref="FakeFutureBookings"/> standing in for M2: removing a booked space directly, with its zone,
/// by regenerating its zone or with its level is <c>409 spaces_booked</c> listing the booked codes, and
/// nothing changes.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BookedSpacesTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private static ZoneDto Zone() => new(Guid.NewGuid(), "A", 400, 300, 600, 100, 0, 3, 90);

    private static SpaceDto Space(string code, double x, Guid? zoneId = null) =>
        new(Guid.NewGuid(), zoneId, code, SpaceType.Standard, false, x, 300, 50, 100, 0);

    private sealed record Setup(SeededParking Parking, HttpClient Client, LevelLayout Layout, string LayoutPath)
    {
        public SpaceDto Booked => Layout.Spaces[0];
    }

    /// <summary>A published parking whose first level has zone A with A01–A03 and a loose P01; A01 is booked.</summary>
    private async Task<Setup> BookedAsync()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, ParkingStatus.Published, everPublished: null, "Niveau 0", "Niveau 1");
        var client = _api.CreateUserClient(owner);
        var path = $"/api/builder/parkings/{parking.Id}/levels/{parking.LevelIds[0]}/layout";
        var zone = Zone();
        var layout = new LevelLayout(
            [zone],
            [Space("A01", 200, zone.Id), Space("A02", 400, zone.Id), Space("A03", 600, zone.Id), Space("P01", 1000)],
            [],
            []);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(path, layout)).StatusCode);
        _api.FutureBookings.BookSpaces(layout.Spaces[0].Id);
        return new Setup(parking, client, layout, path);
    }

    private static async Task AssertBookedAsync(HttpResponseMessage response, params string[] codes)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(BuilderProblemTypes.SpacesBooked, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal(codes, doc.RootElement.GetProperty("codes").EnumerateArray().Select(c => c.GetString()));
    }

    private static async Task AssertUnchangedAsync(Setup setup)
    {
        var stored = (await setup.Client.GetFromJsonAsync<LevelLayout>(setup.LayoutPath))!;
        Assert.Equal(setup.Layout.Spaces.Select(s => (s.Id, s.Code)), stored.Spaces.Select(s => (s.Id, s.Code)).OrderBy(s => s.Code));
        Assert.Equal(setup.Layout.Zones.Select(z => z.Id), stored.Zones.Select(z => z.Id));
    }

    [Fact]
    public async Task A_booked_space_removed_directly_is_refused()
    {
        var setup = await BookedAsync();

        var response = await setup.Client.PutAsJsonAsync(setup.LayoutPath, setup.Layout with { Spaces = setup.Layout.Spaces.Skip(1).ToList() });

        await AssertBookedAsync(response, "A01");
        await AssertUnchangedAsync(setup);
    }

    [Fact]
    public async Task A_booked_space_removed_with_its_zone_is_refused()
    {
        var setup = await BookedAsync();

        var response = await setup.Client.PutAsJsonAsync(
            setup.LayoutPath, new LevelLayout([], [setup.Layout.Spaces[3]], [], []));

        await AssertBookedAsync(response, "A01");
        await AssertUnchangedAsync(setup);
    }

    [Fact]
    public async Task Regenerating_the_zone_of_a_booked_space_is_refused()
    {
        var setup = await BookedAsync();
        var zone = setup.Layout.Zones[0];
        var regenerated = new LevelLayout(
            [zone with { SpaceCount = 2 }],
            [Space("A01", 250, zone.Id), Space("A02", 550, zone.Id), setup.Layout.Spaces[3]], // new spaces (new ids)
            [],
            []);

        var response = await setup.Client.PutAsJsonAsync(setup.LayoutPath, regenerated);

        await AssertBookedAsync(response, "A01");
        await AssertUnchangedAsync(setup);
    }

    [Fact]
    public async Task Deleting_the_level_of_a_booked_space_is_refused()
    {
        var setup = await BookedAsync();
        _api.FutureBookings.BookSpaces(setup.Layout.Spaces[3].Id);

        var response = await setup.Client.DeleteAsync($"/api/builder/parkings/{setup.Parking.Id}/levels/{setup.Parking.LevelIds[0]}");

        await AssertBookedAsync(response, "A01", "P01");
        await AssertUnchangedAsync(setup);
        await using var db = sql.CreateBuilderDbContext();
        Assert.Null((await db.Levels.AsNoTracking().SingleAsync(l => l.Id == setup.Parking.LevelIds[0])).RemovedAt);
    }

    [Fact]
    public async Task Spaces_without_bookings_are_removed_as_usual()
    {
        var setup = await BookedAsync();

        var response = await setup.Client.PutAsJsonAsync(
            setup.LayoutPath, setup.Layout with { Spaces = [.. setup.Layout.Spaces.Take(3)] });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
