using System.Net;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// A level image follows its level (003 T018; data-model.md LevelImage "Lifecycle", FR-005): deleted with
/// the level, also when the level is only soft-deleted; deleted with a never-published parking; kept when
/// the parking is archived; never carried by <see cref="IParkingDirectory"/> or the layout.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class LevelImageLifecycleTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deleting_a_level_removes_its_image(bool everPublished)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, ParkingStatus.Draft, everPublished, "Niveau -1", "Niveau 0");
        await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        await _api.SeedLevelImageAsync(parking.LevelIds[1]);
        using var client = _api.CreateUserClient(owner);

        var response = await client.DeleteAsync($"/api/builder/parkings/{parking.Id}/levels/{parking.LevelIds[0]}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, await _api.CountLevelImagesAsync(parking.LevelIds[0]));
        Assert.Equal(1, await _api.CountLevelImagesAsync(parking.LevelIds[1]));
        await using var db = sql.CreateBuilderDbContext();
        // Ever published: the level itself stays, soft-deleted (002 B9); its image doesn't.
        Assert.Equal(everPublished, await db.Levels.AnyAsync(l => l.Id == parking.LevelIds[0]));
    }

    [Fact]
    public async Task Deleting_a_never_published_parking_removes_its_images()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, levelNames: ["Niveau -1", "Niveau 0"]);
        await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        await _api.SeedLevelImageAsync(parking.LevelIds[1]);
        using var client = _api.CreateUserClient(owner);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/builder/parkings/{parking.Id}")).StatusCode);

        Assert.Equal(0, await _api.CountLevelImagesAsync([.. parking.LevelIds]));
    }

    [Fact]
    public async Task Archiving_a_parking_keeps_its_images()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, ParkingStatus.Draft, everPublished: true);
        await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        using var client = _api.CreateUserClient(owner);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/builder/parkings/{parking.Id}")).StatusCode);

        await using var db = sql.CreateBuilderDbContext();
        Assert.Equal(ParkingStatus.Archived, (await db.Parkings.SingleAsync(p => p.Id == parking.Id)).Status);
        Assert.Equal(1, await _api.CountLevelImagesAsync(parking.LevelIds[0]));
    }

    [Fact]
    public async Task The_layout_never_carries_the_image()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        await _api.SeedLevelImageAsync(parking.LevelIds[0]);
        using var client = _api.CreateUserClient(owner);

        var json = await client.GetStringAsync($"/api/builder/parkings/{parking.Id}/levels/{parking.LevelIds[0]}/layout");

        Assert.DoesNotContain("image", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_parking_directory_has_no_image_data()
    {
        // What M2 reads: no member of the directory's types holds bytes or names an image (FR-005).
        var types = new[] { typeof(PublishedParking), typeof(PublishedSpace), typeof(ParkingReference), typeof(SpaceReference) };
        var members = types.SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)).ToList();

        Assert.NotEmpty(members);
        Assert.DoesNotContain(members, p => p.PropertyType == typeof(byte[]) || p.Name.Contains("Image", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(typeof(IParkingDirectory).GetMethods(), m => m.Name.Contains("Image", StringComparison.OrdinalIgnoreCase));
    }
}
