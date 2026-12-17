using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.Bookings.Data;

/// <summary>
/// One booking of one space for one slot (004 data-model.md <c>Booking</c>). Ids of users, vehicles,
/// parkings, levels and spaces are plain columns: M2 reads them through the owners' services, never
/// their tables (constitution I).
/// </summary>
public sealed class Booking
{
    public const int CodeLength = CheckInCode.Length;
    public const int PlateMaxLength = 15;
    public const int SpaceCodeMaxLength = 10;
    public const int LevelNameMaxLength = 30;
    public const int CancelReasonMaxLength = 200;

    public Guid Id { get; set; }

    /// <summary>Random check-in code (research.md R2, D4), unique; the QR code holds <c>PARKINY:&lt;Code&gt;</c>.</summary>
    public required string Code { get; set; }

    public Guid DriverId { get; set; }

    public Guid VehicleId { get; set; }

    /// <summary>The vehicle's normalised plate at booking time, kept if the vehicle is deleted.</summary>
    public required string Plate { get; set; }

    public Guid ParkingId { get; set; }

    public Guid LevelId { get; set; }

    public Guid SpaceId { get; set; }

    /// <summary>Copies at booking time, for history and lists without calling M1 per row.</summary>
    public required string SpaceCode { get; set; }

    public required string LevelName { get; set; }

    public SpaceType SpaceType { get; set; }

    /// <summary>The Driver ticked « J'ai une carte de stationnement PMR »; required for PMR spaces (FR-007a).</summary>
    public bool PmrCardConfirmed { get; set; }

    /// <summary>Start, UTC (research.md R4).</summary>
    public DateTime StartUtc { get; set; }

    /// <summary>End, UTC; after the start, at most 24 hours later.</summary>
    public DateTime EndUtc { get; set; }

    public BookingState Status { get; set; }

    /// <summary>
    /// 005 (data-model.md "M2 changes": <c>Booking.PaymentDueUtc</c>, UTC): the end of the payment hold of a
    /// <see cref="BookingState.Pending"/> booking (creation + 15 minutes); null otherwise.
    /// </summary>
    public DateTime? PaymentDueUtc { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? CheckedInAt { get; set; }

    public Guid? CheckedInBy { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }

    public CancelledBy? CancelledBy { get; set; }

    /// <summary>The Owner's reason, 1–200 characters; required when <see cref="CancelledBy"/> is the Owner.</summary>
    public string? CancelReason { get; set; }
}
