using Microsoft.Extensions.Options;

namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>Why <see cref="ReviewAnalysisGate.TryEnter"/> refused.</summary>
public enum AnalysisRefusal
{
    None,

    /// <summary>The user already has an analysis running: <c>409 analysis_running</c>.</summary>
    OwnerBusy,

    /// <summary><see cref="ReviewAiOptions.MaxConcurrent"/> runs are going: the answer falls back to the rules (<c>ai_busy</c>).</summary>
    Full,
}

/// <summary>
/// One AI run at a time per user and a global cap that protects the machine running <c>claude</c> (same logic as 008's
/// <c>PricingGate</c>, kept separate so analyses never use up the price suggestions' or the Drivers' places). In memory: the
/// API is one process.
/// </summary>
public sealed class ReviewAnalysisGate(IOptions<ReviewAiOptions> options)
{
    private readonly object sync = new();
    private readonly HashSet<Guid> running = [];

    /// <summary>Takes a place for <paramref name="userId"/>; dispose the returned lease to free it.</summary>
    public (IDisposable? Lease, AnalysisRefusal Refusal) TryEnter(Guid userId)
    {
        lock (sync)
        {
            if (running.Contains(userId))
            {
                return (null, AnalysisRefusal.OwnerBusy);
            }

            if (running.Count >= Math.Max(1, options.Value.MaxConcurrent))
            {
                return (null, AnalysisRefusal.Full);
            }

            running.Add(userId);
            return (new Lease(this, userId), AnalysisRefusal.None);
        }
    }

    private void Leave(Guid userId)
    {
        lock (sync)
        {
            running.Remove(userId);
        }
    }

    private sealed class Lease(ReviewAnalysisGate gate, Guid userId) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                gate.Leave(userId);
            }
        }
    }
}
