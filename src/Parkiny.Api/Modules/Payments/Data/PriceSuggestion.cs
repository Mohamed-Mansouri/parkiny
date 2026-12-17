using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Data;

/// <summary>
/// One suggested rate for one space type of a parking (008 data-model.md <c>payments.PriceSuggestions</c>).
/// Ids of parkings and users are plain columns (no foreign key into other schemas). The AI prompt and raw
/// answer are never stored.
/// </summary>
public sealed class PriceSuggestion
{
    public const int SpaceTypeMaxLength = 10;
    public const int SourceMaxLength = 5;
    public const int ConfidenceMaxLength = 6;
    public const int LimitedMaxLength = 7;
    public const int ReasonCodeMaxLength = 20;
    public const int AiNoteMaxLength = 20;
    public const int DecisionMaxLength = 7;

    public Guid Id { get; set; }

    public Guid ParkingId { get; set; }

    /// <summary>The Owner who pressed the button.</summary>
    public Guid RequestedBy { get; set; }

    public SpaceType SpaceType { get; set; }

    /// <summary>The rate when asked (100–100 000 millimes).</summary>
    public int OldMillimes { get; set; }

    /// <summary>The rate after the limits (100–100 000 millimes).</summary>
    public int SuggestedMillimes { get; set; }

    public PriceSource Source { get; set; }

    /// <summary>Null for <see cref="PriceSource.Rules"/>.</summary>
    public PriceConfidence? Confidence { get; set; }

    public PriceLimit Limited { get; set; }

    /// <summary>Rules rows only: <c>occupancy_high</c>, <c>occupancy_low</c>, <c>occupancy_stable</c>.</summary>
    public string? ReasonCode { get; set; }

    /// <summary>0–100, the occupancy the rules reason shows.</summary>
    public int? OccupancyPercent { get; set; }

    public string? ReasonFr { get; set; }

    public string? ReasonEn { get; set; }

    /// <summary>Fewer than 10 bookings in the window: the row is rule-based.</summary>
    public bool InsufficientData { get; set; }

    /// <summary>Why a rules row is not AI (<see cref="PricingRules.Notes"/>).</summary>
    public string? AiNote { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public PriceDecision Decision { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public Guid? DecidedBy { get; set; }
}
