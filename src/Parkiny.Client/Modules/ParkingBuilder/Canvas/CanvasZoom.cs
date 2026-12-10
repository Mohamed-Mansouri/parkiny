using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Client.Modules.ParkingBuilder.Canvas;

/// <summary>
/// Zoom and wheel navigation of the builder canvas, in percent (research.md B5): − / + go through
/// <see cref="Steps"/>; "Ajuster" / "Fit" (and the builder's opening zoom) shows the whole board in the
/// canvas panel; the wheel and a touchpad pinch zoom smoothly around the pointer; Shift + wheel pans
/// sideways. Always within 25–200 %.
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

    // ---- Wheel and touchpad (B5: the map convention, Med presents with a mouse) ----------------------
    // The mouse wheel zooms around the pointer, like the app's Leaflet map; so does a touchpad pinch, which
    // browsers report as Ctrl + wheel. Shift + wheel, and a wheel event that only moves sideways (a
    // touchpad's horizontal swipe, a tilting wheel), pan sideways. Browsers can't tell a touchpad's vertical
    // two-finger scroll from a mouse wheel, so it zooms too.

    /// <summary>Zoom change per wheel pixel: zoom × e^(−deltaY × rate).</summary>
    public const double WheelZoomRate = 0.005;

    /// <summary>Largest wheel step counted for one zoom event, so a mouse notch (~100 px) zooms by about a third.
    /// (Leaflet doubles per notch on a map; a third keeps the canvas readable between notches.)</summary>
    public const double MaxWheelZoomStep = 60;

    /// <summary>Pixels of one wheel "line" (Firefox reports mouse wheels in lines).</summary>
    public const double LinePixels = 16;

    /// <summary>A wheel delta in CSS px, whatever its <c>deltaMode</c> (0 pixels, 1 lines, 2 pages).</summary>
    public static double WheelPixels(double delta, long deltaMode, double pageSize) => deltaMode switch
    {
        1 => delta * LinePixels,
        2 => delta * pageSize,
        _ => delta,
    };

    /// <summary>
    /// What a wheel event does: null = zoom around the pointer (by <c>deltaY</c>); otherwise the sideways
    /// scroll in CSS px. Ctrl (pinch) always zooms; Shift pans sideways by whichever delta moved (browsers
    /// give Shift + wheel as <c>deltaX</c> or <c>deltaY</c>); an event that only moves sideways pans.
    /// </summary>
    public static double? WheelPan(double deltaX, double deltaY, bool shift, bool ctrl)
    {
        if (ctrl)
        {
            return null;
        }

        if (shift)
        {
            return deltaX != 0 ? deltaX : deltaY;
        }

        return deltaY == 0 && deltaX != 0 ? deltaX : null;
    }

    /// <summary>
    /// The exact (unrounded) zoom after a Ctrl + wheel event: smooth for small touchpad pinch steps,
    /// within 25–200 %. A negative delta (pinch out, wheel up) zooms in.
    /// </summary>
    public static double WheelZoom(double zoom, double deltaY)
    {
        var step = Math.Clamp(deltaY, -MaxWheelZoomStep, MaxWheelZoomStep);
        return Math.Clamp(zoom * Math.Exp(-step * WheelZoomRate), Board.MinZoomPercent, Board.MaxZoomPercent);
    }

    /// <summary>Left offset of the board in the panel: it is centred when narrower than the panel.</summary>
    public static double BoardLeft(double panelWidth, int zoom) => Math.Max(0, (panelWidth - (Board.Width * zoom / 100.0)) / 2);

    /// <summary>The board point (canvas units) under a pointer at (<paramref name="pointerX"/>, <paramref name="pointerY"/>) in the panel.</summary>
    public static (double X, double Y) CanvasPoint(
        double scrollLeft, double scrollTop, double pointerX, double pointerY, int zoom, double panelWidth)
    {
        var scale = zoom / 100.0;
        return ((scrollLeft + pointerX - BoardLeft(panelWidth, zoom)) / scale, (scrollTop + pointerY) / scale);
    }

    /// <summary>
    /// The panel scroll that keeps a board point under the same pointer position at a new zoom (zoom
    /// around the pointer). The browser clamps it to the scrollable range.
    /// </summary>
    public static (double Left, double Top) ScrollToKeep(
        double canvasX, double canvasY, double pointerX, double pointerY, int zoom, double panelWidth)
    {
        var scale = zoom / 100.0;
        return (BoardLeft(panelWidth, zoom) + (canvasX * scale) - pointerX, (canvasY * scale) - pointerY);
    }
}
