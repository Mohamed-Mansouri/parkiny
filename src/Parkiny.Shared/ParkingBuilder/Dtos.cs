namespace Parkiny.Shared.ParkingBuilder;

// Bodies and replies of /api/builder (contracts/api.md). JSON is camelCase with enums as strings.
// Fields the user types (names, opening periods) are read as strings, so a bad value becomes a
// `validation` error on that field instead of an unreadable body.

/// <summary>
/// One opening period (FR-025): <c>day</c> is an English day name ("Monday"…"Sunday"), <c>opens</c> and
/// <c>closes</c> are "HH:mm". <c>closes</c> earlier than <c>opens</c> crosses midnight.
/// </summary>
public sealed record OpeningPeriodDto(string? Day, string? Opens, string? Closes);

/// <summary>Body of <c>PUT /api/builder/parkings/{id}</c>. Latitude and longitude may be null while the parking is a draft.</summary>
public sealed record SaveParkingRequest(
    string? Name,
    string? Address,
    decimal? Latitude,
    decimal? Longitude,
    bool AlwaysOpen,
    IReadOnlyList<OpeningPeriodDto>? Periods);

/// <summary>Body of <c>POST /api/builder/parkings</c>: <see cref="SaveParkingRequest"/> plus the first level's name.</summary>
public sealed record CreateParkingRequest(
    string? Name,
    string? Address,
    decimal? Latitude,
    decimal? Longitude,
    bool AlwaysOpen,
    IReadOnlyList<OpeningPeriodDto>? Periods,
    string? FirstLevelName)
{
    /// <summary>The parking fields, without the first level's name.</summary>
    public SaveParkingRequest Parking => new(Name, Address, Latitude, Longitude, AlwaysOpen, Periods);
}

/// <summary>One row of "Mes parkings" (FR-005): counts of spaces that aren't removed, out-of-service included.</summary>
public sealed record ParkingSummary(Guid Id, string Name, ParkingStatus Status, int Spaces, int Pmr, int Electric);

/// <summary>A level as listed in <see cref="ParkingDetails"/> and returned by the level endpoints, with its counts.</summary>
public sealed record LevelSummary(Guid Id, string Name, int Position, int Spaces, int Pmr, int Electric);

/// <summary>
/// A parking with its details and levels in tab order. <c>SpaceCodes</c> and <c>ZoneLetters</c> are
/// the codes and zone letters already used in the parking, so the builder can give new spaces and
/// zones a free one across levels (research.md B7, D2).
/// </summary>
public sealed record ParkingDetails(
    Guid Id,
    string Name,
    string Address,
    decimal? Latitude,
    decimal? Longitude,
    bool AlwaysOpen,
    IReadOnlyList<OpeningPeriodDto> Periods,
    ParkingStatus Status,
    bool EverPublished,
    IReadOnlyList<LevelSummary> Levels,
    IReadOnlyList<string> SpaceCodes,
    IReadOnlyList<string> ZoneLetters);

/// <summary>Body of <c>POST …/levels</c> and <c>PUT …/levels/{levelId}</c>.</summary>
public sealed record LevelNameRequest(string? Name);

/// <summary>Body of <c>PUT …/levels/order</c>: every level of the parking exactly once.</summary>
public sealed record LevelOrderRequest(IReadOnlyList<Guid>? LevelIds);

/// <summary>A zone of a level (data-model.md Zone); <c>SpaceCount</c> and <c>Angle</c> are its auto-fill settings.</summary>
public sealed record ZoneDto(
    Guid Id,
    string? Letter,
    double X,
    double Y,
    double Width,
    double Length,
    double Rotation,
    int? SpaceCount,
    int? Angle);

/// <summary>A space of a level (data-model.md Space); <c>ZoneId</c> is null for a space outside any zone.</summary>
public sealed record SpaceDto(
    Guid Id,
    Guid? ZoneId,
    string? Code,
    SpaceType Type,
    bool OutOfService,
    double X,
    double Y,
    double Width,
    double Length,
    double Rotation);

/// <summary>An aisle of a level (data-model.md Aisle).</summary>
public sealed record AisleDto(
    Guid Id,
    double X,
    double Y,
    double Width,
    double Length,
    double Rotation,
    AisleDirection Direction);

/// <summary>An entrance/exit marker of a level (data-model.md Entrance): a point.</summary>
public sealed record EntranceDto(Guid Id, double X, double Y, EntranceKind Kind);

/// <summary>
/// The whole layout of one level: the body of <c>PUT …/levels/{levelId}/layout</c> and the reply of
/// its <c>GET</c> (research.md B3). Coordinates are canvas units (B5).
/// </summary>
public sealed record LevelLayout(
    IReadOnlyList<ZoneDto> Zones,
    IReadOnlyList<SpaceDto> Spaces,
    IReadOnlyList<AisleDto> Aisles,
    IReadOnlyList<EntranceDto> Entrances)
{
    public static LevelLayout Empty { get; } = new([], [], [], []);
}
