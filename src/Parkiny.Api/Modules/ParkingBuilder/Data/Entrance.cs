using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Data;

/// <summary>An entrance/exit marker on a level (data-model.md Entrance, table <c>builder.Entrances</c>): a point.</summary>
public sealed class Entrance
{
    public Guid Id { get; set; }

    public Guid LevelId { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    /// <summary>Any kind counts for publishing (research.md B13).</summary>
    public EntranceKind Kind { get; set; }
}
