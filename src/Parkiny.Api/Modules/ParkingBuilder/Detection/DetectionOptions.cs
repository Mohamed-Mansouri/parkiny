namespace Parkiny.Api.Modules.ParkingBuilder.Detection;

/// <summary>Section <c>Detection</c> of the configuration (003 contracts/detector.md "Implementations").</summary>
public sealed class DetectionOptions
{
    public const string Section = "Detection";

    /// <summary><c>Provider</c> value that turns on <c>ClaudeCliRowDetector</c> (the developer's signed-in <c>claude -p</c>).</summary>
    public const string ClaudeCli = "ClaudeCli";

    /// <summary><c>None</c> (default: <see cref="UnavailableSpaceDetector"/>) or <see cref="ClaudeCli"/>.</summary>
    public string Provider { get; set; } = "None";

    /// <summary>Path of the <c>claude</c> executable; on PATH by default.</summary>
    public string ClaudePath { get; set; } = "claude";

    /// <summary>Server limit for one detection; the client gives up at 60 s.</summary>
    public int TimeoutSeconds { get; set; } = 55;

    /// <summary>Detections running at once, all Owners together (one per Owner, D4).</summary>
    public int MaxConcurrent { get; set; } = 2;
}
