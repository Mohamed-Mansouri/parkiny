using System.Text.Json.Serialization;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Shared.Payments;

/// <summary>Where a suggestion comes from (008 data-model.md <c>PriceSuggestions.Source</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PriceSource>))]
public enum PriceSource
{
    /// <summary>The developer's <c>claude -p</c>: « Proposé par l'IA ».</summary>
    Ai,

    /// <summary>The rules (occupancy above 80 % / below 30 %): « Suggestion automatique (sans IA) ».</summary>
    Rules,
}

/// <summary>The AI's confidence (« Faible / Moyenne / Élevée »); rule-based rows have none.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PriceConfidence>))]
public enum PriceConfidence
{
    Low,
    Medium,
    High,
}

/// <summary>Which limit cut a suggested rate (FR-006).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PriceLimit>))]
public enum PriceLimit
{
    None,

    /// <summary>The ±30 % bound: « Limité à ±30 % ».</summary>
    Percent,

    /// <summary>Only the absolute range 0.100–100.000 TND: « Limité à la plage autorisée ».</summary>
    Range,
}

/// <summary>What the Owner did with a suggestion.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PriceDecision>))]
public enum PriceDecision
{
    None,
    Applied,
    Ignored,
}

/// <summary>One suggestion row (008 contracts/api.md). Money in millimes.</summary>
public sealed record PriceSuggestionDto(
    Guid Id,
    SpaceType SpaceType,
    int OldMillimes,
    int SuggestedMillimes,
    PriceSource Source,
    PriceConfidence? Confidence,
    PriceLimit Limited,
    string? ReasonCode,
    int? OccupancyPercent,
    string? ReasonFr,
    string? ReasonEn,
    bool InsufficientData,
    string? AiNote,
    DateTimeOffset CreatedAt,
    PriceDecision Decision,
    DateTimeOffset? DecidedAt);

/// <summary><c>GET …/price-suggestions</c>: the page's state.</summary>
public sealed record PriceSuggestionsDto(
    string ParkingName,
    bool AiAvailable,
    bool CanSuggest,
    IReadOnlyList<PriceSuggestionDto> Pending,
    IReadOnlyList<PriceSuggestionDto> History);

/// <summary><c>POST …/price-suggestions</c>: the rows of one run and why they are automatic, if they are.</summary>
public sealed record PriceSuggestionRunDto(
    string? AiNote,
    bool InsufficientData,
    IReadOnlyList<PriceSuggestionDto> Suggestions,
    IReadOnlyList<SpaceType> WithoutRate);
