using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Payments.Data;

namespace Parkiny.Api.Modules.Payments.Gateways;

/// <summary>
/// The local gateway (005 contracts/gateway.md "ClicToPaySimulator"; FR-024; decision D9), the default
/// provider: same steps as ClicToPay, no card fields. The order id is <c>SIM-&lt;payment id&gt;</c>; its page
/// <c>/paiement/simulateur/{orderId}</c> stores the Driver's choice in <c>Payments.SimulatedOutcome</c>, which
/// <see cref="GetStatusAsync"/> reads back. Refunds succeed at once unless <c>Payments:Simulator:FailRefunds</c>.
/// </summary>
public sealed class ClicToPaySimulator(PaymentsDbContext db, IOptions<PaymentsOptions> options) : IPaymentGateway
{
    public const string OrderPrefix = "SIM-";
    public const string PagePath = "/paiement/simulateur/";

    public string Provider => PaymentsOptions.SimulatorProvider;

    public static string OrderIdOf(Guid paymentId) => OrderPrefix + paymentId.ToString("N");

    public Task<GatewayRegistration> RegisterAsync(GatewayOrder order, CancellationToken ct)
    {
        var orderId = OrderIdOf(order.PaymentId);
        return Task.FromResult(new GatewayRegistration(true, orderId, new Uri(PagePath + orderId, UriKind.Relative), null));
    }

    public async Task<GatewayStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking()
            .Where(p => p.GatewayOrderId == gatewayOrderId)
            .Select(p => new { p.AmountMillimes, p.RefundState, p.SimulatedOutcome })
            .FirstOrDefaultAsync(ct);

        return payment switch
        {
            null => new GatewayStatus(GatewayOrderState.Unknown, null, GatewayErrors.UnknownOrder),
            { RefundState: RefundState.Refunded } => new GatewayStatus(GatewayOrderState.Refunded, payment.AmountMillimes, null),
            { SimulatedOutcome: SimulatedOutcome.Paid } => new GatewayStatus(GatewayOrderState.Paid, payment.AmountMillimes, null),
            { SimulatedOutcome: SimulatedOutcome.Declined } => new GatewayStatus(GatewayOrderState.Declined, payment.AmountMillimes, null),
            _ => new GatewayStatus(GatewayOrderState.NotPaid, payment.AmountMillimes, null),
        };
    }

    public Task<GatewayRefund> RefundAsync(string gatewayOrderId, int amountMillimes, CancellationToken ct) =>
        Task.FromResult(options.Value.Simulator.FailRefunds
            ? new GatewayRefund(false, GatewayErrors.SimulatedRefundFailure)
            : new GatewayRefund(true, null));
}
