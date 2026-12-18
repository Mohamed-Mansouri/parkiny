using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Data;

/// <summary>
/// One analysed review (009 data-model.md <c>feedback.ReviewTags</c>). <see cref="ReviewId"/> is a plain column: the row may
/// outlive a deleted review. A tag is current only while its <see cref="Stamp"/> equals the review's current stamp.
/// </summary>
public sealed class ReviewTag
{
    public Guid ReviewId { get; set; }

    public Guid AnalysisId { get; set; }

    public Guid ParkingId { get; set; }

    public ReviewSentiment Sentiment { get; set; }

    /// <summary>Bit set over <see cref="ReviewTheme"/> (1–3 bits, check 1..255).</summary>
    public short Themes { get; set; }

    /// <summary>The review's <c>EditedAt ?? CreatedAt</c> (UTC) when it was analysed.</summary>
    public DateTime Stamp { get; set; }

    /// <summary>« Signalé par l'IA »: set only by an AI analysis; the three flag columns are all null or all set.</summary>
    public ReviewFlagCode? FlagCode { get; set; }

    public string? FlagReasonFr { get; set; }

    public string? FlagReasonEn { get; set; }

    public ReviewAnalysis? Analysis { get; set; }
}
