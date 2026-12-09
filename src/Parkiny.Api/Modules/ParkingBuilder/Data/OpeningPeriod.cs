namespace Parkiny.Api.Modules.ParkingBuilder.Data;

/// <summary>
/// A parking's opening period on one day of the week (data-model.md OpeningPeriod, table
/// <c>builder.OpeningPeriods</c>). A day without a row is closed. Key: (ParkingId, DayOfWeek).
/// </summary>
public sealed class OpeningPeriod
{
    public Guid ParkingId { get; set; }

    /// <summary>0–6, Monday = 0 (not <see cref="System.DayOfWeek"/>, where Sunday = 0).</summary>
    public byte DayOfWeek { get; set; }

    public TimeOnly Opens { get; set; }

    /// <summary>Never equal to <see cref="Opens"/>; earlier than it means the period ends the next day.</summary>
    public TimeOnly Closes { get; set; }
}
