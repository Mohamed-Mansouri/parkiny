namespace Parkiny.Api.Modules.Reviews.Data;

/// <summary>
/// The Owner's one public reply to a review (<c>feedback.ReviewReplies</c>); deleted with its review. It stays stored
/// while the review is hidden and comes back with a restore.
/// </summary>
public sealed class ReviewReply
{
    public Guid Id { get; set; }

    /// <summary>Unique: one reply per review.</summary>
    public Guid ReviewId { get; set; }

    /// <summary>The Owner who wrote it (the name is read live from Core).</summary>
    public Guid OwnerId { get; set; }

    /// <summary>1–500 after trimming.</summary>
    public string Text { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? EditedAt { get; set; }

    public Review? Review { get; set; }
}
