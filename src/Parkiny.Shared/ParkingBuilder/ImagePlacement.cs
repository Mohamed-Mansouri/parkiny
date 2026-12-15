namespace Parkiny.Shared.ParkingBuilder;

/// <summary>
/// Where a level image sits on the board (003 data-model.md <c>LevelImage.X</c>, <c>LevelImage.Y</c>,
/// <c>LevelImage.Scale</c>, <c>LevelImage.Rotation</c>): its centre, board units per image pixel, and a
/// clockwise rotation. Image pixels are counted from the image's top-left corner, after EXIF orientation.
/// </summary>
public static class ImagePlacement
{
    public const string XField = "x";
    public const string YField = "y";
    public const string ScaleField = "scale";
    public const string RotationField = "rotation";

    public const string ScaleMessage = "The scale must be greater than 0.";
    public const string RotationMessage = "The rotation must be between 0 and 360 degrees.";
    public const string PositionMessage = "The position must be a number.";

    /// <summary>The placement of a new image: centred, as large as the whole image fits on the board.</summary>
    public static ImagePlacementDto Fit(int pixelWidth, int pixelHeight) =>
        new(Board.Width / 2.0, Board.Height / 2.0, Math.Min(Board.Width / (double)pixelWidth, Board.Height / (double)pixelHeight), 0, false);

    /// <summary>The image's outline on the board.</summary>
    public static Shape Frame(ImagePlacementDto placement, int pixelWidth, int pixelHeight) =>
        new(placement.X, placement.Y, pixelWidth * placement.Scale, pixelHeight * placement.Scale, placement.Rotation);

    /// <summary>An image pixel as a board point.</summary>
    public static (double X, double Y) ToBoard(ImagePlacementDto placement, int pixelWidth, int pixelHeight, double px, double py) =>
        Frame(placement, pixelWidth, pixelHeight).ToBoard((px - (pixelWidth / 2.0)) * placement.Scale, (py - (pixelHeight / 2.0)) * placement.Scale);

    /// <summary>A board point as an image pixel (the inverse of <see cref="ToBoard(ImagePlacementDto, int, int, double, double)"/>).</summary>
    public static (double X, double Y) ToPixel(ImagePlacementDto placement, int pixelWidth, int pixelHeight, double bx, double by)
    {
        var (lx, ly) = Frame(placement, pixelWidth, pixelHeight).ToLocal(bx, by);
        return ((lx / placement.Scale) + (pixelWidth / 2.0), (ly / placement.Scale) + (pixelHeight / 2.0));
    }

    /// <summary>A rotated rectangle in image pixels as a board shape: centre mapped, sides scaled, rotations added.</summary>
    public static Shape ToBoard(ImagePlacementDto placement, int pixelWidth, int pixelHeight, PixelRectDto rect)
    {
        var (x, y) = ToBoard(placement, pixelWidth, pixelHeight, rect.X, rect.Y);
        return new Shape(x, y, rect.Width * placement.Scale, rect.Length * placement.Scale, NormalizeAngle(rect.Rotation + placement.Rotation));
    }

    /// <summary>An angle in [0, 360).</summary>
    public static double NormalizeAngle(double degrees) => ((degrees % 360) + 360) % 360;

    /// <summary>The <c>validation</c> errors of a placement body (contracts/api.md: scale &gt; 0, rotation 0–360).</summary>
    public static IReadOnlyDictionary<string, string[]> Validate(ImagePlacementDto placement)
    {
        var errors = new Dictionary<string, string[]>();
        if (!double.IsFinite(placement.X))
        {
            errors[XField] = [PositionMessage];
        }

        if (!double.IsFinite(placement.Y))
        {
            errors[YField] = [PositionMessage];
        }

        if (!double.IsFinite(placement.Scale) || placement.Scale <= 0)
        {
            errors[ScaleField] = [ScaleMessage];
        }

        if (!double.IsFinite(placement.Rotation) || placement.Rotation < 0 || placement.Rotation > 360)
        {
            errors[RotationField] = [RotationMessage];
        }

        return errors;
    }
}
