using System.Net;
using Parkiny.Api.Modules.ParkingBuilder.Data;
using Parkiny.Shared.Core;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>Who calls an M1 endpoint, for the access tests of every story (002 research.md B16).</summary>
public enum BuilderCaller
{
    /// <summary>The Parking Owner who owns the parking.</summary>
    Owner,

    /// <summary>Another active Parking Owner.</summary>
    OtherOwner,

    /// <summary>An active Driver without the Parking Owner role.</summary>
    Driver,

    /// <summary>An active Administrator without the Parking Owner role.</summary>
    Administrator,

    Anonymous,

    /// <summary>A suspended user holding the Parking Owner role.</summary>
    Suspended,
}

/// <summary>A seeded parking: its id and its levels' ids in tab order.</summary>
public sealed record SeededParking(Guid Id, Guid OwnerId, IReadOnlyList<Guid> LevelIds);

/// <summary>
/// Seeds M1 data directly through <see cref="ParkingBuilderDbContext"/> and creates a client for each
/// kind of caller (002 tasks.md T018).
/// </summary>
public static class BuilderTestData
{
    public static readonly BuilderCaller[] AllCallers = Enum.GetValues<BuilderCaller>();

    /// <summary>
    /// A client for the caller. <paramref name="ownerId"/> is used for <see cref="BuilderCaller.Owner"/>;
    /// every other caller is a new user.
    /// </summary>
    public static async Task<HttpClient> ClientAsync(this ParkinyApiFactory api, BuilderCaller caller, Guid ownerId) => caller switch
    {
        BuilderCaller.Owner => api.CreateUserClient(ownerId),
        BuilderCaller.OtherOwner => api.CreateUserClient(await api.SeedUserAsync([Role.ParkingOwner])),
        BuilderCaller.Driver => api.CreateUserClient(await api.SeedUserAsync([Role.Driver])),
        BuilderCaller.Administrator => api.CreateUserClient(await api.SeedUserAsync([Role.Administrator])),
        BuilderCaller.Anonymous => api.CreateAnonymousClient(),
        BuilderCaller.Suspended => api.CreateUserClient(await api.SeedUserAsync([Role.ParkingOwner], UserStatus.Suspended)),
        _ => throw new ArgumentOutOfRangeException(nameof(caller), caller, null),
    };

    /// <summary>
    /// What contracts/api.md "Access" gives a caller who is refused: <c>401</c> anonymous, <c>403
    /// account_suspended</c> suspended, <c>403 forbidden</c> without the role, <c>404 not_found</c> for
    /// another Owner's parking. Null for the owner, who gets the endpoint's own result.
    /// </summary>
    public static (HttpStatusCode Status, string? ProblemType)? Refusal(BuilderCaller caller) => caller switch
    {
        BuilderCaller.Owner => null,
        BuilderCaller.OtherOwner => (HttpStatusCode.NotFound, ProblemTypes.NotFound),
        BuilderCaller.Driver or BuilderCaller.Administrator => (HttpStatusCode.Forbidden, ProblemTypes.Forbidden),
        BuilderCaller.Anonymous => (HttpStatusCode.Unauthorized, null),
        BuilderCaller.Suspended => (HttpStatusCode.Forbidden, ProblemTypes.AccountSuspended),
        _ => throw new ArgumentOutOfRangeException(nameof(caller), caller, null),
    };

    /// <summary>
    /// Adds a parking owned by <paramref name="ownerId"/> with complete details (name, address, location,
    /// open Monday 07:00–22:00) and the given levels (default one, "Niveau 0").
    /// </summary>
    public static async Task<SeededParking> SeedParkingAsync(
        this ParkinyApiFactory api,
        Guid ownerId,
        ParkingStatus status = ParkingStatus.Draft,
        bool? everPublished = null,
        params string[] levelNames)
    {
        if (levelNames.Length == 0)
        {
            levelNames = ["Niveau 0"];
        }

        var now = DateTimeOffset.UtcNow;
        var parking = new Parking
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Name = "Parking Lac 2",
            Address = "Rue du Lac Léman, Les Berges du Lac, Tunis",
            Latitude = 36.838100m,
            Longitude = 10.238600m,
            Status = status,
            EverPublished = everPublished ?? status != ParkingStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now,
            OpeningPeriods = [new OpeningPeriod { DayOfWeek = 0, Opens = new TimeOnly(7, 0), Closes = new TimeOnly(22, 0) }],
            Levels = levelNames.Select((name, i) => new Level { Id = Guid.NewGuid(), Name = name, Position = i }).ToList(),
        };

        await using var db = api.Sql.CreateBuilderDbContext();
        db.Parkings.Add(parking);
        await db.SaveChangesAsync();
        return new SeededParking(parking.Id, ownerId, parking.Levels.Select(l => l.Id).ToList());
    }

    /// <summary>Adds a zone to a level; returns its id.</summary>
    public static async Task<Guid> SeedZoneAsync(this ParkinyApiFactory api, Guid levelId, string letter = "A")
    {
        var zone = new Zone { Id = Guid.NewGuid(), LevelId = levelId, Letter = letter, X = 400, Y = 300, Width = 600, Length = 100 };
        await using var db = api.Sql.CreateBuilderDbContext();
        db.Zones.Add(zone);
        await db.SaveChangesAsync();
        return zone.Id;
    }

    /// <summary>Adds a space to a level (optionally in a zone); returns its id.</summary>
    public static async Task<Guid> SeedSpaceAsync(
        this ParkinyApiFactory api,
        SeededParking parking,
        Guid levelId,
        string code,
        SpaceType type = SpaceType.Standard,
        bool outOfService = false,
        Guid? zoneId = null)
    {
        var space = new Space
        {
            Id = Guid.NewGuid(),
            ParkingId = parking.Id,
            LevelId = levelId,
            ZoneId = zoneId,
            Code = code,
            Type = type,
            OutOfService = outOfService,
            X = 100,
            Y = 100,
            Width = 50,
            Length = 100,
        };
        await using var db = api.Sql.CreateBuilderDbContext();
        db.Spaces.Add(space);
        await db.SaveChangesAsync();
        return space.Id;
    }

    /// <summary>
    /// 003: stores a background image on a level directly (default a 40 × 20 PNG, fitted to the board,
    /// version 1); returns the bytes stored.
    /// </summary>
    public static async Task<byte[]> SeedLevelImageAsync(this ParkinyApiFactory api, Guid levelId, byte[]? bytes = null)
    {
        bytes ??= TestImages.Png();
        var check = LevelImageRules.Check(bytes);
        var placement = ImagePlacement.Fit(check.PixelWidth, check.PixelHeight);
        await using var db = api.Sql.CreateBuilderDbContext();
        db.LevelImages.Add(new LevelImage
        {
            Id = Guid.NewGuid(),
            LevelId = levelId,
            ContentType = check.ContentType!,
            Bytes = bytes,
            PixelWidth = check.PixelWidth,
            PixelHeight = check.PixelHeight,
            X = placement.X,
            Y = placement.Y,
            Scale = placement.Scale,
            Version = 1,
            UploadedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        return bytes;
    }

    /// <summary>The number of level images stored for these levels.</summary>
    public static async Task<int> CountLevelImagesAsync(this ParkinyApiFactory api, params Guid[] levelIds)
    {
        await using var db = api.Sql.CreateBuilderDbContext();
        return db.LevelImages.Count(i => levelIds.Contains(i.LevelId));
    }

    /// <summary>Adds an entrance/exit marker to a level; returns its id.</summary>
    public static async Task<Guid> SeedEntranceAsync(this ParkinyApiFactory api, Guid levelId, EntranceKind kind = EntranceKind.Entrance)
    {
        var entrance = new Entrance { Id = Guid.NewGuid(), LevelId = levelId, X = 50, Y = 50, Kind = kind };
        await using var db = api.Sql.CreateBuilderDbContext();
        db.Entrances.Add(entrance);
        await db.SaveChangesAsync();
        return entrance.Id;
    }
}
