using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// <c>POST /api/builder/parkings</c>, <c>GET/PUT /api/builder/parkings/{id}</c> (002 tasks.md T021, US1,
/// FR-001–FR-003, FR-025; contracts/api.md "Parkings" and "Access").
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ParkingEndpointsTests(SqlServerFixture sql) : IDisposable
{
    private const string Path = "/api/builder/parkings";

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private static object NewParking(string name = "Parking Lac 2", string? firstLevelName = "Rez-de-chaussée") => new
    {
        name,
        address = "  Rue du Lac Léman, Les Berges du Lac, Tunis ",
        latitude = 36.83812345m,
        longitude = 10.2386m,
        alwaysOpen = false,
        periods = new[]
        {
            new { day = "Friday", opens = "18:00", closes = "02:00" },
            new { day = "Monday", opens = "07:00", closes = "22:00" },
        },
        firstLevelName,
    };

    [Fact]
    public async Task Create_makes_a_draft_with_one_level_and_returns_201()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var client = _api.CreateUserClient(owner);

        var response = await client.PostAsJsonAsync(Path, NewParking());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<ParkingDetails>())!;
        Assert.Equal($"{Path}/{created.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(ParkingStatus.Draft, created.Status);
        Assert.False(created.EverPublished);
        Assert.Equal("Rue du Lac Léman, Les Berges du Lac, Tunis", created.Address);
        Assert.Equal((36.838123m, 10.2386m), (created.Latitude, created.Longitude));
        Assert.Equal(
            [new OpeningPeriodDto("Monday", "07:00", "22:00"), new OpeningPeriodDto("Friday", "18:00", "02:00")],
            created.Periods);
        var level = Assert.Single(created.Levels);
        Assert.Equal(("Rez-de-chaussée", 0, 0), (level.Name, level.Position, level.Spaces));
        Assert.Empty(created.SpaceCodes);
        Assert.Empty(created.ZoneLetters);

        await using var db = sql.CreateBuilderDbContext();
        Assert.Equal(owner, (await db.Parkings.SingleAsync(p => p.Id == created.Id)).OwnerId);
        AssertSame(created, await client.GetFromJsonAsync<ParkingDetails>($"{Path}/{created.Id}"));
    }

    [Fact]
    public async Task Parking_json_has_the_contract_shape()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var response = await _api.CreateUserClient(owner).PostAsJsonAsync(Path, NewParking());

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(
            new[]
            {
                "address", "alwaysOpen", "everPublished", "id", "latitude", "levels", "longitude", "name", "periods", "spaceCodes",
                "status", "zoneLetters",
            }.Order(StringComparer.Ordinal),
            doc.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Draft", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal(
            ["electric", "id", "name", "pmr", "position", "spaces"],
            doc.RootElement.GetProperty("levels")[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["closes", "day", "opens"],
            doc.RootElement.GetProperty("periods")[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_draft_may_be_created_without_location_or_hours()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);

        var response = await _api.CreateUserClient(owner).PostAsJsonAsync(
            Path, new { name = "Parking Lac 2", address = "Rue du Lac", alwaysOpen = false, firstLevelName = "-1" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<ParkingDetails>())!;
        Assert.Null(created.Latitude);
        Assert.Empty(created.Periods);
    }

    public static TheoryData<string, string> InvalidBodies => new()
    {
        { """{"name":"A","address":"Rue du Lac","alwaysOpen":false,"firstLevelName":"0"}""", "name" },
        { """{"name":"Lac 2","address":"Rue","alwaysOpen":false,"firstLevelName":"0"}""", "address" },
        { """{"name":"Lac 2","address":"Rue du Lac","latitude":36.8,"alwaysOpen":false,"firstLevelName":"0"}""", "location" },
        { """{"name":"Lac 2","address":"Rue du Lac","alwaysOpen":false,"periods":[{"day":"Monday","opens":"08:00","closes":"08:00"}],"firstLevelName":"0"}""", "periods" },
        { """{"name":"Lac 2","address":"Rue du Lac","alwaysOpen":false,"firstLevelName":"  "}""", "firstLevelName" },
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task Invalid_create_returns_400_with_the_field_and_creates_nothing(string body, string field)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);

        var response = await _api.CreateUserClient(owner).PostAsync(Path, new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(ProblemTypes.Validation, doc.RootElement.GetProperty("type").GetString());
        Assert.Equal([field], doc.RootElement.GetProperty("errors").EnumerateObject().Select(p => p.Name));
        await using var db = sql.CreateBuilderDbContext();
        Assert.False(await db.Parkings.AnyAsync(p => p.OwnerId == owner));
    }

    [Theory]
    [InlineData(ParkingStatus.Draft)]
    [InlineData(ParkingStatus.Published)]
    public async Task Update_changes_the_details_and_keeps_the_status(ParkingStatus status)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, status);
        var client = _api.CreateUserClient(owner);

        var response = await client.PutAsJsonAsync($"{Path}/{parking.Id}", new
        {
            name = " Parking Centre ",
            address = "Avenue Habib Bourguiba, Tunis",
            latitude = 36.8m,
            longitude = 10.18m,
            alwaysOpen = false,
            periods = new[] { new { day = "Saturday", opens = "09:00", closes = "13:00" } },
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<ParkingDetails>())!;
        Assert.Equal(("Parking Centre", status), (updated.Name, updated.Status));
        Assert.Equal([new OpeningPeriodDto("Saturday", "09:00", "13:00")], updated.Periods); // Monday's row is gone
        AssertSame(updated, await client.GetFromJsonAsync<ParkingDetails>($"{Path}/{parking.Id}"));
    }

    [Fact]
    public async Task Always_open_keeps_the_days_so_turning_it_off_restores_them()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        var client = _api.CreateUserClient(owner);

        var response = await client.PutAsJsonAsync($"{Path}/{parking.Id}", new
        {
            name = "Parking Lac 2",
            address = "Rue du Lac Léman, Tunis",
            alwaysOpen = true,
            periods = new[] { new { day = "Monday", opens = "07:00", closes = "22:00" } },
        });

        var updated = (await response.Content.ReadFromJsonAsync<ParkingDetails>())!;
        Assert.True(updated.AlwaysOpen);
        Assert.Equal([new OpeningPeriodDto("Monday", "07:00", "22:00")], updated.Periods);
        Assert.Null(updated.Latitude); // the location may be cleared while editing
    }

    [Fact]
    public async Task Invalid_update_returns_400_and_changes_nothing()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);

        var response = await _api.CreateUserClient(owner).PutAsJsonAsync(
            $"{Path}/{parking.Id}", new { name = "", address = "Rue du Lac Léman, Tunis", alwaysOpen = false });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var db = sql.CreateBuilderDbContext();
        Assert.Equal("Parking Lac 2", (await db.Parkings.SingleAsync(p => p.Id == parking.Id)).Name);
    }

    [Fact]
    public async Task An_archived_or_unknown_parking_is_not_found()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var archived = await _api.SeedParkingAsync(owner, ParkingStatus.Archived);
        var client = _api.CreateUserClient(owner);

        foreach (var id in new[] { archived.Id, Guid.NewGuid() })
        {
            var get = await client.GetAsync($"{Path}/{id}");
            var put = await client.PutAsJsonAsync($"{Path}/{id}", new { name = "Lac 2", address = "Rue du Lac", alwaysOpen = true });

            Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
            Assert.Equal(ProblemTypes.NotFound, await ProblemTypeAsync(put));
        }
    }

    public static TheoryData<BuilderCaller> Callers => new(BuilderTestData.AllCallers);

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task Get_and_update_are_for_the_owner_only(BuilderCaller caller)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        using var client = await _api.ClientAsync(caller, owner);

        var get = await client.GetAsync($"{Path}/{parking.Id}");
        var put = await client.PutAsJsonAsync(
            $"{Path}/{parking.Id}", new { name = "Pris", address = "Rue du Lac", alwaysOpen = true });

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
            Assert.Equal(type, await ProblemTypeAsync(get));
        }

        await using var db = sql.CreateBuilderDbContext();
        Assert.Equal("Parking Lac 2", (await db.Parkings.SingleAsync(p => p.Id == parking.Id)).Name);
    }

    [Theory]
    [InlineData(BuilderCaller.Driver)]
    [InlineData(BuilderCaller.Administrator)]
    [InlineData(BuilderCaller.Anonymous)]
    [InlineData(BuilderCaller.Suspended)]
    public async Task Only_an_active_parking_owner_may_create(BuilderCaller caller)
    {
        using var client = await _api.ClientAsync(caller, Guid.Empty);
        var name = $"Refused {Guid.NewGuid():N}"[..30];

        var response = await client.PostAsJsonAsync(Path, NewParking(name));

        Assert.Equal(BuilderTestData.Refusal(caller)!.Value.Status, response.StatusCode);
        await using var db = sql.CreateBuilderDbContext();
        Assert.False(await db.Parkings.AnyAsync(p => p.Name == name));
    }

    /// <summary>Same details, lists included (records compare lists by reference).</summary>
    private static void AssertSame(ParkingDetails expected, ParkingDetails? actual) =>
        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));

    private static async Task<string?> ProblemTypeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("type").GetString();
    }
}
