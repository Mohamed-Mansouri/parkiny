using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Data;

/// <summary>An aisle drawn on a level (data-model.md Aisle, table <c>builder.Aisles</c>): a rotatable rectangle.</summary>
public sealed class Aisle
{
    public Guid Id { get; set; }

    public Guid LevelId { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    public double Width { get; set; }

    public double Length { get; set; }

    /// <summary>Degrees, clockwise.</summary>
    public double Rotation { get; set; }

    /// <summary>A one-way aisle's arrow points along its length (research.md B13).</summary>
    public AisleDirection Direction { get; set; }
}
