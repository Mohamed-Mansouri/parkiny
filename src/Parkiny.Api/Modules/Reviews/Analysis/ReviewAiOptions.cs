namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>
/// Section <c>Reviews:Ai</c> of the configuration (009 contracts/review-ai.md): M4's own limits for the AI analysis of
/// reviews. The runner itself (<c>Assistant:Provider</c>, <c>ClaudePath</c>) is 007's.
/// </summary>
public sealed class ReviewAiOptions
{
    public const string Section = "Reviews:Ai";

    /// <summary>Server limit for one AI run; the endpoint cancels its call after it.</summary>
    public int TimeoutSeconds { get; set; } = 18;

    /// <summary>AI runs at once, all Owners together (one per Owner).</summary>
    public int MaxConcurrent { get; set; } = 2;

    /// <summary>Analyses one user may start per minute (rate limit <c>feedback-analyze</c>); the tests that run many raise it.</summary>
    public int PermitsPerMinute { get; set; } = DefaultPermitsPerMinute;

    public const int DefaultPermitsPerMinute = 5;
}
