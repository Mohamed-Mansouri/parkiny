namespace Parkiny.Api.Modules.Payments.Pricing.Suggestions;

/// <summary>
/// Section <c>Pricing:Ai</c> of the configuration (008 contracts/pricing-ai.md, decision D2): M3's own limits
/// for the AI price suggestion. The runner itself (<c>Assistant:Provider</c>, <c>ClaudePath</c>) is 007's.
/// </summary>
public sealed class PricingAiOptions
{
    public const string Section = "Pricing:Ai";

    /// <summary>Server limit for one AI run; the endpoint cancels its call after it.</summary>
    public int TimeoutSeconds { get; set; } = 18;

    /// <summary>AI runs at once, all Owners together (one per Owner).</summary>
    public int MaxConcurrent { get; set; } = 2;
}
