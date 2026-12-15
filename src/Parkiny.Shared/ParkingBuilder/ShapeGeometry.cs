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

    /// <summary>The rectangle's area.</summary>
    public double Area => Math.Abs(Width * Length);

    /// <summary>
    /// The area both rectangles cover (003 FR-013, research.md R5): one is clipped by the other
    /// (Sutherland–Hodgman, both are convex), then the shoelace formula. Touching edges give 0.
    /// </summary>
    public double OverlapArea(Shape other)
    {
        var (aMinX, aMinY, aMaxX, aMaxY) = Bounds();
        var (bMinX, bMinY, bMaxX, bMaxY) = other.Bounds();
        if (aMinX >= bMaxX || bMinX >= aMaxX || aMinY >= bMaxY || bMinY >= aMaxY)
        {
            return 0; // far apart, or only touching
        }

        var polygon = new List<(double X, double Y)>(Corners());
        var clip = other.Corners(); // clockwise on screen (y down): inside is to the right of each edge
        for (var i = 0; i < clip.Count && polygon.Count > 0; i++)
        {
            var (a, b) = (clip[i], clip[(i + 1) % clip.Count]);
            var input = polygon;
            polygon = new List<(double X, double Y)>(input.Count + 2);
            for (var j = 0; j < input.Count; j++)
            {
                var (p, q) = (input[j], input[(j + 1) % input.Count]);
                var (pIn, qIn) = (Side(a, b, p) >= 0, Side(a, b, q) >= 0);
                if (pIn)
                {
                    polygon.Add(p);
                }

                if (pIn != qIn)
                {
                    polygon.Add(Cross(a, b, p, q));
                }
            }
        }

        double twice = 0;
        for (var i = 0; i < polygon.Count; i++)
        {
            var (p, q) = (polygon[i], polygon[(i + 1) % polygon.Count]);
            twice += (p.X * q.Y) - (q.X * p.Y);
        }

        return Math.Abs(twice) / 2;
    }

    /// <summary>Positive when p is to the right of a → b on screen (y down), i.e. inside a clockwise polygon.</summary>
    private static double Side((double X, double Y) a, (double X, double Y) b, (double X, double Y) p) =>
        ((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X));

    /// <summary>Where segment p → q crosses the line a → b.</summary>
    private static (double X, double Y) Cross((double X, double Y) a, (double X, double Y) b, (double X, double Y) p, (double X, double Y) q)
    {
        var sp = Side(a, b, p);
        var sq = Side(a, b, q);
        var t = sp / (sp - sq);
        return (p.X + ((q.X - p.X) * t), p.Y + ((q.Y - p.Y) * t));
    }

    /// <summary>True when a point is on the board.</summary>
    public static bool IsOnBoard(double x, double y) =>
        double.IsFinite(x) && double.IsFinite(y) && x >= 0 && y >= 0 && x <= Board.Width && y <= Board.Height;

    private const double Tolerance = 0.01;
}
