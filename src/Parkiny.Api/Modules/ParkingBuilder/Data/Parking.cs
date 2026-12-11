using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Data;

/// <summary>A parking (data-model.md Parking, table <c>builder.Parkings</c>).</summary>
public sealed class Parking
{
    public Guid Id { get; set; }

    /// <summary>The creator's shared core user id; no foreign key into <c>core</c> (research.md B1). Never changes.</summary>
    public Guid OwnerId { get; set; }

    /// <summary>Trimmed, 2–100 characters.</summary>
    public required string Name { get; set; }

    /// <summary>Free text, trimmed, 5–200 characters (no geocoding).</summary>
    public required string Address { get; set; }

    /// <summary>−90…90; null until the pin is placed on the map.</summary>
    public decimal? Latitude { get; set; }

    /// <summary>−180…180; null until the pin is placed on the map.</summary>
    public decimal? Longitude { get; set; }

    /// <summary>"Open 24/7" (FR-025). Opening periods are kept but ignored while it is true.</summary>
    public bool AlwaysOpen { get; set; }

    public ParkingStatus Status { get; set; }

    /// <summary>Set on the first publish and never reset (FR-023): decides archive vs delete.</summary>
    public bool EverPublished { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<OpeningPeriod> OpeningPeriods { get; set; } = [];

    public List<Level> Levels { get; set; } = [];
}
