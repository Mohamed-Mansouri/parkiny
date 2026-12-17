using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// <see cref="IParkingDirectory"/>, what M1 offers M2 (002 tasks.md T065; contracts/services.md; FR-015,
/// FR-023, SC-004; research.md B9): only published parkings and their live spaces are offered; history
/// lookups still find archived parkings and removed spaces. The database is shared with other tests, so
/// lists are checked for the seeded ids only.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ParkingDirectoryTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private async Task<T> WithDirectoryAsync<T>(Func<IParkingDirectory, Task<T>> read)
    {
        using var scope = _api.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<IParkingDirectory>());
    }

    private async Task<SeededParking> SeedAsync(ParkingStatus status, params string[] levels)
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        return await _api.SeedParkingAsync(owner, status, levelNames: levels);
    }

    private async Task RemoveAsync(Guid? spaceId = null, Guid? levelId = null)
    {
        await using var db = sql.CreateBuilderDbContext();
        var now = DateTimeOffset.UtcNow;
        if (spaceId is { } s)
        {
            await db.Spaces.Where(x => x.Id == s).ExecuteUpdateAsync(u => u.SetProperty(x => x.RemovedAt, now));
        }

        if (levelId is { } l)
        {
            await db.Levels.Where(x => x.Id == l).ExecuteUpdateAsync(u => u.SetProperty(x => x.RemovedAt, now));
        }
    }

    [Fact]
    public async Task Only_published_parkings_are_offered_with_their_details_and_hours()
    {
        var published = await SeedAsync(ParkingStatus.Published);
        var draft = await SeedAsync(ParkingStatus.Draft);
        var archived = await SeedAsync(ParkingStatus.Archived);

        var offered = await WithDirectoryAsync(d => d.GetPublishedAsync());

        var parking = Assert.Single(offered, p => p.Id == published.Id);
        Assert.DoesNotContain(offered, p => p.Id == draft.Id || p.Id == archived.Id);
        Assert.Equal(("Parking Lac 2", 36.838100m, 10.238600m), (parking.Name, parking.Latitude, parking.Longitude));
        Assert.Equal([new DayPeriod(0, new TimeOnly(7, 0), new TimeOnly(22, 0))], parking.OpeningPeriods);
        Assert.True(parking.IsOpen(new DateTime(2026, 12, 7, 8, 0, 0))); // a Monday
        Assert.False(parking.IsOpen(new DateTime(2026, 12, 8, 8, 0, 0))); // Tuesday: closed
    }

    [Fact]
    public async Task Spaces_are_offered_for_a_published_parking_only_without_removed_spaces_and_levels()
    {
        var published = await SeedAsync(ParkingStatus.Published, "Niveau -1", "Niveau 0");
        var live = await _api.SeedSpaceAsync(published, published.LevelIds[1], "B01", SpaceType.Electric, outOfService: true);
        var removed = await _api.SeedSpaceAsync(published, published.LevelIds[1], "B02");
        var onRemovedLevel = await _api.SeedSpaceAsync(published, published.LevelIds[0], "A01");
        await RemoveAsync(spaceId: removed, levelId: published.LevelIds[0]);
        var draft = await SeedAsync(ParkingStatus.Draft);
        await _api.SeedSpaceAsync(draft, draft.LevelIds[0], "A01");

        var spaces = await WithDirectoryAsync(d => d.GetSpacesAsync(published.Id));

        var space = Assert.Single(spaces!);
        Assert.Equal(new PublishedSpace(live, published.LevelIds[1], "Niveau 0", "B01", SpaceType.Electric, true), space);
        Assert.DoesNotContain(spaces!, s => s.Id == onRemovedLevel);
        Assert.Null(await WithDirectoryAsync(d => d.GetSpacesAsync(draft.Id)));
        Assert.Null(await WithDirectoryAsync(d => d.GetSpacesAsync(Guid.NewGuid())));
    }

    [Fact]
    public async Task History_lookups_find_archived_parkings_and_removed_spaces()
    {
        var archived = await SeedAsync(ParkingStatus.Archived);
        var space = await _api.SeedSpaceAsync(archived, archived.LevelIds[0], "A07", SpaceType.Pmr);
        await RemoveAsync(spaceId: space);

        var parking = await WithDirectoryAsync(d => d.FindAsync(archived.Id));
        var found = await WithDirectoryAsync(d => d.FindSpaceAsync(space));

        Assert.Equal(new ParkingReference(archived.Id, "Parking Lac 2", "Rue du Lac Léman, Les Berges du Lac, Tunis", ParkingStatus.Archived, archived.OwnerId), parking);
        Assert.Equal(new SpaceReference(space, archived.Id, archived.LevelIds[0], "Niveau 0", "A07", SpaceType.Pmr, Removed: true), found);
        Assert.Null(await WithDirectoryAsync(d => d.FindAsync(Guid.NewGuid())));
        Assert.Null(await WithDirectoryAsync(d => d.FindSpaceAsync(Guid.NewGuid())));
    }

    [Fact]
    public async Task Space_types_are_those_of_live_spaces_drafts_included()
    {
        // 005 T009 (decision D6): what M3's « Tarifs » page offers.
        var draft = await SeedAsync(ParkingStatus.Draft, "Niveau -1", "Niveau 0");
        await _api.SeedSpaceAsync(draft, draft.LevelIds[1], "B01");
        await _api.SeedSpaceAsync(draft, draft.LevelIds[1], "B02");
        var removedPmr = await _api.SeedSpaceAsync(draft, draft.LevelIds[1], "B03", SpaceType.Pmr);
        await _api.SeedSpaceAsync(draft, draft.LevelIds[0], "A01", SpaceType.Electric); // on a level removed below
        await RemoveAsync(spaceId: removedPmr, levelId: draft.LevelIds[0]);
        var empty = await SeedAsync(ParkingStatus.Published);

        Assert.Equal(SpaceType.Standard, Assert.Single((await WithDirectoryAsync(d => d.GetSpaceTypesAsync(draft.Id)))!));
        Assert.Empty((await WithDirectoryAsync(d => d.GetSpaceTypesAsync(empty.Id)))!);
        Assert.Null(await WithDirectoryAsync(d => d.GetSpaceTypesAsync(Guid.NewGuid())));
    }
}
