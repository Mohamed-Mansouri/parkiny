namespace Parkiny.Shared.ParkingBuilder;

/// <summary>Which side of the direction P1 → P2 a detected row's spaces lie on (image axes, y down).</summary>
public enum RowSide
{
    Left,
    Right,
}

/// <summary>
/// A row of parking spaces as the vision model reports it (003 data-model.md "Row", contracts/detector.md):
/// the row's front edge P1 → P2 along the aisle, the spaces' <see cref="Depth"/> from that edge, how many
/// spaces, their angle to the edge (90, 60, 45 or 0) and the side they lie on. Pixels of the detection copy.
/// </summary>
public sealed record DetectedRow(double X1, double Y1, double X2, double Y2, double Depth, int Count, int Angle, RowSide Side);

/// <summary>
/// Turns a detected row into rotated rectangles with the builder's auto-fill row geometry (003 research.md
/// R1 option C, data-model.md "Row"): the row is treated like a zone whose long side is the front edge and
/// whose depth is <see cref="DetectedRow.Depth"/>. A row that fails auto-fill's width:length guard
/// (1:1.5–1:3) or has P1 = P2 gives nothing. The 20-unit minimum is a board size, so the client checks it
/// after placement (<see cref="SuggestionFilter"/>).
/// </summary>
public static class RowExpansion
{
    public static IReadOnlyList<Shape> Expand(DetectedRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var (dx, dy) = (row.X2 - row.X1, row.Y2 - row.Y1);
        var longSide = Math.Sqrt((dx * dx) + (dy * dy));
        if (!(longSide > 0) || !(row.Depth > 0) || row.Count is < AutoFill.MinCount or > AutoFill.MaxCount
            || !AutoFill.Angles.Contains(row.Angle))
        {
            return [];
        }

        var geometry = AutoFill.RowOf(longSide, row.Depth, row.Count, row.Angle);
        if (AutoFill.CheckRatio(geometry.Width, geometry.Length) != AutoFillProblem.None)
        {
            return [];
        }

        // The row as a zone: its own x axis runs along the edge, its own y axis points to the spaces' side
        // (rotation r maps the local y axis to (-sin r, cos r): the right of P1 → P2 when y points down).
        var rotation = (Math.Atan2(dy, dx) * 180 / Math.PI) + (row.Side == RowSide.Left ? 180 : 0);
        var (sin, cos) = Math.SinCos(rotation * Math.PI / 180);
        var (cx, cy) = (((row.X1 + row.X2) / 2) - (sin * row.Depth / 2), ((row.Y1 + row.Y2) / 2) + (cos * row.Depth / 2));
        var zone = new Shape(cx, cy, longSide, row.Depth, Normalize(rotation));

        var spaces = new List<Shape>(row.Count);
        for (var i = 0; i < row.Count; i++)
        {
            var along = (i - ((row.Count - 1) / 2.0)) * geometry.Pitch;
            var (x, y) = zone.ToBoard(along, 0);
            spaces.Add(new Shape(x, y, geometry.Width, geometry.Length, Normalize(zone.Rotation + geometry.Turn)));
        }

        return spaces;
    }

    private static double Normalize(double degrees) => ((degrees % 360) + 360) % 360;
}
