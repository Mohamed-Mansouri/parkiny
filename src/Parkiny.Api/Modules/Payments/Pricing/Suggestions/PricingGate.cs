using Microsoft.Extensions.Options;

namespace Parkiny.Api.Modules.Payments.Pricing.Suggestions;

/// <summary>Why <see cref="PricingGate.TryEnter"/> refused.</summary>
public enum PricingRefusal
{
    None,

    /// <summary>The Owner already has an AI run: <c>409 pricing_running</c>.</summary>
    OwnerBusy,

    /// <summary><see cref="PricingAiOptions.MaxConcurrent"/> runs are going: the answer falls back to the rules (<c>ai_busy</c>).</summary>
    Full,
}

/// <summary>
/// One AI run at a time per Owner and a global cap that protects the machine running <c>claude</c> (008 decision
/// D2). Separate from 007's gate: pricing runs never use up the Drivers' places. In memory: the API is one process.
/// </summary>
public sealed class PricingGate(IOptions<PricingAiOptions> options)
{
    private readonly object sync = new();
    private readonly HashSet<Guid> running = [];

    /// <summary>Takes a place for <paramref name="ownerId"/>; dispose the returned lease to free it.</summary>
    public (IDisposable? Lease, PricingRefusal Refusal) TryEnter(Guid ownerId)
    {
        lock (sync)
        {
            if (running.Contains(ownerId))
            {
                return (null, PricingRefusal.OwnerBusy);
            }

            if (running.Count >= Math.Max(1, options.Value.MaxConcurrent))
            {
                return (null, PricingRefusal.Full);
            }

            running.Add(ownerId);
            return (new Lease(this, ownerId), PricingRefusal.None);
        }
    }

    private void Leave(Guid ownerId)
    {
        lock (sync)
        {
            running.Remove(ownerId);
        }
    }

    private sealed class Lease(PricingGate gate, Guid ownerId) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                gate.Leave(ownerId);
            }
        }
    }
}
