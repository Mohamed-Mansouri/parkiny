namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>Section <c>Assistant</c> of the configuration (007 contracts/assistant.md).</summary>
public sealed class AssistantOptions
{
    public const string Section = "Assistant";

    /// <summary><c>Provider</c> value that turns on <see cref="ClaudeCliAssistant"/> (the developer's signed-in <c>claude -p</c>).</summary>
    public const string ClaudeCli = "ClaudeCli";

    /// <summary><c>None</c> (default: <see cref="UnavailableAssistant"/>) or <see cref="ClaudeCli"/>.</summary>
    public string Provider { get; set; } = "None";

    /// <summary>Path of the <c>claude</c> executable; on PATH by default.</summary>
    public string ClaudePath { get; set; } = "claude";

    /// <summary>Server limit for one analysis; the client gives up at 20 s (FR-010).</summary>
    public int TimeoutSeconds { get; set; } = 18;

    /// <summary>Analyses running at once, all Drivers together (one per Driver).</summary>
    public int MaxConcurrent { get; set; } = 2;
}
