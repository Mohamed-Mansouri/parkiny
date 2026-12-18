namespace Parkiny.Shared.Feedback;

// 009 contracts/api.md. Codes (source, aiNote, theme, sentiment, flag code) are lowercase English strings on the wire.

/// <summary>Positive, neutral and negative shares in percent; the three add up to 100.</summary>
public sealed record ReviewSharesDto(int Positive, int Neutral, int Negative);

/// <summary>A top theme: how many reviews carry it and the sentiment most of them have (server computed).</summary>
public sealed record ReviewThemeDto(string Theme, int Count, string Sentiment);

/// <summary>An improvement suggestion in both languages.</summary>
public sealed record ReviewSuggestionDto(string Fr, string En);

/// <summary>A current tag: the chips of one review.</summary>
public sealed record ReviewTagDto(Guid ReviewId, string Sentiment, IReadOnlyList<string> Themes);

/// <summary>The stored analysis of a parking.</summary>
public sealed record ReviewAnalysisDto(
    string Source,
    string? AiNote,
    DateTimeOffset CreatedAt,
    int ReviewCount,
    ReviewSharesDto Shares,
    IReadOnlyList<ReviewThemeDto> Themes,
    string? SummaryFr,
    string? SummaryEn,
    IReadOnlyList<ReviewSuggestionDto> Suggestions,
    IReadOnlyList<ReviewTagDto> Tags);

/// <summary>Calls #24 and #25: the page's state.</summary>
public sealed record ReviewAnalysisStateDto(
    bool AiAvailable,
    int CommentedCount,
    int Minimum,
    ReviewAnalysisDto? Analysis,
    int NewReviews,
    int ChangedReviews,
    bool CanReanalyse,
    bool ReplacedAi);

/// <summary>The « Signalé par l'IA » flag of a review (call #16).</summary>
public sealed record ReviewAiFlagDto(string Code, string ReasonFr, string ReasonEn);
