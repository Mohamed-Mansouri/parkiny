namespace Parkiny.Shared.Feedback;

/// <summary>
/// M4's problem type codes and field error codes (006 contracts/api.md). The client shows
/// <c>Feedback_Error_&lt;code&gt;</c> from <c>UiText</c>; the shared codes (<c>not_found</c>…) are in <see cref="Core.ProblemTypes"/>.
/// </summary>
public static class FeedbackProblemTypes
{
    /// <summary>The booking is not <c>Ended</c> (checked in, slot over): no review yet (409).</summary>
    public const string NotReviewable = "not_reviewable";

    /// <summary>The booking already has a review (409; also a lost race on the unique index).</summary>
    public const string AlreadyReviewed = "already_reviewed";

    /// <summary>The review is hidden: it can be deleted but not edited or replied to (409).</summary>
    public const string ReviewHidden = "review_hidden";

    /// <summary>Restore of a review that is not hidden (409).</summary>
    public const string ReviewNotHidden = "review_not_hidden";

    /// <summary>Hide of a review that is already hidden (409, no history entry).</summary>
    public const string AlreadyHidden = "already_hidden";

    /// <summary>The complaint is final: no message, no move (409).</summary>
    public const string ComplaintClosed = "complaint_closed";

    /// <summary>The booking already has a non-final complaint (409).</summary>
    public const string ComplaintOpen = "complaint_open";

    /// <summary>A status move the machine refuses, the same status included (409).</summary>
    public const string InvalidTransition = "invalid_transition";

    /// <summary>A 400 problem: <c>errors</c> maps each wrong field to one of the field codes below.</summary>
    public const string Invalid = "invalid";

    // Field codes, the values of `errors` in a 400 `invalid` problem.
    public const string StarsRange = "stars_range";
    public const string CommentTooLong = "comment_too_long";
    public const string DescriptionLength = "description_length";
    public const string MessageLength = "message_length";
    public const string ReasonLength = "reason_length";
    public const string ReplyLength = "reply_length";

    /// <summary>Codes of the 409 problems, in contracts/api.md order.</summary>
    public static readonly IReadOnlyList<string> Conflicts =
    [
        NotReviewable, AlreadyReviewed, ReviewHidden, ReviewNotHidden, AlreadyHidden, ComplaintClosed, ComplaintOpen, InvalidTransition,
    ];

    /// <summary>The field error codes of a 400.</summary>
    public static readonly IReadOnlyList<string> FieldCodes =
    [
        StarsRange, CommentTooLong, DescriptionLength, MessageLength, ReasonLength, ReplyLength,
    ];

    /// <summary>Every code the client has a text for (<c>Feedback_Error_&lt;code&gt;</c>), besides the shared <c>not_found</c>.</summary>
    public static readonly IReadOnlyList<string> All = [Invalid, .. Conflicts, .. FieldCodes];
}
