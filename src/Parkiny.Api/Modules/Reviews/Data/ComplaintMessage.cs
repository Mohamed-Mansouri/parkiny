using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Data;

/// <summary>One message of a complaint's conversation (<c>feedback.ComplaintMessages</c>), deleted with its complaint.</summary>
public sealed class ComplaintMessage
{
    public Guid Id { get; set; }

    public Guid ComplaintId { get; set; }

    /// <summary>The name is read live from Core.</summary>
    public Guid AuthorId { get; set; }

    /// <summary>The role used for this message, set by the endpoint group (never by the request body).</summary>
    public AuthorRole AuthorRole { get; set; }

    /// <summary>1–1000 after trimming.</summary>
    public string Text { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }

    public Complaint? Complaint { get; set; }
}
