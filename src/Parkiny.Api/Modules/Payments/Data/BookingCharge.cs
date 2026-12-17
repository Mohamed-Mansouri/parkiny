using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Payments.Data;

/// <summary>
/// The price of one M2 booking, fixed when the booking is created (005 data-model.md
/// <c>payments.BookingCharges</c>; FR-010; decision D1). Later rate changes never touch it (FR-006).
/// </summary>
public sealed class BookingCharge
{
    public const int MinQuarters = 1;

    /// <summary>24 hours, 004's longest slot.</summary>
    public const int MaxQuarters = 96;

    /// <summary>The M2 booking (primary key).</summary>
    public Guid BookingId { get; set; }

    /// <summary>The booking's Driver, so ownership checks don't need M2.</summary>
    public Guid DriverId { get; set; }

    /// <summary>For earnings per parking.</summary>
    public Guid ParkingId { get; set; }

    /// <summary><c>BookingCharges.SpaceType</c>: the space's type at booking time.</summary>
    public SpaceType SpaceType { get; set; }

    /// <summary>The rate used.</summary>
    public int HourlyMillimes { get; set; }

    /// <summary><c>BookingCharges.Quarters</c>: 1–96 quarter-hours.</summary>
    public int Quarters { get; set; }

    /// <summary><c>BookingCharges.AmountMillimes</c>: <c>(HourlyMillimes × Quarters + 2) / 4</c> (R2).</summary>
    public int AmountMillimes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
