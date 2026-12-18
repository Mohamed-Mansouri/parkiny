using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Data;

/// <summary>
/// One hide or restore of a review (<c>feedback.ReviewModerations</c>). <b>No foreign key</b> to <c>Reviews</c>: the
/// history is kept when the author deletes the review (decision D4, P-0171).
/// </summary>
public sealed class ReviewModeration
{
    public Guid Id { get; set; }

    public Guid ReviewId { get; set; }

    public ModerationAction Action { get; set; }

    /// <summary>5–300 for a hide, null for a restore.</summary>
    public string? Reason { get; set; }

    public Guid AdminId { get; set; }

    public DateTimeOffset At { get; set; }
}
