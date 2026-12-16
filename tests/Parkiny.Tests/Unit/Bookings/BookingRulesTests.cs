using Parkiny.Shared.Bookings;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary><see cref="BookingRules"/>: overlap and « Choisir pour moi » (004 T029; FR-008, FR-010; R6).</summary>
public sealed class BookingRulesTests
{
    private static readonly DateTime T = new(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);

    private static PickCandidate Space(string code, int level = 0, SpaceType type = SpaceType.Standard, bool outOfService = false) =>
        new(Guid.NewGuid(), level, code, type, outOfService);

    [Fact]
    public void Slots_overlap_when_each_starts_before_the_other_ends()
    {
        Assert.True(BookingRules.Overlaps(T, T.AddHours(2), T.AddHours(1), T.AddHours(3)));
        Assert.True(BookingRules.Overlaps(T, T.AddHours(4), T.AddHours(1), T.AddHours(2)));
        Assert.False(BookingRules.Overlaps(T, T.AddHours(2), T.AddHours(2), T.AddHours(3))); // touching ends
        Assert.False(BookingRules.Overlaps(T.AddHours(3), T.AddHours(4), T, T.AddHours(2)));
    }

    [Fact]
    public void Pick_order_is_level_then_code_and_skips_taken_and_out_of_service()
    {
        var b01 = Space("B01", level: 1);
        var a02 = Space("A02");
        var a01 = Space("A01");
        var a03 = Space("A03", outOfService: true);
        var a04 = Space("A04");

        var order = BookingRules.PickOrder([b01, a02, a03, a04, a01], new HashSet<Guid> { a01.Id }, pmr: false);

        Assert.Equal(["A02", "A04", "B01"], order.Select(s => s.Code));
    }

    [Fact]
    public void Pmr_spaces_are_picked_only_when_asked_and_then_only_them()
    {
        var pmr = Space("A01", type: SpaceType.Pmr);
        var electric = Space("A02", type: SpaceType.Electric);
        var standard = Space("A03");
        var none = new HashSet<Guid>();

        Assert.Equal(["A02", "A03"], BookingRules.PickOrder([pmr, electric, standard], none, pmr: false).Select(s => s.Code));
        Assert.Equal(["A01"], BookingRules.PickOrder([pmr, electric, standard], none, pmr: true).Select(s => s.Code));
    }

    [Fact]
    public void Only_pmr_spaces_free_means_no_space_fits_without_the_toggle()
    {
        var pmr = Space("A01", type: SpaceType.Pmr);
        var taken = Space("A02");

        Assert.Empty(BookingRules.PickOrder([pmr, taken], new HashSet<Guid> { taken.Id }, pmr: false));
    }
}
