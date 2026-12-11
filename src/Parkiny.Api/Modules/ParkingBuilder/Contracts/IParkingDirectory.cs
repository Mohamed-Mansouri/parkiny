using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Contracts;

/// <summary>
/// Published parkings and their spaces, for M2 (search, map, booking). Drafts and archived parkings are
/// never returned (FR-015, FR-023); removed spaces and levels are never returned (B9). Contract:
/// 002 contracts/services.md.
/// </summary>
public interface IParkingDirectory
{
    /// <summary>Every published parking: id, name, address, latitude, longitude, opening hours.</summary>
    Task<IReadOnlyList<PublishedParking>> GetPublishedAsync(CancellationToken ct = default);

    /// <summary>
    /// One parking's spaces (id, level id and name, code, type, out of service). Null when the parking is
    /// not published.
    /// </summary>
    Task<IReadOnlyList<PublishedSpace>?> GetSpacesAsync(Guid parkingId, CancellationToken ct = default);

    /// <summary>Any parking by id, including archived ones, so M2/M3 history can still show its name and address (Q2).</summary>
    Task<ParkingReference?> FindAsync(Guid parkingId, CancellationToken ct = default);

    /// <summary>Any space by id, including removed ones (B9).</summary>
    Task<SpaceReference?> FindSpaceAsync(Guid spaceId, CancellationToken ct = default);
}

/// <summary>
/// A published parking. <see cref="IsOpen"/> applies the midnight rule of <see cref="OpeningHours.IsOpen"/>
/// (B10), so M2 reads opening hours the same way as M1.
/// </summary>
public sealed record PublishedParking(
    Guid Id,
    string Name,
    string Address,
    decimal Latitude,
    decimal Longitude,
    bool AlwaysOpen,
    IReadOnlyList<DayPeriod> OpeningPeriods)
{
    public bool IsOpen(DateTime at) => OpeningHours.IsOpen(AlwaysOpen, OpeningPeriods, at);
}

/// <summary>A space of a published parking. Out-of-service spaces are returned, flagged: M2 doesn't offer them.</summary>
public sealed record PublishedSpace(Guid Id, Guid LevelId, string LevelName, string Code, SpaceType Type, bool OutOfService);

/// <summary>Any parking, archived ones included (for history).</summary>
public sealed record ParkingReference(Guid Id, string Name, string Address, ParkingStatus Status);

/// <summary>Any space, removed ones included (for history).</summary>
public sealed record SpaceReference(Guid Id, Guid ParkingId, Guid LevelId, string LevelName, string Code, SpaceType Type, bool Removed);
