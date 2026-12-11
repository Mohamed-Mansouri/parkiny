using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// <c>GET/PUT /api/builder/parkings/{id}/levels/{levelId}/layout</c> (002 tasks.md T039, US3; contracts/api.md
/// "Layout of a level"; research.md B3, B7, B9): whole replace in one transaction, refused saves change
/// nothing, soft delete once ever published, last save wins, access.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class LayoutEndpointsTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private static string PathOf(SeededParking parking, int level = 0) =>
        $"/api/builder/parkings/{parking.Id}/levels/{parking.LevelIds[level]}/layout";

    private static ZoneDto Zone(string letter = "A", Guid? id = null) =>
        new(id ?? Guid.NewGuid(), letter, 400, 300, 600, 100, 0, 10, 90);

    private static SpaceDto Space(string code, Guid? zoneId = null, Guid? id = null, double x = 130) =>
        new(id ?? Guid.NewGuid(), zoneId, code, SpaceType.Standard, false, x, 300, 50, 100, 0);

    private static LevelLayout Layout(IReadOnlyList<ZoneDto>? zones = null, IReadOnlyList<SpaceDto>? spaces = null,
        IReadOnlyList<AisleDto>? aisles = null, IReadOnlyList<EntranceDto>? entrances = null) =>
        new(zones ?? [], spaces ?? [], aisles ?? [], entrances ?? []);

    private async Task<(SeededParking Parking, HttpClient Client)> OwnerWithParkingAsync(
        ParkingStatus status = ParkingStatus.Draft, params string[] levels)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, status, levelNames: levels);
        return (parking, _api.CreateUserClient(owner));
    }

    [Fact]
    public async Task A_new_level_has_an_empty_layout()
    {
        var (parking, client) = await OwnerWithParkingAsync();

        var layout = await client.GetFromJsonAsync<LevelLayout>(PathOf(parking));

        Assert.Equivalent(LevelLayout.Empty, layout);
    }

    [Fact]
    public async Task A_saved_layout_comes_back_as_stored()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var zone = Zone();
        var layout = Layout(
            [zone],
            [Space("a01", zone.Id) with { Type = SpaceType.Pmr }, Space("P01", x: 900) with { OutOfService = true, Rotation = 90 }],
            [new AisleDto(Guid.NewGuid(), 600, 600, 70, 500, 270, AisleDirection.OneWay)],
            [new EntranceDto(Guid.NewGuid(), 50, 600, EntranceKind.EntranceExit)]);

        var response = await client.PutAsJsonAsync(PathOf(parking), layout);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = (await response.Content.ReadFromJsonAsync<LevelLayout>())!;
        Assert.Equal(["A01", "P01"], saved.Spaces.Select(s => s.Code)); // upper-cased
        Assert.Equivalent(LayoutValidation.Normalize(layout), saved, strict: true);
        Assert.Equivalent(saved, await client.GetFromJsonAsync<LevelLayout>(PathOf(parking)), strict: true);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(["aisles", "entrances", "spaces", "zones"], doc.RootElement.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Pmr", doc.RootElement.GetProperty("spaces")[0].GetProperty("type").GetString());
        Assert.Equal("OneWay", doc.RootElement.GetProperty("aisles")[0].GetProperty("direction").GetString());
    }

    [Fact]
    public async Task A_whole_replace_inserts_updates_and_removes()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var zone = Zone();
        var kept = Space("A01", zone.Id);
        var gone = Space("A02", zone.Id, x: 200);
        var aisle = new AisleDto(Guid.NewGuid(), 600, 600, 70, 500, 270, AisleDirection.TwoWay);
        await client.PutAsJsonAsync(PathOf(parking), Layout([zone], [kept, gone], [aisle], [new EntranceDto(Guid.NewGuid(), 10, 10, EntranceKind.Exit)]));

        var added = Space("B01", x: 1000);
        var second = Layout(
            [],
            [kept with { ZoneId = null, Code = "A10", X = 700 }, added],
            [aisle with { Direction = AisleDirection.OneWay }],
            []);
        var saved = (await (await client.PutAsJsonAsync(PathOf(parking), second)).Content.ReadFromJsonAsync<LevelLayout>())!;

        Assert.Equivalent(second, saved, strict: true);
        await using var db = sql.CreateBuilderDbContext();
        Assert.False(await db.Spaces.AnyAsync(s => s.Id == gone.Id)); // never published: deleted
        Assert.False(await db.Zones.AnyAsync(z => z.Id == zone.Id));
        Assert.False(await db.Entrances.AnyAsync(e => e.LevelId == parking.LevelIds[0]));
    }

    [Fact]
    public async Task Removing_spaces_of_an_ever_published_parking_keeps_their_rows()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Published);
        var zone = Zone();
        var space = Space("A01", zone.Id);
        await client.PutAsJsonAsync(PathOf(parking), Layout([zone], [space]));

        // The zone and its space go; a new space reuses the freed code.
        var reused = Space("A01", x: 700);
        var response = await client.PutAsJsonAsync(PathOf(parking), Layout(spaces: [reused]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = sql.CreateBuilderDbContext();
        var row = await db.Spaces.SingleAsync(s => s.Id == space.Id);
        Assert.NotNull(row.RemovedAt);
        Assert.Null(row.ZoneId);
        Assert.False(await db.Zones.AnyAsync(z => z.Id == zone.Id));
        Assert.Equal([reused.Id], (await client.GetFromJsonAsync<LevelLayout>(PathOf(parking)))!.Spaces.Select(s => s.Id));
    }

    [Fact]
    public async Task A_code_used_on_another_level_is_refused_with_its_codes_and_nothing_is_saved()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "Niveau -1", "Niveau 0");
        await client.PutAsJsonAsync(PathOf(parking, 0), Layout(spaces: [Space("A01"), Space("A02", x: 200)]));

        var response = await client.PutAsJsonAsync(PathOf(parking, 1), Layout(spaces: [Space("a02"), Space("A01", x: 200), Space("B01", x: 300)]));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(BuilderProblemTypes.DuplicateSpaceCode, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal(["A01", "A02"], doc.RootElement.GetProperty("codes").EnumerateArray().Select(c => c.GetString()));
        Assert.Empty((await client.GetFromJsonAsync<LevelLayout>(PathOf(parking, 1)))!.Spaces);
    }

    [Fact]
    public async Task A_zone_letter_used_on_another_level_is_a_validation_error()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "Niveau -1", "Niveau 0");
        await client.PutAsJsonAsync(PathOf(parking, 0), Layout([Zone("A")]));

        var response = await client.PutAsJsonAsync(PathOf(parking, 1), Layout([Zone("B"), Zone("A") with { Y = 600 }]));

        await AssertValidationAsync(response, "zones[1].letter");
        Assert.Empty((await client.GetFromJsonAsync<LevelLayout>(PathOf(parking, 1)))!.Zones);
    }

    [Fact]
    public async Task An_id_of_another_level_or_parking_is_a_validation_error()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "Niveau -1", "Niveau 0");
        var other = Space("A01");
        await client.PutAsJsonAsync(PathOf(parking, 0), Layout(spaces: [other]));
        var foreignParking = await _api.SeedParkingAsync(await _api.SeedUserAsync([Role.ParkingOwner]));
        var foreignSpace = await _api.SeedSpaceAsync(foreignParking, foreignParking.LevelIds[0], "Z01");

        var sameParking = await client.PutAsJsonAsync(PathOf(parking, 1), Layout(spaces: [Space("B01"), other with { Code = "B02", X = 300 }]));
        var otherParking = await client.PutAsJsonAsync(PathOf(parking, 1), Layout(spaces: [Space("B03") with { Id = foreignSpace }]));

        await AssertValidationAsync(sameParking, "spaces[1].id");
        await AssertValidationAsync(otherParking, "spaces[0].id");
        await using var db = sql.CreateBuilderDbContext();
        Assert.Equal(parking.LevelIds[0], (await db.Spaces.SingleAsync(s => s.Id == other.Id)).LevelId);
        Assert.Equal("Z01", (await db.Spaces.SingleAsync(s => s.Id == foreignSpace)).Code);
    }

    [Fact]
    public async Task An_invalid_shape_is_refused_with_its_key()
    {
        var (parking, client) = await OwnerWithParkingAsync();

        var response = await client.PutAsJsonAsync(PathOf(parking), Layout(spaces: [Space("A01"), Space("A 2", x: 300)]));

        await AssertValidationAsync(response, "spaces[1].code");
    }

    [Fact]
    public async Task An_unknown_type_is_an_unreadable_body()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        const string body = """{"zones":[],"spaces":[{"id":"6b0f7c2e-0c55-4a52-9a52-1f8f3f1f0c11","code":"A01","type":"Vip","outOfService":false,"x":100,"y":100,"width":50,"length":100,"rotation":0}],"aisles":[],"entrances":[]}""";

        var response = await client.PutAsync(PathOf(parking), new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Removing_a_booked_space_is_refused_with_its_code()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Published);
        var booked = Space("A01");
        await client.PutAsJsonAsync(PathOf(parking), Layout(spaces: [booked, Space("A02", x: 300)]));
        _api.FutureBookings.BookSpaces(booked.Id);

        var response = await client.PutAsJsonAsync(PathOf(parking), Layout(spaces: [Space("A03", x: 500)]));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(BuilderProblemTypes.SpacesBooked, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal(["A01"], doc.RootElement.GetProperty("codes").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal(["A01", "A02"], (await client.GetFromJsonAsync<LevelLayout>(PathOf(parking)))!.Spaces.Select(s => s.Code));
    }

    [Fact]
    public async Task The_last_save_wins()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var space = Space("A01");

        await client.PutAsJsonAsync(PathOf(parking), Layout(spaces: [space]));
        await client.PutAsJsonAsync(PathOf(parking), Layout(spaces: [space with { Code = "A05", X = 800 }]));

        var stored = Assert.Single((await client.GetFromJsonAsync<LevelLayout>(PathOf(parking)))!.Spaces);
        Assert.Equal(("A05", 800d), (stored.Code, stored.X));
    }

    [Fact]
    public async Task Saving_details_after_the_layout_lists_its_codes_and_letters()
    {
        var (parking, client) = await OwnerWithParkingAsync();
        var zone = Zone("C");
        await client.PutAsJsonAsync(PathOf(parking), Layout([zone], [Space("C01", zone.Id)]));

        var details = await client.GetFromJsonAsync<ParkingDetails>($"/api/builder/parkings/{parking.Id}");

        Assert.Equal(["C01"], details!.SpaceCodes);
        Assert.Equal(["C"], details.ZoneLetters);
        Assert.Equal(1, details.Levels[0].Spaces);
    }

    [Fact]
    public async Task A_removed_level_an_archived_parking_or_an_unknown_level_is_not_found()
    {
        var (parking, client) = await OwnerWithParkingAsync(ParkingStatus.Draft, "Niveau -1", "Niveau 0");
        var archived = await _api.SeedParkingAsync(parking.OwnerId, ParkingStatus.Archived);
        await using (var db = sql.CreateBuilderDbContext())
        {
            await db.Levels.Where(l => l.Id == parking.LevelIds[1])
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.RemovedAt, DateTimeOffset.UtcNow));
        }

        foreach (var path in new[]
                 {
                     PathOf(parking, 1),
                     PathOf(archived),
                     $"/api/builder/parkings/{parking.Id}/levels/{Guid.NewGuid()}/layout",
                     $"/api/builder/parkings/{parking.Id}/levels/{archived.LevelIds[0]}/layout",
                 })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(path, LevelLayout.Empty)).StatusCode);
        }
    }

    public static TheoryData<BuilderCaller> Callers => new(BuilderTestData.AllCallers);

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Only_the_owner_reads_and_saves_a_layout(BuilderCaller caller)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        using var client = await _api.ClientAsync(caller, owner);

        var get = await client.GetAsync(PathOf(parking));
        var put = await client.PutAsJsonAsync(PathOf(parking), Layout(spaces: [Space("X01")]));

        if (BuilderTestData.Refusal(caller) is not { } refusal)
        {
            Assert.Equal(HttpStatusCode.OK, get.StatusCode);
            Assert.Equal(HttpStatusCode.OK, put.StatusCode);
            return;
        }

        Assert.Equal(refusal.Status, get.StatusCode);
        Assert.Equal(refusal.Status, put.StatusCode);
        if (refusal.ProblemType is { } type)
        {
            using var doc = JsonDocument.Parse(await put.Content.ReadAsStringAsync());
            Assert.Equal(type, doc.RootElement.GetProperty("type").GetString());
        }

        await using var db = sql.CreateBuilderDbContext();
        Assert.False(await db.Spaces.AnyAsync(s => s.ParkingId == parking.Id));
    }

    private static async Task AssertValidationAsync(HttpResponseMessage response, string key)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
        Assert.Contains(key, doc.RootElement.GetProperty("errors").EnumerateObject().Select(p => p.Name));
    }
}
