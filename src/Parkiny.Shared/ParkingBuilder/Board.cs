namespace Parkiny.Shared.ParkingBuilder;

/// <summary>
/// The drawing board of a level (research.md B5, B6; confirmed by Med). 1 canvas unit = 1 CSS px at
/// 100 % zoom; there is no metre scale (clarification Q5).
/// </summary>
public static class Board
{
    /// <summary>Board width in canvas units.</summary>
    public const double Width = 2400;

    /// <summary>Board height in canvas units.</summary>
    public const double Height = 1400;

    /// <summary>Positions snap to this grid, in canvas units.</summary>
    public const double Snap = 10;

    /// <summary>Smallest zoom, in percent.</summary>
    public const int MinZoomPercent = 25;

    /// <summary>Largest zoom, in percent.</summary>
    public const int MaxZoomPercent = 200;

    /// <summary>
    /// Smallest short side of a space the canvas can show with its code and still select, in canvas
    /// units (auto-fill size guard, B6, D8).
    /// </summary>
    public const double MinSpaceSize = 20;
}
