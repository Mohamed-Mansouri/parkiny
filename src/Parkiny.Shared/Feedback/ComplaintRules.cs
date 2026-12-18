namespace Parkiny.Shared.Feedback;

/// <summary>
/// The complaint status machine (006 plan.md "Complaint statuses", SC-005): <c>Open → InProgress | Rejected</c> and
/// <c>InProgress → Resolved | Rejected</c>; nothing else, not even the same status.
/// </summary>
public static class ComplaintRules
{
    /// <summary>Whether the Administrator may move a complaint from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static bool CanMove(ComplaintStatus from, ComplaintStatus to) => (from, to) switch
    {
        (ComplaintStatus.Open, ComplaintStatus.InProgress) => true,
        (ComplaintStatus.Open, ComplaintStatus.Rejected) => true,
        (ComplaintStatus.InProgress, ComplaintStatus.Resolved) => true,
        (ComplaintStatus.InProgress, ComplaintStatus.Rejected) => true,
        _ => false,
    };

    /// <summary>A final complaint accepts no message and no move.</summary>
    public static bool IsClosed(ComplaintStatus status) => status is ComplaintStatus.Resolved or ComplaintStatus.Rejected;
}
