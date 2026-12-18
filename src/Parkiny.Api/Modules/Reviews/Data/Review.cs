namespace Parkiny.Api.Modules.Reviews.Data;

/// <summary>
/// One Driver's review of one ended booking (006 data-model.md <c>feedback.Reviews</c>). Ids of bookings, parkings and
/// users are plain columns (constitution I). The slot is a snapshot, so the review lists without calling M2.
/// </summary>
public sealed class Review
{
    /// <summary>Unique per booking (FR-002).</summary>
    public Guid Id { get; set; }

    public Guid BookingId { get; set; }

    public Guid ParkingId { get; set; }

    /// <summary>The Driver; kept here, never returned to others.</summary>
    public Guid AuthorId { get; set; }

    /// <summary>1–5 (check constraint).</summary>
    public int Stars { get; set; }

    /// <summary>Trimmed, at most 500; empty is stored as null (FR-003).</summary>
    public string? Comment { get; set; }

    public DateTime BookingStartUtc { get; set; }

    public DateTime BookingEndUtc { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Set by an edit; the review keeps its place in the list.</summary>
    public DateTimeOffset? EditedAt { get; set; }

    /// <summary>Current moderation state; the history is in <see cref="ReviewModeration"/>.</summary>
    public bool IsHidden { get; set; }

    public ReviewReply? Reply { get; set; }
}
