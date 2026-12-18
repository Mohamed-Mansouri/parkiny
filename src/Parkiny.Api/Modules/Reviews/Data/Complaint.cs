using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Data;

/// <summary>
/// A Driver's complaint about a booking, in any state (clarify Q1; <c>feedback.Complaints</c>). The Driver's
/// description is the first message in the UI but is stored here. One non-final complaint per booking (filtered
/// unique index, FR-010).
/// </summary>
public sealed class Complaint
{
    public Guid Id { get; set; }

    public Guid BookingId { get; set; }

    /// <summary>From the booking; the Owner is found through M1.</summary>
    public Guid ParkingId { get; set; }

    public Guid DriverId { get; set; }

    public ComplaintCategory Category { get; set; }

    /// <summary>10–1000 after trimming.</summary>
    public string Description { get; set; } = "";

    public ComplaintStatus Status { get; set; }

    public DateTime BookingStartUtc { get; set; }

    public DateTime BookingEndUtc { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The last status change, who and when (null until the first one).</summary>
    public DateTimeOffset? StatusChangedAt { get; set; }

    public Guid? StatusChangedBy { get; set; }

    public List<ComplaintMessage> Messages { get; set; } = [];
}
