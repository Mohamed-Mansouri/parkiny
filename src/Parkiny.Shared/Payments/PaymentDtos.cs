using System.Text.Json.Serialization;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Shared.Payments;

// M3 Paiement & Tarification DTOs (005 contracts/api.md). Every amount is an integer number of millimes
// (1 TND = 1 000 millimes, research.md R2); the client formats them with Money.

/// <summary>What happened to one payment attempt (data-model.md <c>Payments.State</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaymentState>))]
public enum PaymentState
{
    /// <summary>Sent to the gateway, not settled yet: « En cours ».</summary>
    Started,

    /// <summary>« Réussi ».</summary>
    Succeeded,

    /// <summary>« Refusé » (declined, or abandoned).</summary>
    Declined,
}

/// <summary>The refund of a payment as the Driver sees it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RefundDisplay>))]
public enum RefundDisplay
{
    None,

    /// <summary>« Remboursement en cours ».</summary>
    InProgress,

    /// <summary>« Remboursé ».</summary>
    Refunded,
}

/// <summary>One space type's rate on the « Tarifs » page; null = no rate.</summary>
public sealed record RateDto(SpaceType Type, int? HourlyMillimes);

/// <summary>The « Tarifs » page: the types present in the parking, each with its rate.</summary>
public sealed record RatesDto(Guid ParkingId, string ParkingName, IReadOnlyList<RateDto> Types);

/// <summary>Body of <c>PUT /owner/parkings/{parkingId}/rates</c>: a null rate clears that type's rate.</summary>
public sealed record SaveRatesRequest(IReadOnlyList<RateDto>? Rates);

/// <summary>One line of the earnings view: a parking and a day (<c>yyyy-MM-dd</c>) or a month (<c>yyyy-MM</c>).</summary>
public sealed record EarningsRow(Guid ParkingId, string ParkingName, string Period, int PaidMillimes, int RefundedMillimes, int NetMillimes);

public sealed record EarningsDto(IReadOnlyList<EarningsRow> Rows);

/// <summary>Body of <c>POST /bookings/{bookingId}/start</c>: the gateway page's language (<c>fr</c> or <c>en</c>).</summary>
public sealed record StartPaymentRequest(string? Language);

/// <summary>Answer of <c>POST /bookings/{bookingId}/start</c>: where to send the Driver.</summary>
public sealed record StartPaymentResponse(Guid PaymentId, string RedirectUrl);

/// <summary>The last attempt shown on the payment page.</summary>
public sealed record PaymentAttemptDto(Guid PaymentId, PaymentState State, DateTimeOffset StartedAt);

/// <summary>The payment page of a pending booking.</summary>
public sealed record PayPageDto(
    Guid BookingId,
    string Parking,
    string Slot,
    int AmountMillimes,
    DateTime DueUtc,
    int SecondsLeft,
    PaymentAttemptDto? LastAttempt);

/// <summary>One line of « Mes paiements ».</summary>
public sealed record MyPaymentDto(
    Guid Id,
    string Reference,
    Guid BookingId,
    string ParkingName,
    int AmountMillimes,
    PaymentState State,
    RefundDisplay Refund,
    DateTimeOffset? SettledAt);

/// <summary>The refund part of a receipt.</summary>
public sealed record ReceiptRefundDto(int AmountMillimes, DateTimeOffset? At, bool InProgress);

/// <summary>The receipt of a successful payment (FR-027).</summary>
public sealed record ReceiptDto(
    string Reference,
    string Parking,
    string Address,
    string Level,
    string Space,
    string Slot,
    string Plate,
    int AmountMillimes,
    DateTimeOffset PaidAt,
    PaymentState State,
    ReceiptRefundDto? Refund);

/// <summary>A refund still failing 24 hours after its first try (FR-033a).</summary>
public sealed record FailedRefundDto(
    Guid PaymentId,
    string Reference,
    Guid BookingId,
    string DriverName,
    int AmountMillimes,
    DateTimeOffset RequestedAt,
    int Tries,
    string? LastError);

/// <summary>The simulator's payment page (simulator only).</summary>
public sealed record SimulatorOrderDto(int AmountMillimes, string ParkingName, string ReturnUrl, int SecondsLeft);

/// <summary>Body of <c>POST /simulator/{orderId}</c>: « Payer » (false) or « Simuler un refus » (true).</summary>
public sealed record SimulatorPayRequest(bool Decline);
