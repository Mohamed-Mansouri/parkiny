using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Reviews.Analysis;

namespace Parkiny.Tests.Unit.Feedback.Analysis;

/// <summary><see cref="ReviewAnalysisGate"/> (009 T003): one AI run per user, a global cap, leases free their place.</summary>
public sealed class ReviewAnalysisGateTests
{
    private static ReviewAnalysisGate Gate(int max = 2) => new(Options.Create(new ReviewAiOptions { MaxConcurrent = max }));

    [Fact]
    public void The_same_user_twice_is_refused()
    {
        var gate = Gate();
        var user = Guid.NewGuid();
        var (lease, refusal) = gate.TryEnter(user);
        Assert.NotNull(lease);
        Assert.Equal(AnalysisRefusal.None, refusal);

        var (second, again) = gate.TryEnter(user);
        Assert.Null(second);
        Assert.Equal(AnalysisRefusal.OwnerBusy, again);
    }

    [Fact]
    public void A_third_run_beyond_the_cap_of_two_is_refused()
    {
        var gate = Gate(2);
        using var a = gate.TryEnter(Guid.NewGuid()).Lease;
        using var b = gate.TryEnter(Guid.NewGuid()).Lease;
        var (third, refusal) = gate.TryEnter(Guid.NewGuid());
        Assert.Null(third);
        Assert.Equal(AnalysisRefusal.Full, refusal);
    }

    [Fact]
    public void A_disposed_lease_frees_its_place_and_disposing_twice_is_safe()
    {
        var gate = Gate(1);
        var user = Guid.NewGuid();
        var lease = gate.TryEnter(user).Lease!;
        lease.Dispose();
        lease.Dispose();

        using var next = gate.TryEnter(user).Lease;
        Assert.NotNull(next);
        lease.Dispose(); // the old lease must not free the new run's place
        Assert.Equal(AnalysisRefusal.OwnerBusy, gate.TryEnter(user).Refusal);
    }

    [Fact]
    public void Two_users_run_side_by_side()
    {
        var gate = Gate(2);
        using var a = gate.TryEnter(Guid.NewGuid()).Lease;
        using var b = gate.TryEnter(Guid.NewGuid()).Lease;
        Assert.NotNull(a);
        Assert.NotNull(b);
    }

    [Fact]
    public void A_cap_below_one_still_lets_one_run_in()
    {
        var gate = Gate(0);
        using var a = gate.TryEnter(Guid.NewGuid()).Lease;
        Assert.NotNull(a);
        Assert.Equal(AnalysisRefusal.Full, gate.TryEnter(Guid.NewGuid()).Refusal);
    }

    [Fact]
    public void The_defaults_are_18_seconds_2_runs_and_5_permits_per_minute()
    {
        var options = new ReviewAiOptions();
        Assert.Equal(18, options.TimeoutSeconds);
        Assert.Equal(2, options.MaxConcurrent);
        Assert.Equal(5, options.PermitsPerMinute);
        Assert.Equal("Reviews:Ai", ReviewAiOptions.Section);
    }
}
