using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Core.Auth;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Api.Modules.ParkingBuilder.Parkings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// M1 foundation against SQL Server (002 tasks.md T009–T013, T016–T018): the <c>builder</c> schema's rules
/// (data-model.md), <see cref="ParkingAccess"/> (B15) and the module wiring.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class BuilderFoundationTests(SqlServerFixture sql) : IDisposable
{
    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task A_space_code_is_unique_in_the_parking_across_levels()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, levelNames: ["Niveau -1", "Niveau 0"]);
        await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01");

        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => _api.SeedSpaceAsync(parking, parking.LevelIds[1], "A01"));

        Assert.IsType<SqlException>(duplicate.InnerException);
    }

    [Fact]
    public async Task A_removed_space_frees_its_code_and_two_parkings_may_share_a_code()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, ParkingStatus.Published);
        var other = await _api.SeedParkingAsync(owner);
        var removed = await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01");
        await using (var db = sql.CreateBuilderDbContext())
        {
            await db.Spaces.Where(s => s.Id == removed).ExecuteUpdateAsync(s => s.SetProperty(x => x.RemovedAt, DateTimeOffset.UtcNow));
        }

        await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01");
        await _api.SeedSpaceAsync(other, other.LevelIds[0], "A01");

        await using var check = sql.CreateBuilderDbContext();
        Assert.Equal(2, await check.Spaces.CountAsync(s => s.ParkingId == parking.Id && s.Code == "A01"));
    }

    [Fact]
    public async Task A_level_name_is_unique_in_the_parking_ignoring_case()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        await using var db = sql.CreateBuilderDbContext();
        db.Levels.Add(new Level { Id = Guid.NewGuid(), ParkingId = parking.Id, Name = "NIVEAU 0", Position = 1 });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Deleting_a_parking_deletes_everything_it_holds()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, levelNames: ["Niveau -1", "Niveau 0"]);
        var zone = await _api.SeedZoneAsync(parking.LevelIds[0]);
        await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01", zoneId: zone);
        await _api.SeedSpaceAsync(parking, parking.LevelIds[1], "B01");
        await _api.SeedEntranceAsync(parking.LevelIds[1]);
        await using (var db = sql.CreateBuilderDbContext())
        {
            db.Aisles.Add(new Aisle { Id = Guid.NewGuid(), LevelId = parking.LevelIds[0], X = 400, Y = 400, Width = 600, Length = 60 });
            await db.SaveChangesAsync();
        }

        await using (var db = sql.CreateBuilderDbContext())
        {
            await db.Parkings.Where(p => p.Id == parking.Id).ExecuteDeleteAsync();
        }

        await using var check = sql.CreateBuilderDbContext();
        Assert.False(await check.Levels.AnyAsync(l => l.ParkingId == parking.Id));
        Assert.False(await check.Spaces.AnyAsync(s => s.ParkingId == parking.Id));
        Assert.False(await check.Zones.AnyAsync(z => z.Id == zone));
        Assert.False(await check.Aisles.AnyAsync(a => parking.LevelIds.Contains(a.LevelId)));
        Assert.False(await check.Entrances.AnyAsync(e => parking.LevelIds.Contains(e.LevelId)));
        Assert.False(await check.OpeningPeriods.AnyAsync(o => o.ParkingId == parking.Id));
    }

    [Fact]
    public async Task A_zone_can_be_deleted_once_its_spaces_no_longer_point_to_it()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner);
        var zone = await _api.SeedZoneAsync(parking.LevelIds[0]);
        var space = await _api.SeedSpaceAsync(parking, parking.LevelIds[0], "A01", zoneId: zone);

        await using (var db = sql.CreateBuilderDbContext())
        {
            // NO ACTION key (data-model.md "Relationships"): the zone can't go while a space points to it.
            await Assert.ThrowsAsync<SqlException>(() => db.Zones.Where(z => z.Id == zone).ExecuteDeleteAsync());

            await db.Spaces.Where(s => s.ZoneId == zone).ExecuteUpdateAsync(s => s.SetProperty(x => x.ZoneId, (Guid?)null));
            await db.Zones.Where(z => z.Id == zone).ExecuteDeleteAsync();
        }

        await using var check = sql.CreateBuilderDbContext();
        Assert.Null((await check.Spaces.SingleAsync(s => s.Id == space)).ZoneId);
    }

    [Fact]
    public async Task Parking_access_finds_only_the_callers_parkings_that_are_not_archived()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var otherOwner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var draft = await _api.SeedParkingAsync(owner);
        var published = await _api.SeedParkingAsync(owner, ParkingStatus.Published);
        var archived = await _api.SeedParkingAsync(owner, ParkingStatus.Archived);
        var others = await _api.SeedParkingAsync(otherOwner);

        await using var db = sql.CreateBuilderDbContext();
        var access = new ParkingAccess(db, new Caller(owner));

        Assert.NotNull(await access.FindParkingAsync(draft.Id));
        Assert.NotNull(await access.FindParkingAsync(published.Id));
        Assert.Null(await access.FindParkingAsync(archived.Id));
        Assert.Null(await access.FindParkingAsync(others.Id));
        Assert.Null(await access.FindParkingAsync(Guid.NewGuid()));
        Assert.Equal(
            new[] { draft.Id, published.Id }.Order(),
            (await access.OwnedParkings().Select(p => p.Id).ToListAsync()).Order());
        Assert.Empty(await new ParkingAccess(db, new Caller(null)).OwnedParkings().ToListAsync());
    }

    [Fact]
    public async Task Parking_access_finds_a_level_only_in_its_parking_and_not_removed()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);
        var parking = await _api.SeedParkingAsync(owner, ParkingStatus.Published, levelNames: ["Niveau -1", "Niveau 0"]);
        var otherParking = await _api.SeedParkingAsync(owner);
        await using (var db = sql.CreateBuilderDbContext())
        {
            await db.Levels.Where(l => l.Id == parking.LevelIds[1])
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.RemovedAt, DateTimeOffset.UtcNow));
        }

        await using var context = sql.CreateBuilderDbContext();
        var access = new ParkingAccess(context, new Caller(owner));

        var found = await access.FindLevelAsync(parking.Id, parking.LevelIds[0]);
        Assert.Equal((parking.Id, parking.LevelIds[0]), (found!.Value.Parking.Id, found.Value.Level.Id));
        Assert.Null(await access.FindLevelAsync(parking.Id, parking.LevelIds[1])); // removed
        Assert.Null(await access.FindLevelAsync(parking.Id, otherParking.LevelIds[0])); // another parking's level
        Assert.Null(await new ParkingAccess(context, new Caller(Guid.NewGuid())).FindLevelAsync(parking.Id, parking.LevelIds[0]));
    }

    [Fact]
    public void The_app_registers_the_module_with_the_test_bookings()
    {
        using var scope = _api.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ParkingBuilderDbContext>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ParkingAccess>());
        Assert.Same(_api.FutureBookings, scope.ServiceProvider.GetRequiredService<IFutureBookings>());
    }

    [Fact]
    public async Task The_fake_bookings_report_only_what_a_test_marked()
    {
        var booked = Guid.NewGuid();
        var free = Guid.NewGuid();
        var parking = Guid.NewGuid();
        _api.FutureBookings.BookSpaces(booked);
        _api.FutureBookings.BookParking(parking);

        Assert.Equal([booked], await _api.FutureBookings.BookedSpacesAsync([booked, free]));
        Assert.True(await _api.FutureBookings.HasAnyAsync(parking));
        Assert.False(await _api.FutureBookings.HasAnyAsync(Guid.NewGuid()));

        _api.FutureBookings.Clear();
        Assert.Empty(await _api.FutureBookings.BookedSpacesAsync([booked]));
    }

    [Fact]
    public async Task Test_callers_are_who_they_claim_to_be()
    {
        var owner = await _api.SeedUserAsync([Role.ParkingOwner]);

        foreach (var caller in BuilderTestData.AllCallers)
        {
            using var client = await _api.ClientAsync(caller, owner);
            var response = await client.GetAsync("/api/test/whoami");
            var expected = caller switch
            {
                BuilderCaller.Anonymous => System.Net.HttpStatusCode.Unauthorized,
                BuilderCaller.Suspended => System.Net.HttpStatusCode.Forbidden,
                _ => System.Net.HttpStatusCode.OK,
            };
            Assert.True(expected == response.StatusCode, $"{caller}: {response.StatusCode}");
        }
    }

    /// <summary>A fixed caller for <see cref="ParkingAccess"/>.</summary>
    private sealed class Caller(Guid? userId) : ICurrentUser
    {
        public Guid? UserId => userId;

        public IReadOnlyList<Role> Roles => [Role.ParkingOwner];

        public bool IsOnboarding => false;

        public bool IsSuspended => false;

        public bool IsInRole(Role role) => Roles.Contains(role);
    }
}
