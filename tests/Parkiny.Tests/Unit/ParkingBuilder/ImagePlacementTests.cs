using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// <see cref="ImagePlacement"/> (003 T016; data-model.md <c>LevelImage.X</c>, <c>LevelImage.Y</c>,
/// <c>LevelImage.Scale</c>, <c>LevelImage.Rotation</c>).
/// </summary>
public sealed class ImagePlacementTests
{
    private const int Precision = 6;

    [Theory]
    [InlineData(4000, 3000)]
    [InlineData(1000, 4000)]
    [InlineData(2400, 1400)]
    [InlineData(10, 10)]
    public void The_upload_fit_puts_the_whole_image_on_the_board_centred(int width, int height)
    {
        var placement = ImagePlacement.Fit(width, height);
        var frame = ImagePlacement.Frame(placement, width, height);

        Assert.Equal((Board.Width / 2.0, Board.Height / 2.0, 0d, false), (placement.X, placement.Y, placement.Rotation, placement.Hidden));
        Assert.True(frame.IsInsideBoard());
        // As large as possible: one side touches the board's edges.
        Assert.True(Math.Abs(frame.Width - Board.Width) < 1e-9 || Math.Abs(frame.Length - Board.Height) < 1e-9);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(812.5, 410)]
    [InlineData(4000, 3000)]
    public void Pixel_to_board_and_back_round_trips_under_scale_and_rotation(double px, double py)
    {
        foreach (var rotation in new[] { 0d, 15, 90, 137.5, 270 })
        {
            var placement = new ImagePlacementDto(900, 650, 0.35, rotation, false);

            var (bx, by) = ImagePlacement.ToBoard(placement, 4000, 3000, px, py);
            var (rx, ry) = ImagePlacement.ToPixel(placement, 4000, 3000, bx, by);

            Assert.Equal(px, rx, Precision);
            Assert.Equal(py, ry, Precision);
        }
    }

    [Fact]
    public void The_image_centre_is_the_placement_and_its_corner_turns_with_it()
    {
        var placement = new ImagePlacementDto(1200, 700, 0.5, 90, false);

        var centre = ImagePlacement.ToBoard(placement, 400, 200, 200, 100);
        var topLeft = ImagePlacement.ToBoard(placement, 400, 200, 0, 0);

        Assert.Equal(1200, centre.X, Precision);
        Assert.Equal(700, centre.Y, Precision);
        // Local (-100, -50) turned 90° clockwise is (50, -100).
        Assert.Equal(1250, topLeft.X, Precision);
        Assert.Equal(600, topLeft.Y, Precision);
    }

    [Fact]
    public void A_rotated_pixel_rectangle_maps_to_a_board_shape_with_the_rotation_added()
    {
        var placement = new ImagePlacementDto(1000, 500, 0.5, 300, false);

        var shape = ImagePlacement.ToBoard(placement, 2000, 1000, new PixelRectDto(1000, 500, 100, 200, 90));

        Assert.Equal(1000, shape.X, Precision);
        Assert.Equal(500, shape.Y, Precision);
        Assert.Equal((50d, 100d), (shape.Width, shape.Length));
        Assert.Equal(30, shape.Rotation, Precision); // 90 + 300 = 390 → 30
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-0.1, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(0.001, true)]
    [InlineData(3, true)]
    public void A_placement_needs_a_positive_scale(double scale, bool valid)
    {
        var errors = ImagePlacement.Validate(new ImagePlacementDto(100, 100, scale, 0, false));

        Assert.Equal(!valid, errors.ContainsKey(ImagePlacement.ScaleField));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(359.9, true)]
    [InlineData(360, true)]
    [InlineData(360.5, false)]
    [InlineData(-1, false)]
    public void A_placement_needs_a_rotation_from_0_to_360(double rotation, bool valid)
    {
        var errors = ImagePlacement.Validate(new ImagePlacementDto(100, 100, 1, rotation, false));

        Assert.Equal(!valid, errors.ContainsKey(ImagePlacement.RotationField));
    }
}
