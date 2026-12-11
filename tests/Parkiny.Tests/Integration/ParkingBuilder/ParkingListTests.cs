using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// <c>GET /api/builder/parkings</c>, "Mes parkings" (002 tasks.md T030, US2, FR-005): only the caller's
/// parkings that aren't archived, newest first, with the counts of spaces that aren't removed (out-of-service
/// ones included).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ParkingListTests(SqlServerFixture sql) : IDisposable
{
    private const string Path = "/api/builder/parkings";

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task An_owner_with_no_parking_gets_an_empty_list()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);

        Assert.Empty((await _api.CreateUserClient(owner).GetFromJsonAsync<List<ParkingSummary>>(Path))!);
    }

    [Fact]
    public async Task The_list_has_only_the_callers_parkings_not_archived_newest_first()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var otherOwner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var oldest = await _api.SeedParkingAsync(owner, ParkingStatus.Published);
        var archived = await _api.SeedParkingAsync(owner, ParkingStatus.Archived);
        var newest = await _api.SeedParkingAsync(owner);
        await _api.SeedParkingAsync(otherOwner);
        await using (var db = sql.CreateBuilderDbContext())
        {
            var now = DateTimeOffset.UtcNow;
            await db.Parkings.Where(p => p.Id == oldest.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAt, now.AddDays(-2)));
            await db.Parkings.Where(p => p.Id == archived.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAt, now.AddDays(-1)));
        }

        var list = (await _api.CreateUserClient(owner).GetFromJsonAsync<List<ParkingSummary>>(Path))!;

        Assert.Equal([newest.Id, oldest.Id], list.Select(p => p.Id));
        Assert.Equal([ParkingStatus.Draft, ParkingStatus.Published], list.Select(p => p.Status));
    }

    [Fact]
    public async Task Counts_include_every_level_and_out_of_service_spaces_but_not_removed_ones()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, levelNames: ["Niveau -1", "Niveau 0"]);
        await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01");
        await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A02", SpaceType.Pmr);
        await _api.SeedSpaceAsync(parking, parking.LevelIds[1], "B01", SpaceType.Electric, outOfService: true);
        var removed = await _api.SeedSpaceAsync(parking, parking.LevelIds[1], "B02", SpaceType.Electric);
        await using (var db = sql.CreateBuilderDbContext())
        {
            await db.Spaces.Where(s => s.Id == removed).ExecuteUpdateAsync(s => s.SetProperty(x => x.RemovedAt, DateTimeOffset.UtcNow));
        }

        var summary = Assert.Single((await _api.CreateUserClient(owner).GetFromJsonAsync<List<ParkingSummary>>(Path))!);

        Assert.Equal(new ParkingSummary(parking.Id, "Parking Lac 2", ParkingStatus.Draft, 3, 1, 1), summary);
    }

    [Fact]
    public async Task Summary_json_has_the_contract_shape()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        await _api.SeedParkingAsync(owner);

        using var doc = JsonDocument.Parse(await _api.CreateUserClient(owner).GetStringAsync(Path));

        Assert.Equal(
            ["electric", "id", "name", "pmr", "spaces", "status"],
            doc.RootElement[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(BuilderCaller.Driver)]
    [InlineData(BuilderCaller.Administrator)]
    [InlineData(BuilderCaller.Anonymous)]
    [InlineData(BuilderCaller.Suspended)]
    public async Task Only_an_active_parking_owner_may_list(BuilderCaller caller)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        await _api.SeedParkingAsync(owner);
        using var client = await _api.ClientAsync(caller, owner);

        var response = await client.GetAsync(Path);

        var refusal = BuilderTestData.Refusal(caller)!.Value;
        Assert.Equal(refusal.Status, response.StatusCode);
        if (refusal.ProblemType is { } type)
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(type, doc.RootElement.GetProperty("type").GetString());
        }
    }
}
