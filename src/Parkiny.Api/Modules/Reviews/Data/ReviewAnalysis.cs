using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Data;

/// <summary>
/// The last analysis of a parking (009 data-model.md <c>feedback.ReviewAnalyses</c>): one row per parking, replaced on each run.
/// The prompt, the texts sent and the raw answer are never stored. Ids are plain columns (constitution I).
/// </summary>
public sealed class ReviewAnalysis
{
    public Guid Id { get; set; }

    /// <summary>Unique: only the last analysis is kept.</summary>
    public Guid ParkingId { get; set; }

    /// <summary>The Owner who ran it.</summary>
    public Guid RequestedBy { get; set; }

    public AnalysisSource Source { get; set; }

    /// <summary>Why it is automatic (<c>ai_off</c>, <c>ai_busy</c>, <c>ai_failed</c>, <c>ai_timeout</c>); null for an AI analysis.</summary>
    public string? AiNote { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Commented reviews covered (5–50).</summary>
    public int ReviewCount { get; set; }

    public byte PositivePercent { get; set; }

    public byte NeutralPercent { get; set; }

    public byte NegativePercent { get; set; }

    /// <summary>AI only.</summary>
    public string? SummaryFr { get; set; }

    /// <summary>AI only.</summary>
    public string? SummaryEn { get; set; }

    /// <summary>AI only: <c>[{"fr":"…","en":"…"}]</c>, 2–3 items, <c>nvarchar(max)</c>.</summary>
    public string? SuggestionsJson { get; set; }

    /// <summary>Top themes: <c>[{"theme":"cleanliness","count":7,"sentiment":"positive"}]</c>, at most 5.</summary>
    public string ThemesJson { get; set; } = "[]";

    public List<ReviewTag> Tags { get; set; } = [];
}
