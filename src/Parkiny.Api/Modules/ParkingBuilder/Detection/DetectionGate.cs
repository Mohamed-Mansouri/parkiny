using Microsoft.Extensions.Options;

namespace Parkiny.Api.Modules.ParkingBuilder.Detection;

/// <summary>Why <see cref="DetectionGate.TryEnter"/> refused.</summary>
public enum GateRefusal
{
    None,

    /// <summary>The Owner already has a detection running (D4): <c>409 detection_running</c>.</summary>
    OwnerBusy,

    /// <summary>
    /// <see cref="DetectionOptions.MaxConcurrent"/> detections already run, all Owners together. The detector
    /// can't be used right now: <c>503 detection_unavailable</c>.
    /// </summary>
    Full,
}

/// <summary>
/// One running detection per Owner (003 D4, FR-016) and a global cap that protects the machine running
/// <c>claude</c> (research.md R10). In memory: the API runs as one process.
/// </summary>
public sealed class DetectionGate(IOptions<DetectionOptions> options)
{
    private readonly object sync = new();
    private readonly HashSet<Guid> running = [];

    /// <summary>Takes a place for <paramref name="ownerId"/>; dispose the returned lease to free it.</summary>
    public (IDisposable? Lease, GateRefusal Refusal) TryEnter(Guid ownerId)
    {
        lock (sync)
        {
            if (running.Contains(ownerId))
            {
                return (null, GateRefusal.OwnerBusy);
            }

            if (running.Count >= Math.Max(1, options.Value.MaxConcurrent))
            {
                return (null, GateRefusal.Full);
            }

            running.Add(ownerId);
            return (new Lease(this, ownerId), GateRefusal.None);
        }
    }

    private void Leave(Guid ownerId)
    {
        lock (sync)
        {
            running.Remove(ownerId);
        }
    }

    private sealed class Lease(DetectionGate gate, Guid ownerId) : IDisposable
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
