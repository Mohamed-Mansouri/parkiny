using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Client.Modules.ParkingBuilder.Canvas;

/// <summary>
/// Zoom of the builder canvas, in percent (research.md B5): the wheel and −/+ go through
/// <see cref="Steps"/>; "Ajuster" / "Fit" (and the builder's opening zoom) shows the whole board in the
/// canvas panel, which may give a value between two steps. Always within 25–200 %.
/// </summary>
public static class CanvasZoom
{
    /// <summary>Zoom steps of the wheel and the footer buttons.</summary>
    public static readonly IReadOnlyList<int> Steps = [25, 50, 75, 100, 125, 150, 200];

    /// <summary>Room kept free around the board when fitting, in CSS px, so no scrollbar appears.</summary>
    public const double FitMargin = 4;

    /// <summary>
    /// The largest whole percent at which the 2400 × 1400 board fits in a panel of
    /// <paramref name="width"/> × <paramref name="height"/> CSS px, kept within 25–200 %. On a panel too
    /// small even at 25 % (tablet widths) the board stays at 25 % and scrolls.
    /// </summary>
    public static int Fit(double width, double height)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= FitMargin || height <= FitMargin)
        {
            return Board.MinZoomPercent;
        }

        var scale = Math.Min((width - FitMargin) / Board.Width, (height - FitMargin) / Board.Height);
        return Clamp((int)Math.Floor(scale * 100));
    }

    /// <summary>The next step up (<paramref name="direction"/> &gt; 0) or down from any zoom, e.g. 40 → 50 or 25.</summary>
    public static int Step(int zoom, int direction)
    {
        int? next = direction > 0
            ? Steps.Where(s => s > zoom).Select(s => (int?)s).FirstOrDefault()
            : Steps.Where(s => s < zoom).Select(s => (int?)s).LastOrDefault();
        return Clamp(next ?? zoom);
    }

    public static int Clamp(int zoom) => Math.Clamp(zoom, Board.MinZoomPercent, Board.MaxZoomPercent);
}
