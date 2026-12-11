using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// Auto-fill of a zone (002 tasks.md T051; FR-012; research.md B6, B7, D8): N spaces in one row along the
/// long side at 90°, 60°, 45° and 0°, all inside the zone (rotated zones too); the width:length guard
/// 1:1.5–1:3 with the counts that fit; the 20-unit size guard; codes from the zone's letter.
/// </summary>
public sealed class AutoFillTests
{
    // 1000 × 100: at 90°, N spaces are 1000/N wide and 100 deep, so 15 to 30 spaces fit 1:1.5–1:3.
    private static ZoneDto Zone(double width = 1000, double length = 100, double rotation = 0, string letter = "A") =>
        new(Guid.NewGuid(), letter, 1200, 700, width, length, rotation, null, null);

    /// <summary>Every corner of every space is inside the zone (a hundredth of a unit of rounding allowed).</summary>
    private static void AssertInside(ZoneDto zone, IEnumerable<SpaceDto> spaces)
    {
        var shape = new Shape(zone.X, zone.Y, zone.Width, zone.Length, zone.Rotation);
        foreach (var space in spaces)
        {
            foreach (var (x, y) in new Shape(space.X, space.Y, space.Width, space.Length, space.Rotation).Corners())
            {
                var (lx, ly) = shape.ToLocal(x, y);
                Assert.InRange(Math.Abs(lx), 0, (zone.Width / 2) + 0.01);
                Assert.InRange(Math.Abs(ly), 0, (zone.Length / 2) + 0.01);
            }
        }
    }

    private static double Ratio(SpaceDto space) => space.Length / space.Width;

    [Theory]
    [InlineData(90)]
    [InlineData(60)]
    [InlineData(45)]
    public void N_spaces_fill_one_row_along_the_long_side_inside_the_zone(int angle)
    {
        var zone = Zone();

        var result = AutoFill.Generate(zone, 18, angle, []);

        Assert.True(result.Succeeded);
        Assert.Equal(18, result.Spaces.Count);
        AssertInside(zone, result.Spaces);
        Assert.All(result.Spaces, s => Assert.Equal(zone.Id, s.ZoneId));
        Assert.All(result.Spaces, s => Assert.Equal(SpaceType.Standard, s.Type));
        Assert.All(result.Spaces, s => Assert.InRange(Ratio(s), AutoFill.MinRatio, AutoFill.MaxRatio));
        Assert.Equal(18, result.Spaces.Select(s => s.Id).Distinct().Count());

        // One row: same depth, evenly spaced along the long side, tilted by 90° − angle.
        Assert.All(result.Spaces, s => Assert.Equal(zone.Y, s.Y, 6));
        var xs = result.Spaces.Select(s => s.X).ToList();
        var steps = xs.Zip(xs.Skip(1), (a, b) => b - a).ToList();
        Assert.All(steps, d => Assert.Equal(steps[0], d, 6));
        Assert.All(result.Spaces, s => Assert.Equal(90 - angle, s.Rotation, 6));
    }

    [Fact]
    public void At_90_degrees_a_space_is_the_long_side_split_evenly_by_the_depth()
    {
        var result = AutoFill.Generate(Zone(), 20, 90, []);

        Assert.All(result.Spaces, s => Assert.Equal((50.0, 100.0), (s.Width, s.Length)));
    }

    [Fact]
    public void At_0_degrees_spaces_are_parallel_to_the_row()
    {
        var zone = Zone(width: 1000, length: 100);

        var result = AutoFill.Generate(zone, 4, 0, []); // 250 long, 100 wide: 1:2.5

        Assert.True(result.Succeeded);
        Assert.All(result.Spaces, s => Assert.Equal((100.0, 250.0, 90.0), (s.Width, s.Length, s.Rotation)));
        AssertInside(zone, result.Spaces);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(60)]
    [InlineData(45)]
    [InlineData(0)]
    public void A_rotated_or_upright_zone_is_filled_along_its_own_long_side(int angle)
    {
        var upright = Zone(width: 100, length: 1000, rotation: 30); // the long side is the zone's own y axis
        var count = angle == 0 ? 4 : 18;

        var result = AutoFill.Generate(upright, count, angle, []);

        Assert.True(result.Succeeded, result.Problem.ToString());
        AssertInside(upright, result.Spaces);
        var shape = new Shape(upright.X, upright.Y, upright.Width, upright.Length, upright.Rotation);
        Assert.All(result.Spaces, s => Assert.Equal(0.0, shape.ToLocal(s.X, s.Y).X, 6)); // centred across the zone
    }

    [Fact]
    public void Spaces_too_narrow_are_refused_with_fewer_counts_suggested()
    {
        var result = AutoFill.Generate(Zone(), 40, 90, []); // 25 × 100: 1:4

        Assert.False(result.Succeeded);
        Assert.Empty(result.Spaces);
        Assert.Equal(AutoFillProblem.TooNarrow, result.Problem);
        Assert.True(result.SuggestFewer);
        Assert.Equal((15, 30), (result.FitMin, result.FitMax)); // 100 / (1000/N) between 1.5 and 3
    }

    [Fact]
    public void Spaces_too_wide_are_refused_with_more_counts_suggested()
    {
        var result = AutoFill.Generate(Zone(), 10, 90, []); // 100 × 100: 1:1

        Assert.Equal(AutoFillProblem.TooWide, result.Problem);
        Assert.False(result.SuggestFewer);
        Assert.Equal((15, 30), (result.FitMin, result.FitMax));
    }

    [Fact]
    public void At_0_degrees_too_long_spaces_need_more_spaces()
    {
        var result = AutoFill.Generate(Zone(), 2, 0, []); // 500 long, 100 wide: 1:5

        Assert.Equal(AutoFillProblem.TooNarrow, result.Problem);
        Assert.False(result.SuggestFewer); // fewer would make them longer still
        Assert.Equal((4, 6), (result.FitMin, result.FitMax));
    }

    [Fact]
    public void Spaces_under_20_units_are_refused_as_too_small()
    {
        var tiny = Zone(width: 150, length: 30); // 10 spaces at 90°: 15 × 30, a good ratio but too small

        var result = AutoFill.Generate(tiny, 10, 90, []);

        Assert.Equal(AutoFillProblem.TooSmall, result.Problem);
        Assert.Empty(result.Spaces);
        Assert.Null(result.FitMin); // 1:1.5 needs 8+ spaces, 20-unit sides at most 7
    }

    [Fact]
    public void Codes_come_from_the_zone_letter_and_skip_codes_used_in_the_parking()
    {
        var result = AutoFill.Generate(Zone(letter: "C"), 15, 90, ["C02", "c04", "A01"]);

        Assert.Equal(
            new[] { "C01", "C03", "C05", "C06", "C07", "C08", "C09", "C10", "C11", "C12", "C13", "C14", "C15", "C16", "C17" },
            result.Spaces.Select(s => s.Code));
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(100, 90)]
    [InlineData(10, 30)]
    public void A_count_or_angle_out_of_range_is_invalid(int count, int angle)
    {
        var result = AutoFill.Generate(Zone(), count, angle, []);

        Assert.Equal(AutoFillProblem.Invalid, result.Problem);
        Assert.Empty(result.Spaces);
    }
}
