namespace Parkiny.Api.Modules.Payments.Gateways;

/// <summary>
/// The payment gateway (005 contracts/gateway.md; FR-022): register an order, send the Driver to the page
/// it returns, ask the gateway what happened, refund. Two implementations, chosen once at startup by
/// <c>Payments:Provider</c>: the real ClicToPay gateway and <see cref="ClicToPaySimulator"/> (default).
/// Network errors and timeouts come back as <see cref="GatewayErrors.Unavailable"/>, never as exceptions.
/// </summary>
public interface IPaymentGateway
{
    /// <summary><c>ClicToPay</c> or <c>Simulator</c> (stored in <c>Payments.Provider</c>).</summary>
    string Provider { get; }

    /// <summary>Registers an order; returns the gateway's order id and the page to send the Driver to.</summary>
    Task<GatewayRegistration> RegisterAsync(GatewayOrder order, CancellationToken ct);

    /// <summary>Asks the gateway what happened to an order (never trusts the browser, FR-014).</summary>
    Task<GatewayStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct);

    /// <summary>Refunds the full amount of a paid order (FR-033).</summary>
    Task<GatewayRefund> RefundAsync(string gatewayOrderId, int amountMillimes, CancellationToken ct);
}

/// <summary>An order to register: the payment id is the gateway's <c>orderNumber</c>.</summary>
public sealed record GatewayOrder(Guid PaymentId, int AmountMillimes, Uri ReturnUrl, Uri FailUrl, string Language);

/// <summary>Registration answer: <see cref="FormUrl"/> may be relative (the simulator's page).</summary>
public sealed record GatewayRegistration(bool Ok, string? OrderId, Uri? FormUrl, string? ErrorCode);

/// <summary>What the gateway says about an order (contracts/gateway.md mapping).</summary>
public enum GatewayOrderState
{
    NotPaid,
    Paid,
    Declined,
    Refunded,
    Unknown,
}

public sealed record GatewayStatus(GatewayOrderState State, int? AmountMillimes, string? ErrorCode);

public sealed record GatewayRefund(bool Ok, string? ErrorCode);

/// <summary>Error codes the gateways return (stored in <c>Payments.RefundLastError</c>, never message text).</summary>
public static class GatewayErrors
{
    /// <summary>Network error or timeout.</summary>
    public const string Unavailable = "gateway_unavailable";

    /// <summary>The gateway doesn't know the order.</summary>
    public const string UnknownOrder = "unknown_order";

    /// <summary>The simulator was told to fail refunds (<c>Payments:Simulator:FailRefunds</c>).</summary>
    public const string SimulatedRefundFailure = "simulator_refund_failed";
}
