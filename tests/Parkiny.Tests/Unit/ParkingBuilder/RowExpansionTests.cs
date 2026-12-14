using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// <see cref="RowExpansion"/> (003 T030; data-model.md "Row", research.md R1 option C): a detected row
/// becomes N rotated rectangles with auto-fill's row geometry, on the given side of P1 → P2 (image axes,
/// y down), or nothing when the row fails the auto-fill guards.
/// </summary>
public sealed class RowExpansionTests
{
    private const int Precision = 6;

    private static DetectedRow Row(double x1, double y1, double x2, double y2, double depth, int count, int angle = 90, RowSide side = RowSide.Right) =>
        new(x1, y1, x2, y2, depth, count, angle, side);

    [Fact]
    public void A_row_at_90_degrees_gives_N_spaces_evenly_along_the_edge_with_the_depth_as_length()
    {
        var spaces = RowExpansion.Expand(Row(100, 100, 400, 100, depth: 200, count: 3));

        Assert.Equal(3, spaces.Count);
        Assert.Equal([150d, 250d, 350d], spaces.Select(s => Math.Round(s.X, Precision)).Order());
        Assert.All(spaces, s =>
        {
            Assert.Equal(200, s.Y, Precision); // right of a row going east (y down): below the edge
            Assert.Equal(100, s.Width, Precision);
            Assert.Equal(200, s.Length, Precision);
            Assert.Equal(0, s.Rotation, Precision);
        });
    }

    [Fact]
    public void The_left_side_puts_the_spaces_on_the_other_side_of_the_edge()
    {
        var spaces = RowExpansion.Expand(Row(100, 100, 400, 100, depth: 200, count: 3, side: RowSide.Left));

        Assert.Equal([150d, 250d, 350d], spaces.Select(s => Math.Round(s.X, Precision)).Order());
        Assert.All(spaces, s => Assert.Equal(0, s.Y, Precision)); // above the edge
        Assert.All(spaces, s => Assert.Equal(180, s.Rotation, Precision));
    }

    [Fact]
    public void A_row_going_down_with_spaces_on_its_right_lies_left_of_the_edge_on_screen()
    {
        var spaces = RowExpansion.Expand(Row(500, 0, 500, 300, depth: 200, count: 3));

        Assert.Equal([50d, 150d, 250d], spaces.Select(s => Math.Round(s.Y, Precision)).Order());
        Assert.All(spaces, s => Assert.Equal(400, s.X, Precision));
        Assert.All(spaces, s => Assert.Equal(90, s.Rotation, Precision));
    }

    [Fact]
    public void A_parallel_row_at_0_degrees_gives_spaces_long_along_the_edge()
    {
        var spaces = RowExpansion.Expand(Row(100, 50, 500, 50, depth: 100, count: 2, angle: 0));

        Assert.Equal([200d, 400d], spaces.Select(s => Math.Round(s.X, Precision)).Order());
        Assert.All(spaces, s =>
        {
            Assert.Equal(100, s.Y, Precision);
            Assert.Equal(100, s.Width, Precision); // across the row: the depth
            Assert.Equal(200, s.Length, Precision); // along the row: L / N
            Assert.Equal(90, s.Rotation, Precision);
        });
    }

    [Theory]
    [InlineData(60, 480)]
    [InlineData(45, 600)]
    public void An_angled_row_gives_N_tilted_spaces_evenly_spaced_on_the_side(int angle, double length)
    {
        var spaces = RowExpansion.Expand(Row(0, 0, length, 0, depth: 200, count: 4, angle: angle));

        Assert.Equal(4, spaces.Count);
        var xs = spaces.Select(s => s.X).Order().ToList();
        var steps = xs.Zip(xs.Skip(1), (a, b) => b - a).ToList();
        Assert.All(steps, step => Assert.Equal(steps[0], step, Precision));
        Assert.All(spaces, s =>
        {
            Assert.True(s.Y > 0, "the spaces lie on the right of the edge (below it)");
            Assert.Equal(90 - angle, s.Rotation, Precision);
            Assert.Equal(AutoFillProblem.None, AutoFill.CheckRatio(s.Width, s.Length));
        });
    }

    [Theory]
    [InlineData(100)] // 100 × 100: wider than 1:1.5
    [InlineData(400)] // 100 × 400: narrower than 1:3
    public void A_row_outside_the_ratio_guard_gives_nothing(double depth) =>
        Assert.Empty(RowExpansion.Expand(Row(100, 100, 400, 100, depth, count: 3)));

    [Fact]
    public void Count_1_and_99_are_expanded()
    {
        Assert.Single(RowExpansion.Expand(Row(0, 0, 100, 0, depth: 200, count: 1)));
        Assert.Equal(99, RowExpansion.Expand(Row(0, 0, 99 * 50, 0, depth: 100, count: 99)).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void A_count_outside_1_to_99_gives_nothing(int count) =>
        Assert.Empty(RowExpansion.Expand(Row(0, 0, 5000, 0, depth: 100, count)));

    [Fact]
    public void A_row_whose_ends_are_the_same_point_gives_nothing() =>
        Assert.Empty(RowExpansion.Expand(Row(100, 100, 100, 100, depth: 200, count: 3)));

    [Fact]
    public void An_angle_that_auto_fill_does_not_have_gives_nothing() =>
        Assert.Empty(RowExpansion.Expand(Row(100, 100, 400, 100, depth: 200, count: 3, angle: 30)));
}
