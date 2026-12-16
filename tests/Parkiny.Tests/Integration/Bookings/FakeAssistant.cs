using Parkiny.Api.Modules.Bookings.Assistant;

namespace Parkiny.Tests.Integration.Bookings;

/// <summary>
/// The test host's <see cref="IAssistant"/> (007 T004, contracts/assistant.md "Test fake"): a scripted answer
/// text, an optional wait that honours cancellation, an optional <see cref="AssistantUnavailableException"/>.
/// Never registered by the app.
/// </summary>
public sealed class FakeAssistant : IAssistant
{
    private readonly object gate = new();
    private int calls;

    public bool IsAvailable { get; set; } = true;

    /// <summary>The model's answer text the next analyses return.</summary>
    public string Answer { get; set; } = """{"day":"tomorrow","start":"10:00","end":"12:00"}""";

    /// <summary>How long an analysis waits before it answers (cancellation stops the wait).</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    /// <summary>When true, an analysis throws <see cref="AssistantUnavailableException"/>.</summary>
    public bool Fails { get; set; }

    /// <summary>The last prompt received.</summary>
    public string? LastPrompt { get; private set; }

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

    public async Task<string> AskAsync(string prompt, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            calls++;
            LastPrompt = prompt;
        }

        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Fails ? throw new AssistantUnavailableException("Scripted failure.") : Answer;
    }
}
