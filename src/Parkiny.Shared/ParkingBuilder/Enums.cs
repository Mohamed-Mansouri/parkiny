using System.Text.Json.Serialization;

namespace Parkiny.Shared.ParkingBuilder;

/// <summary>Status of a parking (data-model.md <c>Parking.Status</c>, "Parking status").</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ParkingStatus>))]
public enum ParkingStatus
{
    Draft,
    Published,

    /// <summary>Deleted after it was ever published: kept for M2/M3, hidden everywhere else (FR-023).</summary>
    Archived,
}

/// <summary>Type of a space (data-model.md <c>Space.Type</c>), shown as Standard / PMR / Électrique.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SpaceType>))]
public enum SpaceType
{
    Standard,
    Pmr,
    Electric,
}

/// <summary>Direction of an aisle (data-model.md <c>Aisle.Direction</c>, research.md B13, D6).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AisleDirection>))]
public enum AisleDirection
{
    TwoWay,

    /// <summary>One way, with an arrow along the aisle's length.</summary>
    OneWay,
}

/// <summary>Kind of an entrance/exit marker (data-model.md <c>Entrance.Kind</c>, research.md B13, D5).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EntranceKind>))]
public enum EntranceKind
{
    Entrance,
    Exit,
    EntranceExit,
}
