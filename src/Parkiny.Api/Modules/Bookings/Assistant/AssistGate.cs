using Microsoft.Extensions.Options;

namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>Why <see cref="AssistGate.TryEnter"/> refused.</summary>
public enum AssistRefusal
{
    None,

    /// <summary>The Driver already has an analysis running: <c>409 assist_running</c>.</summary>
    DriverBusy,

    /// <summary><see cref="AssistantOptions.MaxConcurrent"/> analyses already run: <c>503 assist_unavailable</c>.</summary>
    Full,
}

/// <summary>
/// One analysis at a time per Driver and a global cap that protects the machine running <c>claude</c>
/// (007 FR-003; M2's own copy of 003's gate, research.md R3). In memory: the API runs as one process.
/// </summary>
public sealed class AssistGate(IOptions<AssistantOptions> options)
{
    private readonly object sync = new();
    private readonly HashSet<Guid> running = [];

    /// <summary>Takes a place for <paramref name="driverId"/>; dispose the returned lease to free it.</summary>
    public (IDisposable? Lease, AssistRefusal Refusal) TryEnter(Guid driverId)
    {
        lock (sync)
        {
            if (running.Contains(driverId))
            {
                return (null, AssistRefusal.DriverBusy);
            }

            if (running.Count >= Math.Max(1, options.Value.MaxConcurrent))
            {
                return (null, AssistRefusal.Full);
            }

            running.Add(driverId);
            return (new Lease(this, driverId), AssistRefusal.None);
        }
    }

    private void Leave(Guid driverId)
    {
        lock (sync)
        {
            running.Remove(driverId);
        }
    }

    private sealed class Lease(AssistGate gate, Guid driverId) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                gate.Leave(driverId);
            }
        }
    }
}
