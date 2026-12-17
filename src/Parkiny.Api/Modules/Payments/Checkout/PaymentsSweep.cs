using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Bookings.Contracts;
using Parkiny.Api.Modules.Payments.Data;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Checkout;

/// <summary>What one run of <see cref="PaymentsSweep"/> did.</summary>
public sealed record SweepResult(int Settled, int Expired, int RefundsTried);

/// <summary>
/// The background pass (005 US3; FR-013, FR-014, FR-033; research.md R5), run every 30 seconds by
/// <see cref="PaymentsWorker"/> and directly by tests: 1. settle the started payments the Driver never
/// returned from (older than <see cref="SettleAfter"/>), so a paid order is confirmed before the hold ends;
/// 2. expire the pending bookings whose hold is over, which frees their spaces; 3. retry the refunds that are due.
/// Each step runs on its own: one failing doesn't stop the others.
/// </summary>
public sealed class PaymentsSweep(
    PaymentsDbContext db,
    PaymentService payments,
    RefundService refunds,
    IBookingStates bookings,
    TimeProvider time,
    ILogger<PaymentsSweep> logger)
{
    /// <summary>A started payment is asked about once it is this old (the Driver should be back by then).</summary>
    public static readonly TimeSpan SettleAfter = TimeSpan.FromMinutes(5);

    /// <summary>Payments settled per run.</summary>
    public const int BatchSize = 100;

    public async Task<SweepResult> RunOnceAsync(CancellationToken ct = default)
    {
        int settled = 0, expired = 0, tried = 0;

        try
        {
            var olderThan = time.GetUtcNow() - SettleAfter;
            var ids = await db.Payments.AsNoTracking()
                .Where(p => p.State == PaymentState.Started && p.StartedAt <= olderThan)
                .OrderBy(p => p.StartedAt)
                .Select(p => p.Id)
                .Take(BatchSize)
                .ToListAsync(ct);
            foreach (var id in ids)
            {
                try
                {
                    if (await payments.SettleAsync(id, fromReturn: false, ct) != SettleOutcome.Unsettled)
                    {
                        settled++;
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    logger.LogError(e, "Settling payment {PaymentId} failed.", id);
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Settling started payments failed.");
        }

        try
        {
            expired = await bookings.ExpireDueAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Expiring pending bookings failed.");
        }

        try
        {
            tried = await refunds.RetryDueAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Retrying refunds failed.");
        }

        return new SweepResult(settled, expired, tried);
    }
}

/// <summary>Runs <see cref="PaymentsSweep"/> every 30 seconds, unless <c>Payments:WorkerEnabled</c> is false (the test host).</summary>
public sealed class PaymentsWorker(IServiceScopeFactory scopes, IOptions<PaymentsOptions> options, ILogger<PaymentsWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.WorkerEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(Every);
        try
        {
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<PaymentsSweep>().RunOnceAsync(stoppingToken);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    logger.LogError(e, "The payments sweep failed.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }
}
