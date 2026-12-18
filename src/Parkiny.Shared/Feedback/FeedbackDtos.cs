using System.Text.Json.Serialization;

namespace Parkiny.Shared.Feedback;

/// <summary>The category the Driver picks when filing a complaint (006 data-model.md <c>Complaint.Category</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ComplaintCategory>))]
public enum ComplaintCategory
{
    PlaceOccupied,
    WrongInfo,
    Safety,
    Payment,
    Other,
}

/// <summary>
/// Where a complaint stands. <see cref="Resolved"/> and <see cref="Rejected"/> are final (see <see cref="ComplaintRules"/>).
/// Stored as <c>tinyint</c>: the numbers are part of the schema, do not reorder.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ComplaintStatus>))]
public enum ComplaintStatus
{
    Open = 0,
    InProgress = 1,
    Resolved = 2,
    Rejected = 3,
}

/// <summary>The role a complaint message was written with; set by the endpoint group, never by the request body.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AuthorRole>))]
public enum AuthorRole
{
    Driver,
    Owner,
    Administrator,
}

/// <summary>What the Administrator did to a review (the moderation history).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ModerationAction>))]
public enum ModerationAction
{
    Hidden = 0,
    Restored = 1,
}

/// <summary>What the Payment complaint shows about the booking's payment (spec US4.5): M3's facts, read-only.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ComplaintPaymentState>))]
public enum ComplaintPaymentState
{
    Paid,
    RefundInProgress,
    Refunded,

    /// <summary>The booking has no charge (« Non payé »).</summary>
    Unpaid,

    /// <summary>M3 did not answer; the complaint still opens and is read.</summary>
    Unavailable,
}

// ---- Reviews -------------------------------------------------------------------------------------------------

/// <summary>Body of <c>POST /driver/bookings/{id}/review</c> and <c>PUT /driver/reviews/{id}</c>.</summary>
public sealed record ReviewRequest(int Stars, string? Comment);

/// <summary>The Owner's public reply to a review (<c>ReviewDto.Reply</c>).</summary>
public sealed record ReplyDto(string OwnerName, string Text, DateTimeOffset At, bool Edited);

/// <summary>Body of <c>PUT /owner/reviews/{id}/reply</c>.</summary>
public sealed record ReplyRequest(string? Text);

/// <summary>A visible review on the public list. No user id, e-mail, plate or booking id (research R6).</summary>
public sealed record ReviewDto(
    Guid Id, int Stars, string? Comment, string AuthorName, DateTimeOffset CreatedAt, bool Edited, ReplyDto? Reply);

/// <summary>The parking's totals: average to one decimal (null without a visible review), count, and counts per star 1..5.</summary>
public sealed record RatingSummaryDto(double? Average, int Count, IReadOnlyList<int> PerStar);

/// <summary>Call #1: one page of visible reviews, newest first, with the parking's totals (the star filter does not change them).</summary>
public sealed record ReviewPage(RatingSummaryDto Summary, IReadOnlyList<ReviewDto> Items, bool HasMore);

/// <summary>« Mes avis »: the author's own review, hidden ones included with the reason.</summary>
public sealed record MyReviewDto(
    Guid Id,
    Guid ParkingId,
    string ParkingName,
    int Stars,
    string? Comment,
    DateTime StartUtc,
    DateTime EndUtc,
    DateTimeOffset CreatedAt,
    bool Edited,
    bool Hidden,
    string? HiddenReason,
    ReplyDto? Reply);

/// <summary>Call #6: what the caller's booking cards need (the review and the open complaint, by booking id).</summary>
public sealed record BookingFeedbackState(Guid BookingId, Guid? ReviewId, Guid? OpenComplaintId);

/// <summary>Call #11: a parking of the Owner (not archived) with its open complaints.</summary>
public sealed record OwnerParkingDto(Guid Id, string Name, int OpenComplaints);

// ---- Moderation ---------------------------------------------------------------------------------------------

/// <summary>Body of <c>POST /admin/reviews/{id}/hide</c> (5–300 characters).</summary>
public sealed record HideReviewRequest(string? Reason);

/// <summary>The Administrator's view of a review (names, never e-mails).</summary>
public sealed record AdminReviewDto(
    Guid Id,
    Guid ParkingId,
    string ParkingName,
    string AuthorName,
    int Stars,
    string? Comment,
    DateTimeOffset CreatedAt,
    bool Hidden,
    ReplyDto? Reply,
    ReviewAiFlagDto? AiFlag = null,
    bool ParkingAiAnalysed = false);

/// <summary>One line of a review's moderation history, oldest first.</summary>
public sealed record ModerationEntryDto(ModerationAction Action, string? Reason, string AdminName, DateTimeOffset At);

// ---- Complaints ---------------------------------------------------------------------------------------------

/// <summary>Body of <c>POST /driver/bookings/{id}/complaints</c>.</summary>
public sealed record ComplaintRequest(ComplaintCategory Category, string? Description);

/// <summary>Body of the three <c>…/complaints/{id}/messages</c> calls (1–1000 characters).</summary>
public sealed record ComplaintMessageRequest(string? Text);

/// <summary>Body of <c>POST /admin/complaints/{id}/status</c>.</summary>
public sealed record SetComplaintStatusRequest(ComplaintStatus Status);

/// <summary>A line of a complaint list. <see cref="DriverName"/> is filled for the Owner and the Administrator only.</summary>
public sealed record ComplaintSummaryDto(
    Guid Id,
    Guid BookingId,
    string ParkingName,
    ComplaintCategory Category,
    ComplaintStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastMessageAt,
    string? DriverName = null);

/// <summary>One message of the conversation (oldest first).</summary>
public sealed record ComplaintMessageDto(Guid Id, AuthorRole AuthorRole, string AuthorName, string Text, DateTimeOffset At);

/// <summary>
/// The payment state of a <see cref="ComplaintCategory.Payment"/> complaint: read from M3 on each view, never copied
/// (data-model.md "Not stored"). <see cref="AmountMillimes"/> is absent when the booking has no charge or M3 is down.
/// </summary>
public sealed record ComplaintPaymentDto(ComplaintPaymentState State, int? AmountMillimes);

/// <summary>A complaint with its conversation, for the Driver, the Owner of its parking or the Administrator.</summary>
public sealed record ComplaintDto(
    Guid Id,
    Guid BookingId,
    Guid ParkingId,
    string ParkingName,
    string DriverName,
    ComplaintCategory Category,
    string Description,
    ComplaintStatus Status,
    DateTimeOffset CreatedAt,
    DateTime BookingStartUtc,
    DateTime BookingEndUtc,
    IReadOnlyList<ComplaintMessageDto> Messages,
    ComplaintPaymentDto? Payment = null);
