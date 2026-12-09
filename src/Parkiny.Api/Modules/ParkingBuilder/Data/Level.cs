namespace Parkiny.Api.Modules.ParkingBuilder.Data;

/// <summary>A level of a parking (data-model.md Level, table <c>builder.Levels</c>).</summary>
public sealed class Level
{
    public Guid Id { get; set; }

    public Guid ParkingId { get; set; }

    /// <summary>1–30 characters, unique in the parking among levels that aren't removed (case-insensitive).</summary>
    public required string Name { get; set; }

    /// <summary>Order of the tabs, 0-based, no gaps.</summary>
    public int Position { get; set; }

    /// <summary>Soft delete once the parking was ever published (research.md B9).</summary>
    public DateTimeOffset? RemovedAt { get; set; }

    public List<Zone> Zones { get; set; } = [];

    public List<Space> Spaces { get; set; } = [];

    public List<Aisle> Aisles { get; set; } = [];

    public List<Entrance> Entrances { get; set; } = [];
}
