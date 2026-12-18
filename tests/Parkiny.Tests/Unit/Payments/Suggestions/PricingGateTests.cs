using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Payments.Pricing.Suggestions;

namespace Parkiny.Tests.Unit.Payments.Suggestions;

/// <summary><see cref="PricingGate"/> (008 T010, decision D2): one AI run per Owner, a global cap, leases free their place.</summary>
public sealed class PricingGateTests
{
    private static PricingGate Gate(int max = 2) => new(Options.Create(new PricingAiOptions { MaxConcurrent = max }));

    [Fact]
    public void The_same_owner_twice_is_refused()
    {
        var gate = Gate();
        var owner = Guid.NewGuid();
        var (lease, refusal) = gate.TryEnter(owner);
        Assert.NotNull(lease);
        Assert.Equal(PricingRefusal.None, refusal);

        var (second, again) = gate.TryEnter(owner);
        Assert.Null(second);
        Assert.Equal(PricingRefusal.OwnerBusy, again);
    }

    [Fact]
    public void A_third_run_beyond_the_cap_is_refused()
    {
        var gate = Gate(2);
        using var a = gate.TryEnter(Guid.NewGuid()).Lease;
        using var b = gate.TryEnter(Guid.NewGuid()).Lease;
        var (third, refusal) = gate.TryEnter(Guid.NewGuid());
        Assert.Null(third);
        Assert.Equal(PricingRefusal.Full, refusal);
    }

    [Fact]
    public void A_disposed_lease_frees_its_place_once()
    {
        var gate = Gate(1);
        var owner = Guid.NewGuid();
        var lease = gate.TryEnter(owner).Lease!;
        lease.Dispose();
        lease.Dispose(); // twice: must not free someone else's place

        using var next = gate.TryEnter(owner).Lease;
        Assert.NotNull(next);
        Assert.Equal(PricingRefusal.OwnerBusy, gate.TryEnter(owner).Refusal);
    }

    [Fact]
    public void Two_owners_run_side_by_side()
    {
        var gate = Gate(2);
        using var a = gate.TryEnter(Guid.NewGuid()).Lease;
        using var b = gate.TryEnter(Guid.NewGuid()).Lease;
        Assert.NotNull(a);
        Assert.NotNull(b);
    }

    [Fact]
    public void A_cap_below_one_still_lets_one_run()
    {
        var gate = Gate(0);
        using var lease = gate.TryEnter(Guid.NewGuid()).Lease;
        Assert.NotNull(lease);
    }
}
