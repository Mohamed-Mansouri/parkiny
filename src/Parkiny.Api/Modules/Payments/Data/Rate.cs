using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Payments.Data;

/// <summary>
/// One hourly rate per parking and space type (005 data-model.md <c>payments.Rates</c>; FR-001–FR-006).
/// The parking is an M1 id, checked through M1's services; no foreign key into another schema.
/// </summary>
public sealed class Rate
{
    public Guid ParkingId { get; set; }

    /// <summary><c>Rates.SpaceType</c>: <c>Standard</c>, <c>Pmr</c> or <c>Electric</c> (M1's type), <c>nvarchar(10)</c>.</summary>
    public SpaceType SpaceType { get; set; }

    /// <summary><c>Rates.HourlyMillimes</c>: 100–100 000 (<see cref="Shared.Payments.RateRules"/>).</summary>
    public int HourlyMillimes { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The Owner who saved it.</summary>
    public Guid UpdatedBy { get; set; }
}
