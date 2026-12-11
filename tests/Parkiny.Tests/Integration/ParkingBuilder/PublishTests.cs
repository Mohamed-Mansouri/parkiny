using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// <c>POST /api/builder/parkings/{id}/publish</c> (002 tasks.md T063, US6; contracts/api.md "Parkings";
/// FR-015, FR-016, SC-007; research.md B14): a complete draft is published for good
/// (<c>EverPublished</c>); an incomplete one stays a draft with every missing item; publishing twice is
/// harmless; a published parking stays published when edited; a draft that was published before is
/// checked again; access.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PublishTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private static string PublishOf(SeededParking parking) => $"/api/builder/parkings/{parking.Id}/publish";

    /// <summary>A parking with complete details, an in-service space and an entrance (unless told otherwise).</summary>
    private async Task<(SeededParking Parking, HttpClient Client)> ParkingAsync(
        bool space = true, bool entrance = true, ParkingStatus status = ParkingStatus.Draft, bool? everPublished = null)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, status, everPublished);
        if (space)
        {
            await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01");
        }

        if (entrance)
        {
            await _api.SeedEntranceAsync(parking.LevelIds[0], EntranceKind.Exit);
        }

        return (parking, _api.CreateUserClient(owner));
    }

    private static async Task<IReadOnlyList<string?>> MissingAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(BuilderProblemTypes.PublishIncomplete, doc.RootElement.GetProperty("type").GetString());
        return [.. doc.RootElement.GetProperty("missing").EnumerateArray().Select(m => m.GetString())];
    }

    private async Task<(ParkingStatus Status, bool EverPublished)> StoredAsync(SeededParking parking)
    {
        await using var db = sql.CreateBuilderDbContext();
        var row = await db.Parkings.AsNoTracking().SingleAsync(p => p.Id == parking.Id);
        return (row.Status, row.EverPublished);
    }

    [Fact]
    public async Task A_complete_draft_is_published_for_good()
    {
        var (parking, client) = await ParkingAsync();

        var response = await client.PostAsync(PublishOf(parking), null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var details = (await response.Content.ReadFromJsonAsync<ParkingDetails>())!;
        Assert.Equal((ParkingStatus.Published, true), (details.Status, details.EverPublished));
        Assert.Equal((ParkingStatus.Published, true), await StoredAsync(parking));
        var listed = (await client.GetFromJsonAsync<List<ParkingSummary>>("/api/builder/parkings"))!;
        Assert.Equal(ParkingStatus.Published, Assert.Single(listed).Status); // "Publié" in Mes parkings
    }

    [Fact]
    public async Task Publishing_a_published_parking_returns_it_unchanged()
    {
        var (parking, client) = await ParkingAsync(status: ParkingStatus.Published);

        var response = await client.PostAsync(PublishOf(parking), null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ParkingStatus.Published, (await response.Content.ReadFromJsonAsync<ParkingDetails>())!.Status);
    }

    [Fact]
    public async Task An_incomplete_draft_stays_a_draft_and_every_missing_item_is_named()
    {
        var (parking, client) = await ParkingAsync(space: false, entrance: false);
        await using (var db = sql.CreateBuilderDbContext())
        {
            await db.Parkings.Where(p => p.Id == parking.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Latitude, (decimal?)null).SetProperty(p => p.Longitude, (decimal?)null));
        }

        var missing = await MissingAsync(await client.PostAsync(PublishOf(parking), null));

        Assert.Equal([PublishMissing.Location, PublishMissing.InServiceSpace, PublishMissing.Entrance], missing);
        Assert.Equal((ParkingStatus.Draft, false), await StoredAsync(parking));
    }

    [Fact]
    public async Task Closed_every_day_and_only_out_of_service_spaces_are_missing()
    {
        var (parking, client) = await ParkingAsync(space: false);
        await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01", outOfService: true);
        await using (var db = sql.CreateBuilderDbContext())
        {
            await db.OpeningPeriods.Where(o => o.ParkingId == parking.Id).ExecuteDeleteAsync();
        }

        var missing = await MissingAsync(await client.PostAsync(PublishOf(parking), null));

        Assert.Equal([PublishMissing.OpeningHours, PublishMissing.InServiceSpace], missing);
    }

    [Fact]
    public async Task An_entrance_on_a_removed_level_does_not_count()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, ParkingStatus.Draft, everPublished: true, "Niveau -1", "Niveau 0");
        await _api.SeedSpaceAsync(parking, parking.LevelIds[1], "B01");
        await _api.SeedEntranceAsync(parking.LevelIds[0]);
        await using (var db = sql.CreateBuilderDbContext())
        {
            await db.Levels.Where(l => l.Id == parking.LevelIds[0])
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.RemovedAt, DateTimeOffset.UtcNow));
        }

        var missing = await MissingAsync(await _api.CreateUserClient(owner).PostAsync(PublishOf(parking), null));

        Assert.Equal([PublishMissing.Entrance], missing);
    }

    [Fact]
    public async Task A_published_parking_stays_published_when_edited()
    {
        var (parking, client) = await ParkingAsync();
        await client.PostAsync(PublishOf(parking), null);

        var details = await client.PutAsJsonAsync(
            $"/api/builder/parkings/{parking.Id}",
            new SaveParkingRequest("Parking Lac 3", "Rue du Lac Léman, Tunis", 36.8m, 10.2m, true, []));
        var layout = await client.PutAsJsonAsync(
            $"/api/builder/parkings/{parking.Id}/levels/{parking.LevelIds[0]}/layout", LevelLayout.Empty);

        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        Assert.Equal(HttpStatusCode.OK, layout.StatusCode);
        Assert.Equal((ParkingStatus.Published, true), await StoredAsync(parking)); // FR-016, even now incomplete
    }

    [Fact]
    public async Task A_draft_that_was_published_before_is_checked_again()
    {
        // An unpublished parking is a draft with EverPublished (data-model.md "Parking status"; unpublishing is US8).
        var (parking, client) = await ParkingAsync(entrance: false, everPublished: true);

        Assert.Equal([PublishMissing.Entrance], await MissingAsync(await client.PostAsync(PublishOf(parking), null)));

        await _api.SeedEntranceAsync(parking.LevelIds[0], EntranceKind.EntranceExit);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(PublishOf(parking), null)).StatusCode);
    }

    [Fact]
    public async Task An_archived_or_unknown_parking_is_not_found()
    {
        var (parking, client) = await ParkingAsync();
        var archived = await _api.SeedParkingAsync(parking.OwnerId, ParkingStatus.Archived);

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(PublishOf(archived), null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/builder/parkings/{Guid.NewGuid()}/publish", null)).StatusCode);
        Assert.Equal((ParkingStatus.Archived, true), await StoredAsync(archived));
    }

    public static TheoryData<BuilderCaller> Callers => new(BuilderTestData.AllCallers);

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Only_the_owner_publishes(BuilderCaller caller)
    {
        var (parking, _) = await ParkingAsync();
        using var client = await _api.ClientAsync(caller, parking.OwnerId);

        var response = await client.PostAsync(PublishOf(parking), null);

        if (BuilderTestData.Refusal(caller) is not { } refusal)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return;
        }

        Assert.Equal(refusal.Status, response.StatusCode);
        if (refusal.ProblemType is { } type)
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(type, doc.RootElement.GetProperty("type").GetString());
        }

        Assert.Equal((ParkingStatus.Draft, false), await StoredAsync(parking));
    }
}
