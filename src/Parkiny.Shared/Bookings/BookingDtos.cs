using System.Text.Json.Serialization;
using Parkiny.Shared.Payments;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Shared.Bookings;

/// <summary>Stored state of a booking (004 data-model.md <c>Booking.Status</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BookingState>))]
public enum BookingState
{
    Confirmed,
    CheckedIn,
    Cancelled,

    /// <summary>005: created, held for payment until <c>Booking.PaymentDueUtc</c> (« En attente de paiement »).</summary>
    Pending,

    /// <summary>005: not paid in time; no longer holds its space (« Expirée »).</summary>
    Expired,
}

/// <summary>Who cancelled a booking (data-model.md <c>Booking.CancelledBy</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CancelledBy>))]
public enum CancelledBy
{
    Driver,
    Owner,
}

/// <summary>
/// What a booking is now, derived from its state and the server's "now" (research.md R7): checked in wins
/// over current, and a checked-in booking is "ended" once it is over.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<BookingStatus>))]
public enum BookingStatus
{
    Upcoming,
    Current,
    CheckedIn,
    Ended,
    NoShow,
    Cancelled,

    /// <summary>005: « En attente de paiement » (group upcoming).</summary>
    AwaitingPayment,

    /// <summary>005: « Expirée » (group past).</summary>
    Expired,
}

/// <summary>005: a booking's payment as M2's lists show it (contracts/api.md, <c>BookingDto.payment</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaymentDisplayState>))]
public enum PaymentDisplayState
{
    None,
    Paid,
    RefundInProgress,
    Refunded,
}

/// <summary>
/// What a price field means (<c>priceNote</c>): <see cref="Price"/> an amount is given, <see cref="RatesNotSet"/>
/// « Tarifs non définis » (005 FR-005), <see cref="SetByM3"/> M2's placeholder when no pricing module is
/// registered (« Prix : fixé par M3 »).
/// </summary>
public static class PriceNote
{
    public const string SetByM3 = "set_by_m3";

    public const string Price = "price";

    public const string RatesNotSet = "rates_not_set";
}

/// <summary>A slot as the API takes it: Tunisia dates (<c>yyyy-MM-dd</c>) and times (<c>HH:mm</c>), both explicit (D6).</summary>
public sealed record SlotDto(string StartDate, string Start, string EndDate, string End);

/// <summary>
/// One parking of a search (contracts/api.md <c>ParkingResult</c>). <see cref="DistanceKm"/> is null when
/// the search had no place (the list is then sorted by name, spec US1 scenario 8). 007:
/// <see cref="FreePmrSpaces"/>, the free PMR spaces for the slot (same rule as <see cref="FreeSpaces"/>).
/// 005 (FR-009): <see cref="PriceFromMillimes"/>, the slot's price at the lowest rate among the rated types with
/// free spaces (null = « Tarifs non définis »); <see cref="PriceVaries"/> when those types have different
/// rates (« à partir de »).
/// </summary>
public sealed record ParkingResult(
    Guid Id,
    string Name,
    string Address,
    decimal Lat,
    decimal Lng,
    double? DistanceKm,
    int FreeSpaces,
    bool Full,
    bool AlwaysOpen,
    IReadOnlyList<OpeningPeriodDto> OpeningHours,
    string PriceNote,
    int FreePmrSpaces = 0,
    int? PriceFromMillimes = null,
    bool PriceVaries = false,
    double? RatingAverage = null,
    int ReviewCount = 0);

// 006 (decision D3): RatingAverage / ReviewCount on ParkingResult and ParkingAvailability come from M4's IReviewsDirectory
// (average of the visible reviews to one decimal, null without a visible review); they stay empty if M4 fails.

/// <summary>A search's answer: at most 20 parkings, whether more matched, and the « Recommandé » one (007, null when none).</summary>
public sealed record SearchResponse(IReadOnlyList<ParkingResult> Results, bool More, Recommendation? Recommended = null);

/// <summary>A space's state for a slot on the booking page.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SpaceAvailability>))]
public enum SpaceAvailability
{
    Free,
    Taken,
    Unavailable,
}

/// <summary>One level of the booking page: the read-only drawing and each space's state for the slot.</summary>
public sealed record AvailabilityLevel(Guid Id, string Name, LevelLayout Layout, IReadOnlyDictionary<Guid, SpaceAvailability> Spaces);

/// <summary>
/// The booking page of a parking for a slot. <see cref="OpenForSlot"/> is false when the opening hours
/// don't cover the whole slot (the page then can't book, FR-013). 005: <see cref="Prices"/> is the slot's
/// price for each space type of the parking (null = « Tarifs non définis »: its spaces are
/// <see cref="SpaceAvailability.Unavailable"/> and can't be booked); null when no pricing module is registered.
/// </summary>
public sealed record ParkingAvailability(
    Guid Id,
    string Name,
    string Address,
    bool AlwaysOpen,
    IReadOnlyList<OpeningPeriodDto> OpeningHours,
    bool OpenForSlot,
    IReadOnlyList<AvailabilityLevel> Levels,
    string PriceNote,
    IReadOnlyDictionary<SpaceType, int?>? Prices = null,
    double? RatingAverage = null,
    int ReviewCount = 0);

/// <summary>
/// A booking request (contracts/api.md <c>POST /api/bookings</c>). With <see cref="PickForMe"/>,
/// <see cref="SpaceId"/> is optional: the space the page named in the summary, tried first; when it was
/// just taken the server picks the next one in the same order (R6) and the reply names it.
/// </summary>
public sealed record CreateBookingRequest(
    Guid ParkingId,
    Guid? SpaceId,
    bool PickForMe,
    bool Pmr,
    Guid VehicleId,
    string StartDate,
    string Start,
    string EndDate,
    string End,
    bool PmrCardConfirmed);

/// <summary>A parking as a booking shows it (archived ones included, for history).</summary>
public sealed record BookingParking(Guid Id, string Name, string Address);

/// <summary>
/// A booking as its Driver sees it (contracts/api.md <c>Booking</c>). <see cref="QrSvg"/> is the QR code
/// as inline SVG, only in <c>GET /api/bookings/{id}</c> (null in lists, create and cancel replies): an
/// <c>&lt;img&gt;</c> request can't send the CSRF header, so there is no separate image URL (P-0101).
/// 005: <see cref="PriceMillimes"/> is the price fixed when the booking was made (FR-010), null when none
/// was stored (<see cref="PriceNote"/> then says why).
/// </summary>
public sealed record BookingDto(
    Guid Id,
    string Code,
    BookingParking Parking,
    string LevelName,
    string SpaceCode,
    SpaceType SpaceType,
    string Plate,
    string StartLocal,
    string EndLocal,
    DateTime StartUtc,
    DateTime EndUtc,
    BookingStatus Status,
    CancelledBy? CancelledBy,
    string? CancelReason,
    DateTimeOffset? CheckedInAt,
    string PriceNote,
    string? QrSvg = null,
    int? PriceMillimes = null,
    DateTime? PaymentDueUtc = null,
    PaymentDisplayState Payment = PaymentDisplayState.None,
    string? PaymentReference = null,
    RefundOutcome? Refund = null);

/// <summary>005 (FR-030): what cancelling would do to the money, shown in the Driver's cancel dialog.</summary>
public sealed record CancelPreviewDto(RefundOutcome Refund);

/// <summary>A Driver's bookings, grouped (contracts/api.md <c>GET /api/bookings/mine</c>).</summary>
public sealed record MyBookings(IReadOnlyList<BookingDto> Upcoming, IReadOnlyList<BookingDto> Current, IReadOnlyList<BookingDto> Past);

/// <summary>A booking as the parking's Owner sees it: no Driver email or phone.</summary>
public sealed record OwnerBookingDto(
    Guid Id,
    string LevelName,
    string SpaceCode,
    SpaceType SpaceType,
    string Plate,
    string DriverName,
    string StartLocal,
    string EndLocal,
    BookingStatus Status,
    DateTimeOffset? CheckedInAt,
    CancelledBy? CancelledBy,
    string? CancelReason,
    RefundOutcome? Refund = null);

/// <summary>One parking's bookings in the Owner's day view.</summary>
public sealed record OwnerDayParking(BookingParking Parking, IReadOnlyList<OwnerBookingDto> Bookings);

/// <summary>Whether a scanned booking can be checked in now.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CheckInState>))]
public enum CheckInState
{
    Open,
    TooEarly,
    Ended,
    Already,
    Cancelled,
    DriverSuspended,

    /// <summary>005: awaiting payment (FR-016).</summary>
    Unpaid,

    /// <summary>005: the payment hold ran out (FR-016).</summary>
    Expired,
}

/// <summary>The scanner's lookup answer.</summary>
public sealed record CheckInLookup(OwnerBookingDto Booking, CheckInState CheckIn);

/// <summary>The Owner's cancellation (reason 1–200 characters, data-model.md <c>Booking.CancelReason</c>).</summary>
public sealed record OwnerCancelRequest(string? Reason);

/// <summary>One future booking in M1's « Hors service » refusal (FR-022a): space and local times only.</summary>
public sealed record BookedSlotDto(string SpaceCode, string StartLocal, string EndLocal);
