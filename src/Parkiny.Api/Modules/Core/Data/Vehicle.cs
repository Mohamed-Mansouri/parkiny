using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Core.Data;

/// <summary>A Driver's vehicle (data-model.md, table <c>core.Vehicles</c>).</summary>
public sealed class Vehicle
{
    public Guid Id { get; set; }

    /// <summary>The Driver who owns it.</summary>
    public Guid UserId { get; set; }

    /// <summary>Normalised (<see cref="PlateNormalizer"/>); unique per Driver.</summary>
    public required string Plate { get; set; }

    public VehicleType Type { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
