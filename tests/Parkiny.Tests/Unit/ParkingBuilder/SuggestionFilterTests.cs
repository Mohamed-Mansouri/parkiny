using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// <see cref="SuggestionFilter"/> and <see cref="Shape.OverlapArea"/> (003 T032; FR-013, research.md R5,
/// data-model.md "Overlap rule"): more than 30 % of either area hides a suggestion as already drawn;
/// exactly 30 %, less, or touching edges leave it shown; too small or off the board: dropped, not counted.
/// </summary>
public sealed class SuggestionFilterTests
{
    // An existing space: 100 × 200 centred at (100, 100), i.e. x 50–150, y 0–200; area 20 000.
    private static readonly Shape Space = new(100, 100, 100, 200, 0);

    private static FilteredSuggestions Filter(params Shape[] suggestions) => SuggestionFilter.Apply(suggestions, [Space]);

    [Fact]
    public void An_overlap_of_31_percent_of_the_space_hides_the_suggestion()
    {
        var result = Filter(Space with { X = 100 + 69 }); // overlap 31 × 200 = 6 200 = 31 %

        Assert.Empty(result.Shown);
        Assert.Equal(1, result.AlreadyDrawn);
    }

    [Fact]
    public void An_overlap_of_exactly_30_percent_of_both_areas_shows_the_suggestion()
    {
        var result = Filter(Space with { X = 100 + 70 }); // overlap 30 × 200 = 6 000 = 30 %

        Assert.Equal([0], result.Shown);
        Assert.Equal(0, result.AlreadyDrawn);
    }

    [Fact]
    public void An_overlap_of_31_percent_of_the_suggestions_own_area_hides_it()
    {
        var big = new Shape(100, 300, 200, 400, 0); // x 0–200, area 80 000
        var small = new Shape(200 + 25 - 15.5, 300, 50, 100, 0); // 15.5 × 100 inside: 31 % of 5 000, 1.9 % of the space

        var result = SuggestionFilter.Apply([small], [big]);

        Assert.Empty(result.Shown);
        Assert.Equal(1, result.AlreadyDrawn);
        Assert.Equal(1, SuggestionFilter.Apply([small with { X = 210 }], [big]).Shown.Count); // 15 × 100: exactly 30 %
    }

    [Fact]
    public void Touching_edges_show_the_suggestion()
    {
        var touching = Space with { X = 200 }; // x 150–250: only the edge x = 150 is shared

        Assert.Equal(0, touching.OverlapArea(Space));
        Assert.Equal([0], Filter(touching).Shown);
    }

    [Fact]
    public void Rotated_rectangles_are_handled()
    {
        var turned = Space with { Rotation = 90 }; // 200 wide, 100 deep around the same centre: overlap 100 × 100

        Assert.Equal(10_000, turned.OverlapArea(Space), 6);
        Assert.Equal(1, Filter(turned).AlreadyDrawn);

        var square = new Shape(500, 500, 100, 100, 0);
        var diamond = square with { Rotation = 45 }; // a square and itself at 45°: 2(√2 − 1) s²
        Assert.Equal(2 * (Math.Sqrt(2) - 1) * 10_000, diamond.OverlapArea(square), 6);
        Assert.Equal(diamond.OverlapArea(square), square.OverlapArea(diamond), 6);
    }

    [Fact]
    public void Far_apart_shapes_dont_overlap() =>
        Assert.Equal(0, new Shape(1000, 1000, 50, 100, 30).OverlapArea(Space));

    [Fact]
    public void A_suggestion_under_the_20_unit_minimum_is_dropped_and_not_counted()
    {
        var result = Filter(new Shape(1000, 700, 19, 100, 0), Space with { X = 100 + 10 }, new Shape(1000, 900, 20, 40, 0));

        Assert.Equal([2], result.Shown);
        Assert.Equal(1, result.AlreadyDrawn);
    }

    [Fact]
    public void A_suggestion_not_wholly_on_the_board_is_dropped_and_not_counted()
    {
        var result = Filter(new Shape(10, 700, 50, 100, 0), new Shape(Board.Width - 10, 700, 50, 100, 0));

        Assert.Empty(result.Shown);
        Assert.Equal(0, result.AlreadyDrawn);
    }

    [Theory]
    [InlineData(0, 0, DetectionWording.NoneFound)]
    [InlineData(8, 0, DetectionWording.NoneHidden)]
    [InlineData(8, 3, DetectionWording.SomeHidden)]
    [InlineData(0, 3, DetectionWording.AllHidden)]
    public void The_wording_follows_the_counts(int shown, int alreadyDrawn, DetectionWording expected) =>
        Assert.Equal(expected, SuggestionFilter.Wording(shown, alreadyDrawn));
}
