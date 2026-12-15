using Microsoft.EntityFrameworkCore;
using Parkiny.Api.Modules.Bookings.Data;
using Parkiny.Api.Modules.Core.Data;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>A seeded Driver and the ids of their vehicles, in the order of the plates given.</summary>
public sealed record SeededDriver(Guid Id, IReadOnlyList<Guid> VehicleIds);

/// <summary>A seeded space: what M2 copies into a booking.</summary>
public sealed record SeededSpace(Guid Id, Guid LevelId, string LevelName, string Code, SpaceType Type, bool OutOfService);

/// <summary>A seeded parking with its spaces (level by level, then code).</summary>
public sealed record BookingParking(Guid Id, Guid OwnerId, IReadOnlyList<SeededSpace> Spaces)
{
    public SeededSpace Space(string code) => Spaces.Single(s => s.Code == code);
}

/// <summary>
/// Seeds the data of quickstart.md "Data for the checks" directly in the core, builder and bookings
/// tables (004 T019): Owners, parkings near Les Berges du Lac, Drivers with vehicles, bookings.
/// </summary>
public static class BookingTestData
{
    /// <summary>Les Berges du Lac, Tunis: the search centre of the scenarios.</summary>
    public const double LacLatitude = 36.8381;
    public const double LacLongitude = 10.2386;

    /// <summary>A space to seed: its code, type and level (index into the parking's levels).</summary>
    public sealed record SpaceSeed(string Code, SpaceType Type = SpaceType.Standard, bool OutOfService = false, int Level = 0);

    /// <summary>P1 of quickstart.md: 10 spaces on one level, 2 PMR, 1 electric, 1 out of service.</summary>
    public static readonly SpaceSeed[] P1Spaces =
    [
        new("A01"), new("A02"), new("A03"), new("A04"), new("A05"), new("A06"),
        new("A07", SpaceType.Pmr), new("A08", SpaceType.Pmr), new("A09", SpaceType.Electric), new("A10", OutOfService: true),
    ];

    public static Task<Guid> SeedOwnerAsync(this ParkinyApiFactory api) => api.SeedUserAsync([Role.ParkingOwner]);

    /// <summary>An active Driver with one vehicle per plate (none when no plate is given).</summary>
    public static async Task<SeededDriver> SeedDriverAsync(
        this ParkinyApiFactory api, string displayName = "Test Driver", UserStatus status = UserStatus.Active, params string[] plates)
    {
        var id = await api.SeedUserAsync([Role.Driver], status);
        await using var db = api.Sql.CreateDbContext();
        await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, displayName));
        var vehicles = plates
            .Select(p => new Vehicle { Id = Guid.NewGuid(), UserId = id, Plate = p, Type = VehicleType.Car, CreatedAt = DateTimeOffset.UtcNow })
            .ToList();
        db.Vehicles.AddRange(vehicles);
        await db.SaveChangesAsync();
        return new SeededDriver(id, vehicles.Select(v => v.Id).ToList());
    }

    /// <summary>
    /// A parking of <paramref name="ownerId"/> at the given place, open 24/7 unless
    /// <paramref name="openingPeriods"/> is given, with one level per name and the given spaces.
    /// </summary>
    public static async Task<BookingParking> SeedBookingParkingAsync(
        this ParkinyApiFactory api,
        Guid ownerId,
        ParkingStatus status = ParkingStatus.Published,
        string name = "Parking Lac 1",
        double latitude = LacLatitude,
        double longitude = LacLongitude,
        IReadOnlyList<DayPeriod>? openingPeriods = null,
        IReadOnlyList<string>? levelNames = null,
        IReadOnlyList<SpaceSeed>? spaces = null)
    {
        levelNames ??= ["Niveau 0"];
        spaces ??= P1Spaces;
        var now = DateTimeOffset.UtcNow;
        var levels = levelNames.Select((n, i) => new Level { Id = Guid.NewGuid(), Name = n, Position = i }).ToList();
        var parking = new Parking
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Name = name,
            Address = "Rue du Lac Léman, Les Berges du Lac, Tunis",
            Latitude = (decimal)latitude,
            Longitude = (decimal)longitude,
            AlwaysOpen = openingPeriods is null,
            Status = status,
            EverPublished = status != ParkingStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now,
            OpeningPeriods = (openingPeriods ?? [])
                .Select(p => new OpeningPeriod { DayOfWeek = (byte)p.Day, Opens = p.Opens, Closes = p.Closes })
                .ToList(),
            Levels = levels,
        };

        var seeded = new List<SeededSpace>();
        foreach (var (seed, i) in spaces.Select((s, i) => (s, i)))
        {
            var level = levels[seed.Level];
            var space = new Space
            {
                Id = Guid.NewGuid(),
                ParkingId = parking.Id,
                LevelId = level.Id,
                Code = seed.Code,
                Type = seed.Type,
                OutOfService = seed.OutOfService,
                X = 100 + (60 * i),
                Y = 100,
                Width = 50,
                Length = 100,
            };
            level.Spaces.Add(space);
            seeded.Add(new SeededSpace(space.Id, level.Id, level.Name, space.Code, space.Type, space.OutOfService));
        }

        await using var db = api.Sql.CreateBuilderDbContext();
        db.Parkings.Add(parking);
        await db.SaveChangesAsync();
        return new BookingParking(parking.Id, ownerId, seeded);
    }

    /// <summary>
    /// Stores a booking directly (no rule is checked), for the stories that read or change bookings.
    /// Times are UTC.
    /// </summary>
    public static async Task<Booking> SeedBookingAsync(
        this ParkinyApiFactory api,
        BookingParking parking,
        SeededSpace space,
        SeededDriver driver,
        DateTime startUtc,
        DateTime endUtc,
        BookingState status = BookingState.Confirmed,
        int vehicle = 0,
        string plate = "123TU4567")
    {
        var booking = new Booking
        {
            Id = Guid.NewGuid(),
            Code = CheckInCode.New(),
            DriverId = driver.Id,
            VehicleId = driver.VehicleIds[vehicle],
            Plate = plate,
            ParkingId = parking.Id,
            LevelId = space.LevelId,
            SpaceId = space.Id,
            SpaceCode = space.Code,
            LevelName = space.LevelName,
            SpaceType = space.Type,
            PmrCardConfirmed = space.Type == SpaceType.Pmr,
            StartUtc = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc),
            EndUtc = DateTime.SpecifyKind(endUtc, DateTimeKind.Utc),
            Status = status,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        await using var db = api.Sql.CreateBookingsDbContext();
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        return booking;
    }
}
