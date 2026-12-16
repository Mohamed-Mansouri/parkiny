namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>
/// The seam that reads a sentence (007 contracts/assistant.md). It gets the whole prompt and returns the
/// model's answer text; it never sees the Driver, their vehicles or the database.
/// </summary>
public interface IAssistant
{
    /// <summary>False when the assistant is off (the box is then read-only).</summary>
    bool IsAvailable { get; }

    /// <summary>The model's answer text; throws <see cref="AssistantUnavailableException"/>; honours the token.</summary>
    Task<string> AskAsync(string prompt, CancellationToken cancellationToken);
}

/// <summary>The assistant can't answer (off, CLI missing, failed or answered with an error): <c>503 assist_unavailable</c>.</summary>
public sealed class AssistantUnavailableException : Exception
{
    public AssistantUnavailableException()
    {
    }

    public AssistantUnavailableException(string message)
        : base(message)
    {
    }

    public AssistantUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Provider <c>None</c> (the default): nothing is ever sent anywhere.</summary>
public sealed class UnavailableAssistant : IAssistant
{
    public bool IsAvailable => false;

    public Task<string> AskAsync(string prompt, CancellationToken cancellationToken) =>
        throw new AssistantUnavailableException("The assistant is off (Assistant:Provider is None).");
}
