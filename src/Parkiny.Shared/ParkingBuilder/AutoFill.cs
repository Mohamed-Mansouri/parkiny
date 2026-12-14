namespace Parkiny.Shared.ParkingBuilder;

/// <summary>Why auto-fill generated nothing (FR-012, research.md B6).</summary>
public enum AutoFillProblem
{
    None,

    /// <summary>Not a number of spaces or not an allowed angle.</summary>
    Invalid,

    /// <summary>Width:length narrower than 1:3 (spaces too narrow for their length).</summary>
    TooNarrow,

    /// <summary>Width:length wider than 1:1.5 (spaces too wide for their length).</summary>
    TooWide,

    /// <summary>A side of the spaces under 20 units: too small to show and select (D8).</summary>
    TooSmall,
}

/// <summary>
/// Result of <see cref="AutoFill.Generate"/>: the spaces, or a <see cref="Problem"/> with the counts that
/// would pass both guards for this zone and angle (<see cref="FitMin"/>–<see cref="FitMax"/>, null when
/// none does). <see cref="SuggestFewer"/> says whether those counts are below the one asked for.
/// </summary>
public sealed record AutoFillResult(
    IReadOnlyList<SpaceDto> Spaces,
    AutoFillProblem Problem = AutoFillProblem.None,
    int? FitMin = null,
    int? FitMax = null)
{
    public bool Succeeded => Problem == AutoFillProblem.None;

    public int Count { get; init; }

    public bool SuggestFewer => FitMax is { } max && max < Count;
}

/// <summary>
/// Auto-fill of a zone (US4, FR-012; research.md B6): N spaces sharing the zone evenly in one row along its
/// long side, at 90°, 60°, 45° or 0°, with codes from the zone's letter (B7). Refused, generating nothing,
/// when the spaces' width:length is outside 1:1.5–1:3 or a side is under 20 units. Pure: the client uses
/// it and the tests check it; the server only sees ordinary spaces (contracts/api.md).
/// </summary>
public static class AutoFill
{
    /// <summary>Allowed angles (spec assumption).</summary>
    public static readonly IReadOnlyList<int> Angles = LayoutValidation.Angles;

    public const int MinCount = 1;

    /// <summary>Codes are <c>&lt;letter&gt;&lt;2 digits&gt;</c>, A01…A99 (B7): at most 99 spaces per zone.</summary>
    public const int MaxCount = 99;

    /// <summary>Width:length bounds of a space (clarification Q5).</summary>
    public const double MinRatio = 1.5;
    public const double MaxRatio = 3;

    /// <summary>Shortest side a space may have: 20 units, the smallest the canvas can show and select (D8).</summary>
    public const double MinSide = Board.MinSpaceSize;

    /// <summary>
    /// Generates <paramref name="count"/> spaces in <paramref name="zone"/> at <paramref name="angle"/>, with
    /// the first free codes <c>&lt;letter&gt;&lt;2 digits&gt;</c> not in <paramref name="usedCodes"/>.
    /// </summary>
    public static AutoFillResult Generate(ZoneDto zone, int count, int angle, IEnumerable<string> usedCodes)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (count is < MinCount or > MaxCount || !Angles.Contains(angle) || zone.Width <= 0 || zone.Length <= 0)
        {
            return new AutoFillResult([], AutoFillProblem.Invalid) { Count = count };
        }

        var problem = Check(zone, count, angle);
        if (problem != AutoFillProblem.None)
        {
            var fitting = Enumerable.Range(MinCount, MaxCount).Where(n => Check(zone, n, angle) == AutoFillProblem.None).ToList();
            return new AutoFillResult([], problem, fitting.Count > 0 ? fitting.Min() : null, fitting.Count > 0 ? fitting.Max() : null)
            {
                Count = count,
            };
        }

        var row = Row.Of(zone, count, angle);
        var shape = new Shape(zone.X, zone.Y, zone.Width, zone.Length, zone.Rotation);
        var codes = Codes(zone.Letter ?? "", count, usedCodes);
        var spaces = new List<SpaceDto>(count);
        for (var i = 0; i < count; i++)
        {
            var along = (i - ((count - 1) / 2.0)) * row.Pitch;
            var (x, y) = row.AlongWidth ? shape.ToBoard(along, 0) : shape.ToBoard(0, along);
            spaces.Add(new SpaceDto(
                Guid.NewGuid(), zone.Id, codes[i], SpaceType.Standard, false, x, y, row.Width, row.Length, Normalize(zone.Rotation + row.Turn)));
        }

        return new AutoFillResult(spaces) { Count = count };
    }

    /// <summary>The guard that refuses <paramref name="count"/> spaces, or <see cref="AutoFillProblem.None"/>.</summary>
    private static AutoFillProblem Check(ZoneDto zone, int count, int angle)
    {
        var row = Row.Of(zone, count, angle);
        var problem = CheckRatio(row.Width, row.Length);
        if (problem != AutoFillProblem.None)
        {
            return problem;
        }

        return Math.Min(row.Width, row.Length) < MinSide ? AutoFillProblem.TooSmall : AutoFillProblem.None;
    }

    /// <summary>
    /// The width:length guard alone (1:1.5–1:3), which doesn't depend on the unit: also used for detected rows
    /// in image pixels (003 <see cref="RowExpansion"/>). Not positive sides are <see cref="AutoFillProblem.TooSmall"/>.
    /// </summary>
    public static AutoFillProblem CheckRatio(double width, double length)
    {
        if (!(width > 0) || !(length > 0))
        {
            return AutoFillProblem.TooSmall;
        }

        var ratio = length / width;
        if (ratio > MaxRatio + 1e-9)
        {
            return AutoFillProblem.TooNarrow;
        }

        return ratio < MinRatio - 1e-9 ? AutoFillProblem.TooWide : AutoFillProblem.None;
    }

    /// <summary>The first <paramref name="count"/> free codes of a letter (A01, A02…), skipping used ones.</summary>
    private static List<string> Codes(string letter, int count, IEnumerable<string> usedCodes)
    {
        var used = usedCodes.Select(LayoutValidation.NormalizeCode).ToHashSet(StringComparer.Ordinal);
        var codes = new List<string>(count);
        for (var n = 1; codes.Count < count; n++)
        {
            var code = $"{letter}{n:00}";
            if (used.Add(code))
            {
                codes.Add(code);
            }
        }

        return codes;
    }

    private static double Normalize(double degrees) => ((degrees % 360) + 360) % 360;

    /// <summary>
    /// The row's geometry (B6). L is the zone's long side, D its short side; spaces are <see cref="Pitch"/>
    /// apart along L.
    /// - 90°: <c>w = L/N</c>, <c>l = D</c>.
    /// - θ = 60° or 45°: rectangles tilted by 90° − θ, <c>w = p·sin θ</c>, <c>l = (D − w·cos θ) / sin θ</c>
    ///   so they fill the zone's depth; the pitch <c>p = (L − D·cot θ) / (N − 1 − cos 2θ)</c> keeps the end
    ///   spaces' corners inside the zone too (<c>p = L/N</c> when that divisor is 0: one space at 45°).
    /// - 0° (parallel): <c>l = L/N</c> along the row, <c>w = D</c>.
    /// <see cref="Turn"/> is the spaces' rotation relative to the zone's.
    /// </summary>
    private readonly record struct Row(double Pitch, double Width, double Length, double Turn, bool AlongWidth)
    {
        public static Row Of(ZoneDto zone, int count, int angle)
        {
            var alongWidth = zone.Width >= zone.Length;
            var (longSide, depth) = alongWidth ? (zone.Width, zone.Length) : (zone.Length, zone.Width);
            var baseTurn = alongWidth ? 0 : 90; // the spaces' own y axis points across the row
            var row = RowOf(longSide, depth, count, angle);
            return new Row(row.Pitch, row.Width, row.Length, baseTurn + row.Turn, alongWidth);
        }
    }

    /// <summary>
    /// One row's geometry along its own x axis (see <see cref="Row"/>): <paramref name="longSide"/> along the
    /// row, <paramref name="depth"/> across it. <c>Turn</c> is the spaces' rotation relative to the row's
    /// axis. Shared by auto-fill and 003's detected rows (<see cref="RowExpansion"/>).
    /// </summary>
    public static (double Pitch, double Width, double Length, double Turn) RowOf(double longSide, double depth, int count, int angle)
    {
        switch (angle)
        {
            case 90:
                return (longSide / count, longSide / count, depth, 0);
            case 0:
                return (longSide / count, depth, longSide / count, 90);
            default:
                var theta = angle * Math.PI / 180;
                var (sin, cos) = Math.SinCos(theta);
                var divisor = count - 1 - Math.Cos(2 * theta);
                var pitch = divisor > 1e-9 ? (longSide - (depth * cos / sin)) / divisor : longSide / count;
                var width = pitch * sin;
                var length = (depth - (width * cos)) / sin;
                return (pitch, width, length, 90 - angle);
        }
    }
}
