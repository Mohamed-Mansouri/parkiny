using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// <see cref="SuggestionAcceptance"/> (003 T033; FR-011, research.md R6, data-model.md "Accepted suggestion →
/// Space"): zone by centre (first in drawing order), the zone's next free code, else the next P code; codes
/// used anywhere in the parking are skipped; the space is Standard and in service.
/// </summary>
public sealed class SuggestionAcceptanceTests
{
    // Zone A: x 0–500, y 0–200. Zone B overlaps its right end: x 400–900.
    private static readonly ZoneDto ZoneA = new(Guid.NewGuid(), "A", 250, 100, 500, 200, 0, null, null);
    private static readonly ZoneDto ZoneB = new(Guid.NewGuid(), "B", 650, 100, 500, 200, 0, null, null);

    private static Shape At(double x, double y) => new(x, y, 50, 100, 30);

    [Fact]
    public void A_centre_inside_a_zone_joins_it_with_the_next_free_code_skipping_codes_used_elsewhere()
    {
        var spaces = SuggestionAcceptance.Accept([At(100, 100), At(200, 100)], [ZoneA], usedCodes: ["A01", "a03"]);

        Assert.Equal(["A02", "A04"], spaces.Select(s => s.Code)); // codes are compared normalized: "a03" is A03
        Assert.All(spaces, s => Assert.Equal(ZoneA.Id, s.ZoneId));
    }

    [Fact]
    public void A_centre_in_no_zone_is_a_loose_space_with_the_next_P_code()
    {
        var spaces = SuggestionAcceptance.Accept([At(1500, 800), At(1600, 800)], [ZoneA], usedCodes: ["P01", "A01"]);

        Assert.Equal(["P02", "P03"], spaces.Select(s => s.Code));
        Assert.All(spaces, s => Assert.Null(s.ZoneId));
    }

    [Fact]
    public void Where_zones_overlap_the_first_in_drawing_order_wins()
    {
        var space = Assert.Single(SuggestionAcceptance.Accept([At(450, 100)], [ZoneB, ZoneA], usedCodes: []));

        Assert.Equal(ZoneB.Id, space.ZoneId);
        Assert.Equal("B01", space.Code);
    }

    [Fact]
    public void The_space_is_standard_in_service_at_the_suggestions_geometry()
    {
        var space = Assert.Single(SuggestionAcceptance.Accept([At(1500, 800)], [], usedCodes: []));

        Assert.Equal(SpaceType.Standard, space.Type);
        Assert.False(space.OutOfService);
        Assert.Equal((1500d, 800d, 50d, 100d, 30d), (space.X, space.Y, space.Width, space.Length, space.Rotation));
        Assert.NotEqual(Guid.Empty, space.Id);
    }
}
