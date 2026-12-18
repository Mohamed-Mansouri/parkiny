using Parkiny.Shared.Feedback;

namespace Parkiny.Tests.Unit.Feedback;

/// <summary>
/// <see cref="ComplaintRules"/> (006 T002; SC-005): exactly Open → InProgress | Rejected and
/// InProgress → Resolved | Rejected are accepted; the same status and anything from a final status are refused.
/// </summary>
public sealed class ComplaintRulesTests
{
    private static readonly ComplaintStatus[] All = Enum.GetValues<ComplaintStatus>();

    private static readonly HashSet<(ComplaintStatus, ComplaintStatus)> Accepted =
    [
        (ComplaintStatus.Open, ComplaintStatus.InProgress),
        (ComplaintStatus.Open, ComplaintStatus.Rejected),
        (ComplaintStatus.InProgress, ComplaintStatus.Resolved),
        (ComplaintStatus.InProgress, ComplaintStatus.Rejected),
    ];

    public static TheoryData<ComplaintStatus, ComplaintStatus> EveryPair()
    {
        var data = new TheoryData<ComplaintStatus, ComplaintStatus>();
        foreach (var from in All)
        {
            foreach (var to in All)
            {
                data.Add(from, to);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryPair))]
    public void Only_the_four_moves_of_the_machine_are_accepted(ComplaintStatus from, ComplaintStatus to) =>
        Assert.Equal(Accepted.Contains((from, to)), ComplaintRules.CanMove(from, to));

    [Fact]
    public void There_are_sixteen_pairs_and_four_are_accepted()
    {
        var pairs = All.SelectMany(f => All.Select(t => (f, t))).ToList();
        Assert.Equal(16, pairs.Count);
        Assert.Equal(4, pairs.Count(p => ComplaintRules.CanMove(p.f, p.t)));
    }

    [Theory]
    [InlineData(ComplaintStatus.Open, false)]
    [InlineData(ComplaintStatus.InProgress, false)]
    [InlineData(ComplaintStatus.Resolved, true)]
    [InlineData(ComplaintStatus.Rejected, true)]
    public void Resolved_and_rejected_are_final(ComplaintStatus status, bool closed) =>
        Assert.Equal(closed, ComplaintRules.IsClosed(status));

    [Fact]
    public void A_final_status_has_no_way_out() =>
        Assert.All(All.Where(ComplaintRules.IsClosed), final => Assert.All(All, to => Assert.False(ComplaintRules.CanMove(final, to))));

    [Fact]
    public void The_stored_numbers_do_not_move()
    {
        Assert.Equal(0, (int)ComplaintStatus.Open);
        Assert.Equal(1, (int)ComplaintStatus.InProgress);
        Assert.Equal(2, (int)ComplaintStatus.Resolved);
        Assert.Equal(3, (int)ComplaintStatus.Rejected);
        Assert.Equal(0, (int)ModerationAction.Hidden);
        Assert.Equal(1, (int)ModerationAction.Restored);
    }
}
