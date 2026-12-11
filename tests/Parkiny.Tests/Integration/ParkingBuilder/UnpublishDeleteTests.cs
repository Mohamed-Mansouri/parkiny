using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// <c>POST /api/builder/parkings/{id}/unpublish</c> and <c>DELETE /api/builder/parkings/{id}</c> (002
/// tasks.md T075, US8; contracts/api.md "Parkings"; FR-022, FR-023, SC-008, SC-009; data-model.md "Parking
/// status"): unpublishing needs no future bookings (<see cref="FakeFutureBookings"/> standing in for M2);
/// only drafts are deleted, for good when never published, otherwise archived; access.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class UnpublishDeleteTests(SqlServerFixture sql) : IDisposable
{
    private static readonly int[] OneOfEach = [1, 1, 1, 1, 1, 1];
    private static readonly int[] NoneLeft = [0, 0, 0, 0, 0, 0];

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private static string ParkingUrl(SeededParking parking) => $"/api/builder/parkings/{parking.Id}";

    private static string UnpublishOf(SeededParking parking) => ParkingUrl(parking) + "/unpublish";

    /// <summary>A parking of a new Owner with one level holding a zone, a space, an aisle and an entrance.</summary>
    private async Task<(SeededParking Parking, HttpClient Client)> ParkingAsync(ParkingStatus status, bool? everPublished = null)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, status, everPublished);
        var level = parking.LevelIds[0];
        var zone = await _api.SeedZoneAsync(level);
        await _api.SeedSpaceAsync(parking, level, "A01", zoneId: zone);
        await _api.SeedEntranceAsync(level);
        await using (var db = sql.CreateBuilderDbContext())
        {
            db.Aisles.Add(new Aisle { Id = Guid.NewGuid(), LevelId = level, X = 400, Y = 500, Width = 600, Length = 80 });
            await db.SaveChangesAsync();
        }

        return (parking, _api.CreateUserClient(owner));
    }

    private async Task<Parking?> StoredAsync(SeededParking parking)
    {
        await using var db = sql.CreateBuilderDbContext();
        return await db.Parkings.AsNoTracking().SingleOrDefaultAsync(p => p.Id == parking.Id);
    }

    /// <summary>Rows of the parking left in each table: opening periods, levels, zones, spaces, aisles, entrances.</summary>
    private async Task<int[]> RowsAsync(SeededParking parking)
    {
        await using var db = sql.CreateBuilderDbContext();
        var levels = parking.LevelIds.ToList();
        return
        [
            await db.OpeningPeriods.CountAsync(o => o.ParkingId == parking.Id),
            await db.Levels.CountAsync(l => l.ParkingId == parking.Id),
            await db.Zones.CountAsync(z => levels.Contains(z.LevelId)),
            await db.Spaces.CountAsync(s => s.ParkingId == parking.Id),
            await db.Aisles.CountAsync(a => levels.Contains(a.LevelId)),
            await db.Entrances.CountAsync(e => levels.Contains(e.LevelId)),
        ];
    }

    private async Task<IReadOnlyList<PublishedParking>> PublishedAsync()
    {
        using var scope = _api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IParkingDirectory>().GetPublishedAsync();
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string type)
    {
        Assert.Equal(status, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(type, doc.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Unpublishing_makes_a_draft_no_longer_offered_to_M2()
    {
        var (parking, client) = await ParkingAsync(ParkingStatus.Published);
        Assert.Contains(await PublishedAsync(), p => p.Id == parking.Id);

        var response = await client.PostAsync(UnpublishOf(parking), null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var details = (await response.Content.ReadFromJsonAsync<ParkingDetails>())!;
        Assert.Equal((ParkingStatus.Draft, true), (details.Status, details.EverPublished));
        Assert.Equal(ParkingStatus.Draft, (await StoredAsync(parking))!.Status);
        Assert.DoesNotContain(await PublishedAsync(), p => p.Id == parking.Id);
    }

    [Fact]
    public async Task A_draft_cannot_be_unpublished()
    {
        var (parking, client) = await ParkingAsync(ParkingStatus.Draft);

        await AssertProblemAsync(await client.PostAsync(UnpublishOf(parking), null), HttpStatusCode.Conflict, BuilderProblemTypes.NotPublished);
        Assert.Equal(ParkingStatus.Draft, (await StoredAsync(parking))!.Status);
    }

    [Fact]
    public async Task A_parking_with_future_bookings_stays_published()
    {
        var (parking, client) = await ParkingAsync(ParkingStatus.Published);
        _api.FutureBookings.BookParking(parking.Id);

        await AssertProblemAsync(
            await client.PostAsync(UnpublishOf(parking), null), HttpStatusCode.Conflict, BuilderProblemTypes.HasFutureBookings);

        Assert.Equal(ParkingStatus.Published, (await StoredAsync(parking))!.Status); // SC-009
        Assert.Contains(await PublishedAsync(), p => p.Id == parking.Id);
    }

    [Fact]
    public async Task A_published_parking_cannot_be_deleted()
    {
        var (parking, client) = await ParkingAsync(ParkingStatus.Published);

        await AssertProblemAsync(await client.DeleteAsync(ParkingUrl(parking)), HttpStatusCode.Conflict, BuilderProblemTypes.ParkingPublished);
        Assert.Equal(ParkingStatus.Published, (await StoredAsync(parking))!.Status);
        Assert.Equal(OneOfEach, await RowsAsync(parking));
    }

    [Fact]
    public async Task A_never_published_draft_is_deleted_with_everything_in_it()
    {
        var (parking, client) = await ParkingAsync(ParkingStatus.Draft);
        Assert.Equal(OneOfEach, await RowsAsync(parking));

        var response = await client.DeleteAsync(ParkingUrl(parking));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(await StoredAsync(parking));
        Assert.Equal(NoneLeft, await RowsAsync(parking));
        Assert.Empty((await client.GetFromJsonAsync<List<ParkingSummary>>("/api/builder/parkings"))!);
    }

    [Fact]
    public async Task A_draft_published_before_is_archived_kept_and_hidden()
    {
        var (parking, client) = await ParkingAsync(ParkingStatus.Published);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(UnpublishOf(parking), null)).StatusCode);
        var space = (await client.GetFromJsonAsync<LevelLayout>($"{ParkingUrl(parking)}/levels/{parking.LevelIds[0]}/layout"))!.Spaces[0].Id;

        var response = await client.DeleteAsync(ParkingUrl(parking));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = (await StoredAsync(parking))!;
        Assert.Equal((ParkingStatus.Archived, true), (stored.Status, stored.EverPublished));
        Assert.Equal(OneOfEach, await RowsAsync(parking)); // kept for M2/M3 (SC-008)
        Assert.Empty((await client.GetFromJsonAsync<List<ParkingSummary>>("/api/builder/parkings"))!);

        // Every endpoint on it answers as if it did not exist (US8 scenario 7).
        var level = parking.LevelIds[0];
        HttpResponseMessage[] calls =
        [
            await client.GetAsync(ParkingUrl(parking)),
            await client.PutAsJsonAsync(ParkingUrl(parking), new SaveParkingRequest("Parking Lac 3", "Rue du Lac Léman, Tunis", null, null, true, [])),
            await client.PostAsync(ParkingUrl(parking) + "/publish", null),
            await client.PostAsync(UnpublishOf(parking), null),
            await client.DeleteAsync(ParkingUrl(parking)),
            await client.PostAsJsonAsync($"{ParkingUrl(parking)}/levels", new LevelNameRequest("Niveau 1")),
            await client.PutAsJsonAsync($"{ParkingUrl(parking)}/levels/{level}", new LevelNameRequest("Niveau 1")),
            await client.PutAsJsonAsync($"{ParkingUrl(parking)}/levels/order", new LevelOrderRequest([level])),
            await client.DeleteAsync($"{ParkingUrl(parking)}/levels/{level}"),
            await client.GetAsync($"{ParkingUrl(parking)}/levels/{level}/layout"),
            await client.PutAsJsonAsync($"{ParkingUrl(parking)}/levels/{level}/layout", LevelLayout.Empty),
        ];
        foreach (var call in calls)
        {
            await AssertProblemAsync(call, HttpStatusCode.NotFound, ProblemTypes.NotFound);
        }

        Assert.Equal(ParkingStatus.Archived, (await StoredAsync(parking))!.Status);
        Assert.Equal(OneOfEach, await RowsAsync(parking));

        // M2 can still resolve it and its spaces for past bookings and payments.
        using var scope = _api.Services.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IParkingDirectory>();
        Assert.Equal(ParkingStatus.Archived, (await directory.FindAsync(parking.Id))!.Status);
        Assert.NotNull(await directory.FindSpaceAsync(space));
        Assert.DoesNotContain(await PublishedAsync(), p => p.Id == parking.Id);
    }

    [Fact]
    public async Task An_unknown_parking_is_not_found()
    {
        var (_, client) = await ParkingAsync(ParkingStatus.Draft);
        var unknown = $"/api/builder/parkings/{Guid.NewGuid()}";

        await AssertProblemAsync(await client.PostAsync(unknown + "/unpublish", null), HttpStatusCode.NotFound, ProblemTypes.NotFound);
        await AssertProblemAsync(await client.DeleteAsync(unknown), HttpStatusCode.NotFound, ProblemTypes.NotFound);
    }

    public static TheoryData<BuilderCaller> Callers => new(BuilderTestData.AllCallers);

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Only_the_owner_unpublishes(BuilderCaller caller)
    {
        var (parking, _) = await ParkingAsync(ParkingStatus.Published);
        using var client = await _api.ClientAsync(caller, parking.OwnerId);

        var response = await client.PostAsync(UnpublishOf(parking), null);

        await AssertAccessAsync(caller, response, HttpStatusCode.OK);
        var expected = BuilderTestData.Refusal(caller) is null ? ParkingStatus.Draft : ParkingStatus.Published;
        Assert.Equal(expected, (await StoredAsync(parking))!.Status);
    }

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Only_the_owner_deletes(BuilderCaller caller)
    {
        var (parking, _) = await ParkingAsync(ParkingStatus.Draft);
        using var client = await _api.ClientAsync(caller, parking.OwnerId);

        var response = await client.DeleteAsync(ParkingUrl(parking));

        await AssertAccessAsync(caller, response, HttpStatusCode.NoContent);
        Assert.Equal(BuilderTestData.Refusal(caller) is not null, await StoredAsync(parking) is not null);
    }

    private static async Task AssertAccessAsync(BuilderCaller caller, HttpResponseMessage response, HttpStatusCode ownerStatus)
    {
        if (BuilderTestData.Refusal(caller) is not { } refusal)
        {
            Assert.Equal(ownerStatus, response.StatusCode);
            return;
        }

        Assert.Equal(refusal.Status, response.StatusCode);
        if (refusal.ProblemType is { } type)
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(type, doc.RootElement.GetProperty("type").GetString());
        }
    }
}
