using Parkiny.Api.Modules.ParkingBuilder.Detection;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// The test host's <see cref="ISpaceDetector"/> (003 T013, contracts/detector.md "Test fake"): scripted
/// rectangles or none, an optional wait, an optional <see cref="DetectionUnavailableException"/>, and it
/// honours cancellation. Never registered by the app. Call <see cref="Reset"/> between tests.
/// </summary>
public sealed class FakeSpaceDetector : ISpaceDetector
{
    private readonly object gate = new();
    private int calls;

    public bool IsAvailable { get; set; } = true;

    public bool SendsImageOutside { get; set; } = true;

    /// <summary>What the next detections return.</summary>
    public IReadOnlyList<PixelRect> Result { get; set; } = [];

    /// <summary>How long a detection waits before it answers (cancellation stops the wait).</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    /// <summary>When true, a detection throws <see cref="DetectionUnavailableException"/>.</summary>
    public bool Fails { get; set; }

    /// <summary>The last image received.</summary>
    public DetectionImage? LastImage { get; private set; }

    /// <summary>True when the last detection was cancelled during its wait.</summary>
    public bool WasCancelled { get; private set; }

    public int Calls
    {
        get
        {
            lock (gate)
            {
                return calls;
            }
        }
    }

    public async Task<IReadOnlyList<PixelRect>> DetectAsync(DetectionImage image, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            calls++;
            LastImage = image;
            WasCancelled = false;
        }

        if (Delay > TimeSpan.Zero)
        {
            try
            {
                await Task.Delay(Delay, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                WasCancelled = true;
                throw;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Fails ? throw new DetectionUnavailableException("Scripted failure.") : Result;
    }

    /// <summary>Back to: available, sends outside, no rectangles, no wait, no failure.</summary>
    public void Reset()
    {
        lock (gate)
        {
            (IsAvailable, SendsImageOutside, Result, Delay, Fails, LastImage, WasCancelled, calls) =
                (true, true, [], TimeSpan.Zero, false, null, false, 0);
        }
    }
}
