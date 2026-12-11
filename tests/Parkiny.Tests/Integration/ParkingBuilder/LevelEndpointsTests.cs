using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// <c>POST …/levels</c>, <c>PUT …/levels/{levelId}</c>, <c>PUT …/levels/order</c>,
/// <c>DELETE …/levels/{levelId}</c> (002 tasks.md T057, US5; contracts/api.md "Levels"; data-model.md
/// Level; research.md B8, B9): names, positions with no gaps, delete (physical or soft once ever
/// published), booked spaces refused, access.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class LevelEndpointsTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private static string LevelsOf(SeededParking parking) => $"/api/builder/parkings/{parking.Id}/levels";

    private static string LayoutOf(SeededParking parking, Guid levelId) => $"{LevelsOf(parking)}/{levelId}/layout";

    private async Task<(SeededParking Parking, HttpClient Client)> OwnerWithParkingAsync(
        ParkingStatus status = ParkingStatus.Draft, params string[] levels)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, status, levelNames: levels);
        return (parking, _api.CreateUserClient(owner));
    }

    private async Task<IReadOnlyList<LevelSummary>> LevelsAsync(HttpClient client, SeededParking parking) =>
        (await client.GetFromJsonAsync<ParkingDetails>($"/api/builder/parkings/{parking.Id}"))!.Levels;

    [Fact]
    public async Task A_new_level_is_added_last_and_empty()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "Niveau -1", "Niveau 0");

        var response = await client.PostAsJsonAsync(LevelsOf(parking), new LevelNameRequest("  Niveau 1 "));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var added = (await response.Content.ReadFromJsonAsync<LevelSummary>())!;
        Assert.Equal(("Niveau 1", 2, 0), (added.Name, added.Position, added.Spaces));
        Assert.Equal(["Niveau -1", "Niveau 0", "Niveau 1"], (await LevelsAsync(client, parking)).Select(l => l.Name));
        Assert.Equivalent(LevelLayout.Empty, await client.GetFromJsonAsync<LevelLayout>(LayoutOf(parking, added.Id)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A name far too long for a level tab")]
    [InlineData("niveau 0")] // case-insensitive duplicate
    public async Task A_bad_or_used_name_is_a_validation_error(string name)
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "Niveau -1", "Niveau 0");

        await AssertValidationAsync(await client.PostAsJsonAsync(LevelsOf(parking), new LevelNameRequest(name)), "name");
        await AssertValidationAsync(
            await client.PutAsJsonAsync($"{LevelsOf(parking)}/{parking.LevelIds[0]}", new LevelNameRequest(name)), "name");
        Assert.Equal(["Niveau -1", "Niveau 0"], (await LevelsAsync(client, parking)).Select(l => l.Name));
    }

    [Fact]
    public async Task A_level_is_renamed_and_may_keep_its_own_name_in_another_case()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "Niveau -1", "Niveau 0");

        var renamed = await client.PutAsJsonAsync($"{LevelsOf(parking)}/{parking.LevelIds[0]}", new LevelNameRequest("Sous-sol"));
        var recased = await client.PutAsJsonAsync($"{LevelsOf(parking)}/{parking.LevelIds[1]}", new LevelNameRequest("NIVEAU 0"));

        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal("Sous-sol", (await renamed.Content.ReadFromJsonAsync<LevelSummary>())!.Name);
        Assert.Equal(HttpStatusCode.OK, recased.StatusCode);
        Assert.Equal(["Sous-sol", "NIVEAU 0"], (await LevelsAsync(client, parking)).Select(l => l.Name));
    }

    [Fact]
    public async Task Levels_are_reordered_with_positions_from_0_and_no_gaps()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "A", "B", "C");
        var ids = parking.LevelIds;

        var response = await client.PutAsJsonAsync($"{LevelsOf(parking)}/order", new LevelOrderRequest([ids[2], ids[0], ids[1]]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var levels = (await response.Content.ReadFromJsonAsync<List<LevelSummary>>())!;
        Assert.Equal([("C", 0), ("A", 1), ("B", 2)], levels.Select(l => (l.Name, l.Position)));
        Assert.Equal(["C", "A", "B"], (await LevelsAsync(client, parking)).Select(l => l.Name));
    }

    [Fact]
    public async Task An_order_without_every_level_exactly_once_is_refused()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "A", "B", "C");
        var ids = parking.LevelIds;

        foreach (var order in new List<Guid>[] { [ids[0], ids[1]], [ids[0], ids[1], ids[1]], [ids[0], ids[1], Guid.NewGuid()], [] })
        {
            await AssertValidationAsync(
                await client.PutAsJsonAsync($"{LevelsOf(parking)}/order", new LevelOrderRequest(order)), ParkingValidation.LevelIdsField);
        }

        Assert.Equal(["A", "B", "C"], (await LevelsAsync(client, parking)).Select(l => l.Name));
    }

    [Fact]
    public async Task Deleting_a_level_of_a_never_published_parking_deletes_it_and_closes_up_the_positions()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "A", "B", "C");
        var zone = new ZoneDto(Guid.NewGuid(), "A", 400, 300, 600, 100, 0, 1, 90);
        await client.PutAsJsonAsync(LayoutOf(parking, parking.LevelIds[1]), new LevelLayout(
            [zone],
            [new SpaceDto(Guid.NewGuid(), zone.Id, "A01", SpaceType.Standard, false, 130, 300, 50, 100, 0)],
            [new AisleDto(Guid.NewGuid(), 600, 600, 70, 500, 270, AisleDirection.TwoWay)],
            [new EntranceDto(Guid.NewGuid(), 10, 10, EntranceKind.Entrance)]));

        var response = await client.DeleteAsync($"{LevelsOf(parking)}/{parking.LevelIds[1]}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([("A", 0), ("C", 1)], (await LevelsAsync(client, parking)).Select(l => (l.Name, l.Position)));
        await using var db = sql.CreateBuilderDbContext();
        Assert.False(await db.Levels.AnyAsync(l => l.Id == parking.LevelIds[1]));
        Assert.False(await db.Spaces.AnyAsync(s => s.LevelId == parking.LevelIds[1]));
        Assert.False(await db.Zones.AnyAsync(z => z.LevelId == parking.LevelIds[1]));
    }

    [Fact]
    public async Task Deleting_a_level_of_an_ever_published_parking_keeps_it_and_its_spaces_as_removed()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Published, "A", "B");
        var zone = new ZoneDto(Guid.NewGuid(), "A", 400, 300, 600, 100, 0, 1, 90);
        var space = new SpaceDto(Guid.NewGuid(), zone.Id, "A01", SpaceType.Standard, false, 130, 300, 50, 100, 0);
        await client.PutAsJsonAsync(LayoutOf(parking, parking.LevelIds[0]), new LevelLayout([zone], [space], [], []));

        var response = await client.DeleteAsync($"{LevelsOf(parking)}/{parking.LevelIds[0]}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var details = (await client.GetFromJsonAsync<ParkingDetails>($"/api/builder/parkings/{parking.Id}"))!;
        Assert.Equal([("B", 0)], details.Levels.Select(l => (l.Name, l.Position)));
        Assert.Empty(details.SpaceCodes);
        Assert.Empty(details.ZoneLetters); // the letter and the code are free again
        await using var db = sql.CreateBuilderDbContext();
        Assert.NotNull((await db.Levels.SingleAsync(l => l.Id == parking.LevelIds[0])).RemovedAt);
        var row = await db.Spaces.SingleAsync(s => s.Id == space.Id);
        Assert.NotNull(row.RemovedAt);
        Assert.Null(row.ZoneId);
        Assert.False(await db.Zones.AnyAsync(z => z.Id == zone.Id));

        // A removed level is not found any more, and its name can be used again.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(LayoutOf(parking, parking.LevelIds[0]))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(LevelsOf(parking), new LevelNameRequest("A"))).StatusCode);
    }

    [Fact]
    public async Task Deleting_the_only_level_is_allowed()
    {
        var (parking, client) = await OwnerWithParkingAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{LevelsOf(parking)}/{parking.LevelIds[0]}")).StatusCode);
        Assert.Empty(await LevelsAsync(client, parking));
    }

    [Fact]
    public async Task Deleting_a_level_with_booked_spaces_is_refused_with_their_codes()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Published, "A");
        var booked = new SpaceDto(Guid.NewGuid(), null, "P01", SpaceType.Standard, false, 130, 300, 50, 100, 0);
        await client.PutAsJsonAsync(LayoutOf(parking, parking.LevelIds[0]), new LevelLayout([], [booked], [], []));
        _api.FutureBookings.BookSpaces(booked.Id);

        var response = await client.DeleteAsync($"{LevelsOf(parking)}/{parking.LevelIds[0]}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(BuilderProblemTypes.SpacesBooked, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal(["P01"], doc.RootElement.GetProperty("codes").EnumerateArray().Select(c => c.GetString()));
        Assert.Single(await LevelsAsync(client, parking));
    }

    [Fact]
    public async Task Another_owners_or_an_archived_parking_and_a_removed_level_are_not_found()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "A", "B");
        var archived = await _api.SeedParkingAsync(parking.OwnerId, ParkingStatus.Archived);
        var other = await _api.SeedParkingAsync(await _api.SeedUserAsync([Role.ParkingOwner]));
        await using (var db = sql.CreateBuilderDbContext())
        {
            await db.Levels.Where(l => l.Id == parking.LevelIds[1])
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.RemovedAt, DateTimeOffset.UtcNow));
        }

        foreach (var target in new[] { archived, other })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(LevelsOf(target), new LevelNameRequest("X"))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"{LevelsOf(target)}/order", new LevelOrderRequest(target.LevelIds))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"{LevelsOf(target)}/{target.LevelIds[0]}", new LevelNameRequest("X"))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{LevelsOf(target)}/{target.LevelIds[0]}")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"{LevelsOf(parking)}/{parking.LevelIds[1]}", new LevelNameRequest("X"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{LevelsOf(parking)}/{parking.LevelIds[1]}")).StatusCode);
    }

    public static TheoryData<BuilderCaller> Callers => new(BuilderTestData.AllCallers);

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Only_the_owner_manages_levels(BuilderCaller caller)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        using var client = await _api.ClientAsync(caller, owner);

        var add = await client.PostAsJsonAsync(LevelsOf(parking), new LevelNameRequest("Niveau 1"));
        var rename = await client.PutAsJsonAsync($"{LevelsOf(parking)}/{parking.LevelIds[0]}", new LevelNameRequest("Rez"));
        var order = await client.PutAsJsonAsync($"{LevelsOf(parking)}/order", new LevelOrderRequest(parking.LevelIds));

        if (BuilderTestData.Refusal(caller) is not { } refusal)
        {
            Assert.Equal(HttpStatusCode.Created, add.StatusCode);
            Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, order.StatusCode); // the added level is missing from the order
            return;
        }

        var delete = await client.DeleteAsync($"{LevelsOf(parking)}/{parking.LevelIds[0]}");
        foreach (var response in new[] { add, rename, order, delete })
        {
            Assert.Equal(refusal.Status, response.StatusCode);
        }

        await using var db = sql.CreateBuilderDbContext();
        Assert.Equal(["Niveau 0"], await db.Levels.Where(l => l.ParkingId == parking.Id).Select(l => l.Name).ToListAsync());
    }

    private static async Task AssertValidationAsync(HttpResponseMessage response, string key)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
        Assert.Contains(key, doc.RootElement.GetProperty("errors").EnumerateObject().Select(p => p.Name));
    }
}
