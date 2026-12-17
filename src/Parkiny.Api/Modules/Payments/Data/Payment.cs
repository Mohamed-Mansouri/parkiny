using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Data;

/// <summary>Where a payment's refund stands (data-model.md <c>Payments.RefundState</c>).</summary>
public enum RefundState
{
    None,

    /// <summary>Asked for, not confirmed by the gateway yet: « Remboursement en cours ».</summary>
    Requested,

    Refunded,
}

/// <summary>Why a payment is refunded (data-model.md <c>Payments.RefundReason</c>).</summary>
public enum RefundReason
{
    /// <summary>The Driver cancelled more than 2 hours before the start (FR-030).</summary>
    Driver,

    /// <summary>The Owner cancelled (FR-031).</summary>
    Owner,

    /// <summary>The booking expired before the gateway confirmed the payment (FR-021, Q2).</summary>
    Late,

    /// <summary>The booking was cancelled while this payment was open (FR-021).</summary>
    Cancelled,

    /// <summary>A second success for the same booking (spec edge case).</summary>
    Duplicate,
}

/// <summary>What the simulator's page decided (data-model.md <c>Payments.SimulatedOutcome</c>).</summary>
public enum SimulatedOutcome
{
    Paid,
    Declined,
}

/// <summary>
/// One payment attempt of a booking (005 data-model.md <c>payments.Payments</c>): a refused attempt stays
/// « Refusé », a new try is a new row. No card data in any column (FR-025).
/// </summary>
public sealed class Payment
{
    public const int ReferenceLength = 12;
    public const string ReferencePrefix = "PK-";
    public const int ProviderMaxLength = 12;
    public const int GatewayOrderIdMaxLength = 64;
    public const int RefundLastErrorMaxLength = 40;

    /// <summary>Primary key, also the gateway's <c>orderNumber</c> (32 hex characters).</summary>
    public Guid Id { get; set; }

    /// <summary><c>Payments.Reference</c>: unique, <c>PK-</c> + 9 random base-32 characters, shown to the Driver (FR-026).</summary>
    public required string Reference { get; set; }

    public Guid BookingId { get; set; }

    public Guid DriverId { get; set; }

    public Guid ParkingId { get; set; }

    /// <summary>The charge's amount.</summary>
    public int AmountMillimes { get; set; }

    /// <summary><c>Payments.Provider</c>: <c>ClicToPay</c> or <c>Simulator</c>.</summary>
    public required string Provider { get; set; }

    /// <summary><c>Payments.GatewayOrderId</c>: null until registered; unique when set.</summary>
    public string? GatewayOrderId { get; set; }

    /// <summary><c>Payments.State</c>.</summary>
    public PaymentState State { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    /// <summary>When it became <c>Succeeded</c> or <c>Declined</c>: the earnings day of the payment (Q4).</summary>
    public DateTimeOffset? SettledAt { get; set; }

    /// <summary><c>Payments.RefundState</c>.</summary>
    public RefundState RefundState { get; set; }

    /// <summary><c>Payments.RefundReason</c>.</summary>
    public RefundReason? RefundReason { get; set; }

    /// <summary>First refund request; the 24-hour limit of FR-033a counts from here.</summary>
    public DateTimeOffset? RefundRequestedAt { get; set; }

    /// <summary>Gateway success: the earnings day of the refund (Q4).</summary>
    public DateTimeOffset? RefundedAt { get; set; }

    public int RefundTries { get; set; }

    public DateTimeOffset? RefundNextTryAt { get; set; }

    /// <summary><c>Payments.RefundLastError</c>: the last gateway error code, never message text.</summary>
    public string? RefundLastError { get; set; }

    /// <summary><c>Payments.SimulatedOutcome</c>: simulator only; null = not decided yet.</summary>
    public SimulatedOutcome? SimulatedOutcome { get; set; }
}
