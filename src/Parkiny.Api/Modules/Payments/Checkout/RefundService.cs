using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Api.Modules.Payments.Gateways;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Checkout;

/// <summary>
/// Full refunds of a succeeded payment (005 FR-021, FR-033; contracts/services.md). A request is recorded
/// first (<c>RefundState = Requested</c>, never lost), then tried at once; a failure stores the gateway's
/// error code and the next try, and the sweep retries until it works. Never throws into a caller's request.
/// US5 uses it for cancellations (T043); US3 for late, cancelled and duplicate payments.
/// </summary>
public sealed class RefundService(
    PaymentsDbContext db,
    IPaymentGateway gateway,
    IOptions<PaymentsOptions> options,
    TimeProvider time,
    ILogger<RefundService> logger)
{
    /// <summary>Payments tried per sweep.</summary>
    public const int BatchSize = 50;

    /// <summary>The longest wait between two tries of the same refund.</summary>
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromHours(1);

    /// <summary>
    /// Asks for the refund of a live successful payment, then tries it. False when the payment is not
    /// a live success any more (nothing to refund, or already asked for).
    /// </summary>
    public async Task<bool> RequestAsync(Guid paymentId, RefundReason reason, CancellationToken ct = default)
    {
        var now = time.GetUtcNow();
        var changed = await db.Payments
            .Where(p => p.Id == paymentId && p.State == PaymentState.Succeeded && p.RefundState == RefundState.None)
            .ExecuteUpdateAsync(
                s => s.SetProperty(p => p.RefundState, RefundState.Requested)
                    .SetProperty(p => p.RefundReason, reason)
                    .SetProperty(p => p.RefundRequestedAt, now)
                    .SetProperty(p => p.RefundNextTryAt, now),
                ct);
        if (changed == 0)
        {
            return false;
        }

        await TryAsync(paymentId, ct);
        return true;
    }

    /// <summary>One try of a requested refund; the result is stored (<c>Refunded</c>, or tries, error code and next try).</summary>
    public async Task TryAsync(Guid paymentId, CancellationToken ct = default)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId && p.RefundState == RefundState.Requested, ct);
        if (payment is null)
        {
            return;
        }

        GatewayRefund result;
        try
        {
            result = payment.GatewayOrderId is null
                ? new GatewayRefund(false, GatewayErrors.UnknownOrder)
                : await gateway.RefundAsync(payment.GatewayOrderId, payment.AmountMillimes, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "The refund of payment {PaymentId} failed unexpectedly.", paymentId);
            result = new GatewayRefund(false, GatewayErrors.Unavailable);
        }

        var now = time.GetUtcNow();
        if (result.Ok)
        {
            await db.Payments
                .Where(p => p.Id == paymentId && p.RefundState == RefundState.Requested)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(p => p.RefundState, RefundState.Refunded)
                        .SetProperty(p => p.RefundedAt, now)
                        .SetProperty(p => p.RefundLastError, (string?)null)
                        .SetProperty(p => p.RefundNextTryAt, (DateTimeOffset?)null),
                    ct);
            return;
        }

        var tries = payment.RefundTries + 1;
        var wait = TimeSpan.FromMinutes(Math.Min(Math.Pow(2, Math.Min(tries, 10)), MaxBackoff.TotalMinutes));
        var error = Truncate(result.ErrorCode ?? GatewayErrors.Unavailable);
        var next = now + wait;
        await db.Payments
            .Where(p => p.Id == paymentId && p.RefundState == RefundState.Requested)
            .ExecuteUpdateAsync(
                s => s.SetProperty(p => p.RefundTries, tries)
                    .SetProperty(p => p.RefundLastError, error)
                    .SetProperty(p => p.RefundNextTryAt, next),
                ct);
        logger.LogWarning("Refund of payment {PaymentId} failed ({Error}), try {Tries}.", paymentId, error, tries);
    }

    /// <summary>Tries every requested refund that is due (the sweep's last step).</summary>
    public async Task<int> RetryDueAsync(CancellationToken ct = default)
    {
        var now = time.GetUtcNow();
        var due = await db.Payments.AsNoTracking()
            .Where(p => p.RefundState == RefundState.Requested && (p.RefundNextTryAt == null || p.RefundNextTryAt <= now))
            .OrderBy(p => p.RefundNextTryAt)
            .Select(p => p.Id)
            .Take(BatchSize)
            .ToListAsync(ct);
        foreach (var id in due)
        {
            await TryAsync(id, ct);
        }

        return due.Count;
    }

    private static string Truncate(string code) => code.Length <= Payment.RefundLastErrorMaxLength ? code : code[..Payment.RefundLastErrorMaxLength];
}
