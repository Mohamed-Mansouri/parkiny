using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Bookings.Flow;
using Parkiny.Api.Modules.Core.Locks;
using Parkiny.Api.Modules.Core.Users;
using Parkiny.Api.Modules.ParkingBuilder.Contracts;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// 004 Foundation (T018): the shared space locks and M2's own locks, the M1 and core additions M2 reads
/// (contracts/services.md, D1, D5, D7), the bookings table and the test clock.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class FoundationTests(SqlServerFixture sql) : IDisposable
{
    /// <summary>How long a blocked lock request is watched before saying it is still waiting.</summary>
    private static readonly TimeSpan Blocked = TimeSpan.FromMilliseconds(500);

    private readonly ParkinyApiFactory _api = new(sql);

    public void Dispose() => _api.Dispose();

    private async Task<T> WithAsync<TService, T>(Func<TService, Task<T>> read)
        where TService : notnull
    {
        using var scope = _api.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<TService>());
    }

    [Fact]
    public async Task Two_sessions_locking_the_same_space_wait_for_each_other()
    {
        var space = Guid.NewGuid();
        await using var first = sql.CreateBookingsDbContext();
        await using var second = sql.CreateBuilderDbContext(); // M1 and M2 contexts share the lock names
        await using var firstTransaction = await first.Database.BeginTransactionAsync();
        await SpaceLocks.AcquireAsync(first.Database, [space]);

        await using var secondTransaction = await second.Database.BeginTransactionAsync();
        var waiting = SpaceLocks.AcquireAsync(second.Database, [space]);
        await Task.WhenAny(waiting, Task.Delay(Blocked));
        Assert.False(waiting.IsCompleted);

        await firstTransaction.CommitAsync();
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        await secondTransaction.RollbackAsync();
    }

    [Fact]
    public async Task Different_spaces_do_not_wait()
    {
        await using var first = sql.CreateBookingsDbContext();
        await using var second = sql.CreateBookingsDbContext();
        await using var firstTransaction = await first.Database.BeginTransactionAsync();
        await SpaceLocks.AcquireAsync(first.Database, [Guid.NewGuid()]);

        await using var secondTransaction = await second.Database.BeginTransactionAsync();
        await SpaceLocks.AcquireAsync(second.Database, [Guid.NewGuid()]).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_released_space_can_be_taken_before_the_transaction_ends()
    {
        var space = Guid.NewGuid();
        await using var first = sql.CreateBookingsDbContext();
        await using var second = sql.CreateBookingsDbContext();
        await using var firstTransaction = await first.Database.BeginTransactionAsync();
        await SpaceLocks.AcquireAsync(first.Database, [space]);
        await SpaceLocks.ReleaseAsync(first.Database, space);

        await using var secondTransaction = await second.Database.BeginTransactionAsync();
        await SpaceLocks.AcquireAsync(second.Database, [space]).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Vehicle_and_driver_locks_block_the_same_vehicle_or_driver()
    {
        var (vehicle, driver) = (Guid.NewGuid(), Guid.NewGuid());
        await using var first = sql.CreateBookingsDbContext();
        await using var second = sql.CreateBookingsDbContext();
        await using var firstTransaction = await first.Database.BeginTransactionAsync();
        await BookingLocks.AcquireAsync(first.Database, vehicle, driver);

        await using var secondTransaction = await second.Database.BeginTransactionAsync();
        var waiting = BookingLocks.AcquireAsync(second.Database, Guid.NewGuid(), driver);
        await Task.WhenAny(waiting, Task.Delay(Blocked));
        Assert.False(waiting.IsCompleted);

        await firstTransaction.RollbackAsync();
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Locks_without_a_transaction_are_refused()
    {
        await using var db = sql.CreateBookingsDbContext();

        await Assert.ThrowsAsync<InvalidOperationException>(() => SpaceLocks.AcquireAsync(db.Database, [Guid.NewGuid()]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => BookingLocks.AcquireAsync(db.Database, Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task Owned_parkings_exclude_archived_ones_and_other_owners()
    {
        var owner = await _api.SeedOwnerAsync();
        var published = await _api.SeedBookingParkingAsync(owner, name: "B published");
        var draft = await _api.SeedBookingParkingAsync(owner, ParkingStatus.Draft, name: "A draft");
        await _api.SeedBookingParkingAsync(owner, ParkingStatus.Archived, name: "C archived");
        await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), name: "Other owner");

        var owned = await WithAsync<IParkingDirectory, IReadOnlyList<ParkingReference>>(d => d.GetOwnedAsync(owner));

        Assert.Equal([draft.Id, published.Id], owned.Select(p => p.Id));
        Assert.All(owned, p => Assert.Equal(owner, p.OwnerId));
    }

    [Fact]
    public async Task Parking_references_carry_the_owner_even_when_archived()
    {
        var owner = await _api.SeedOwnerAsync();
        var archived = await _api.SeedBookingParkingAsync(owner, ParkingStatus.Archived);

        var reference = await WithAsync<IParkingDirectory, ParkingReference?>(d => d.FindAsync(archived.Id));

        Assert.Equal(owner, reference?.OwnerId);
    }

    [Fact]
    public async Task Levels_of_a_published_parking_come_in_order_with_their_layout()
    {
        var owner = await _api.SeedOwnerAsync();
        var parking = await _api.SeedBookingParkingAsync(
            owner,
            levelNames: ["Rez-de-chaussée", "Niveau -1"],
            spaces: [new("B01", Level: 1), new("A01"), new("A02", SpaceType.Pmr)]);

        var levels = await WithAsync<IParkingDirectory, IReadOnlyList<PublishedLevel>?>(d => d.GetLevelsAsync(parking.Id));

        Assert.NotNull(levels);
        Assert.Equal(["Rez-de-chaussée", "Niveau -1"], levels.Select(l => l.Name));
        Assert.Equal(["A01", "A02"], levels[0].Layout.Spaces.Select(s => s.Code));
        Assert.Equal(SpaceType.Pmr, levels[0].Layout.Spaces[1].Type);
        Assert.Equal(["B01"], levels[1].Layout.Spaces.Select(s => s.Code));
    }

    [Theory]
    [InlineData(ParkingStatus.Draft)]
    [InlineData(ParkingStatus.Archived)]
    public async Task Levels_of_an_unpublished_parking_are_not_given(ParkingStatus status)
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync(), status);

        Assert.Null(await WithAsync<IParkingDirectory, IReadOnlyList<PublishedLevel>?>(d => d.GetLevelsAsync(parking.Id)));
        Assert.Null(await WithAsync<IParkingDirectory, IReadOnlyList<PublishedLevel>?>(d => d.GetLevelsAsync(Guid.NewGuid())));
    }

    [Fact]
    public async Task Display_names_are_given_for_known_users_only()
    {
        var amira = await _api.SeedDriverAsync("Amira Ben Salah");
        var karim = await _api.SeedDriverAsync("Karim Jaziri");
        var unknown = Guid.NewGuid();

        var names = await WithAsync<ICoreUserService, IReadOnlyDictionary<Guid, string>>(
            u => u.GetDisplayNamesAsync([amira.Id, karim.Id, amira.Id, unknown]));

        Assert.Equal(2, names.Count);
        Assert.Equal("Amira Ben Salah", names[amira.Id]);
        Assert.Equal("Karim Jaziri", names[karim.Id]);
        Assert.Empty(await WithAsync<ICoreUserService, IReadOnlyDictionary<Guid, string>>(u => u.GetDisplayNamesAsync([])));
    }

    [Fact]
    public async Task Until_m2_registers_its_own_no_space_has_future_booking_slots()
    {
        Assert.Empty(await new NoFutureBookings().ListForSpacesAsync([Guid.NewGuid()]));
        Assert.Empty(await _api.FutureBookings.ListForSpacesAsync([Guid.NewGuid()]));
    }

    [Fact]
    public async Task Bookings_are_stored_with_utc_times_and_codes_are_unique()
    {
        var parking = await _api.SeedBookingParkingAsync(await _api.SeedOwnerAsync());
        var driver = await _api.SeedDriverAsync(plates: ["123TU4567"]);
        var start = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
        var booking = await _api.SeedBookingAsync(parking, parking.Space("A01"), driver, start, start.AddHours(2));

        await using (var db = sql.CreateBookingsDbContext())
        {
            var stored = await db.Bookings.SingleAsync(b => b.Id == booking.Id);
            Assert.Equal(DateTimeKind.Utc, stored.StartUtc.Kind);
            Assert.Equal((start, BookingState.Confirmed, "A01", "Niveau 0"), (stored.StartUtc, stored.Status, stored.SpaceCode, stored.LevelName));
        }

        await using (var db = sql.CreateBookingsDbContext())
        {
            db.Bookings.Add(new Booking
            {
                Id = Guid.NewGuid(),
                Code = booking.Code,
                Plate = "X",
                SpaceCode = "A02",
                LevelName = "Niveau 0",
                StartUtc = start,
                EndUtc = start.AddHours(1),
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public void The_host_uses_the_test_clock()
    {
        _api.Clock.Set(new DateTimeOffset(2026, 12, 14, 11, 0, 0, TimeSpan.Zero));

        var clock = _api.Services.GetRequiredService<TimeProvider>();

        Assert.Same(_api.Clock, clock);
        Assert.Equal(new DateTime(2026, 12, 14, 12, 0, 0), TunisTime.LocalNow(clock));
    }
}
