namespace Parkiny.Shared.ParkingBuilder;

/// <summary>
/// A rotatable rectangle in canvas units (data-model.md: <c>X</c>, <c>Y</c> are the centre, <c>Rotation</c>
/// is in degrees, clockwise). <see cref="Width"/> runs along the shape's own x axis and
/// <see cref="Length"/> along its own y axis: an unrotated space is <c>Width</c> wide and <c>Length</c>
/// deep, and a one-way aisle's arrow points along <c>Length</c> (research.md B13).
/// </summary>
public readonly record struct Shape(double X, double Y, double Width, double Length, double Rotation)
{
    /// <summary>The four corners on the board, clockwise from the shape's own top-left.</summary>
    public IReadOnlyList<(double X, double Y)> Corners()
    {
        var w = Width / 2;
        var l = Length / 2;
        return [ToBoard(-w, -l), ToBoard(w, -l), ToBoard(w, l), ToBoard(-w, l)];
    }

    /// <summary>A point given in the shape's own axes (origin at its centre) as a board point.</summary>
    public (double X, double Y) ToBoard(double localX, double localY)
    {
        var (sin, cos) = Math.SinCos(Rotation * Math.PI / 180);
        return (X + (localX * cos) - (localY * sin), Y + (localX * sin) + (localY * cos));
    }

    /// <summary>A board point in the shape's own axes (origin at its centre).</summary>
    public (double X, double Y) ToLocal(double boardX, double boardY)
    {
        var (sin, cos) = Math.SinCos(Rotation * Math.PI / 180);
        var dx = boardX - X;
        var dy = boardY - Y;
        return ((dx * cos) + (dy * sin), (-dx * sin) + (dy * cos));
    }

    /// <summary>True when the board point is on the shape.</summary>
    public bool Contains(double boardX, double boardY)
    {
        var (x, y) = ToLocal(boardX, boardY);
        return Math.Abs(x) <= Width / 2 && Math.Abs(y) <= Length / 2;
    }

    /// <summary>Smallest and largest board coordinates of the corners.</summary>
    public (double MinX, double MinY, double MaxX, double MaxY) Bounds()
    {
        var corners = Corners();
        return (corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y));
    }

    /// <summary>True when every corner is on the board (rounding of a few thousandths of a unit allowed).</summary>
    public bool IsInsideBoard()
    {
        if (!double.IsFinite(X) || !double.IsFinite(Y) || !double.IsFinite(Width) || !double.IsFinite(Length) || !double.IsFinite(Rotation))
        {
            return false;
        }

        var (minX, minY, maxX, maxY) = Bounds();
        return minX >= -Tolerance && minY >= -Tolerance && maxX <= Board.Width + Tolerance && maxY <= Board.Height + Tolerance;
    }

    /// <summary>True when a point is on the board.</summary>
    public static bool IsOnBoard(double x, double y) =>
        double.IsFinite(x) && double.IsFinite(y) && x >= 0 && y >= 0 && x <= Board.Width && y <= Board.Height;

    private const double Tolerance = 0.01;
}
