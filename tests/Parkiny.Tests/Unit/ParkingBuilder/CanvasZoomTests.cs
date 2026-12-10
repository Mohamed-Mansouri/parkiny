extern alias client;

using client::Parkiny.Client.Modules.ParkingBuilder.Canvas;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// Zoom of the builder canvas (research.md B5): "Ajuster" / "Fit" shows the whole 2400 × 1400 board in
/// the panel, within 25–200 %; −/+ and the wheel go through the steps from any zoom.
/// </summary>
public sealed class CanvasZoomTests
{
    [Fact]
    public void Fit_shows_the_whole_board_in_the_canvas_panel_at_1536_x_730()
    {
        // At 1536 × 730 the canvas panel between the 220 px tools and the 300 px details is about
        // 980 × 580 px: the board fits at 40 %, above the 25 % minimum.
        var zoom = CanvasZoom.Fit(982, 580);

        Assert.Equal(40, zoom);
        Assert.True(Board.Width * zoom / 100.0 <= 982 - CanvasZoom.FitMargin);
        Assert.True(Board.Height * zoom / 100.0 <= 580 - CanvasZoom.FitMargin);
    }

    [Theory]
    [InlineData(2404, 1404, 100)] // exactly the board at 100 %
    [InlineData(2404, 2000, 100)] // the width limits it
    [InlineData(5000, 704, 50)]   // the height limits it
    [InlineData(9000, 9000, 200)] // never above 200 %
    [InlineData(430, 500, 25)]    // a tablet panel: never under 25 %, the board then scrolls
    [InlineData(0, 0, 25)]        // not laid out yet
    public void Fit_takes_the_smaller_ratio_kept_within_25_and_200(double width, double height, int expected) =>
        Assert.Equal(expected, CanvasZoom.Fit(width, height));

    [Theory]
    [InlineData(40, 1, 50)]
    [InlineData(40, -1, 25)]
    [InlineData(50, 1, 75)]
    [InlineData(50, -1, 25)]
    [InlineData(200, 1, 200)]
    [InlineData(25, -1, 25)]
    [InlineData(110, 1, 125)]
    [InlineData(110, -1, 100)]
    public void Steps_go_to_the_next_step_from_any_zoom(int zoom, int direction, int expected) =>
        Assert.Equal(expected, CanvasZoom.Step(zoom, direction));

    // ---- Wheel and touchpad -----------------------------------------------------------------------------

    [Theory]
    [InlineData(12, 0, 12)]   // pixels (touchpads, Chrome / Edge mouse wheels)
    [InlineData(3, 1, 48)]    // lines (Firefox mouse wheel)
    [InlineData(1, 2, 580)]   // pages
    public void Wheel_deltas_are_turned_into_pixels(double delta, long mode, double expected) =>
        Assert.Equal(expected, CanvasZoom.WheelPixels(delta, mode, 580));

    [Fact]
    public void The_wheel_and_pinch_zoom_and_shift_or_a_sideways_swipe_pans_sideways()
    {
        Assert.Null(CanvasZoom.WheelPan(0, 100, shift: false, ctrl: false));    // mouse wheel: zoom
        Assert.Null(CanvasZoom.WheelPan(3, -40, shift: false, ctrl: false));    // vertical two-finger scroll: zoom too
        Assert.Null(CanvasZoom.WheelPan(0, -4, shift: false, ctrl: true));      // pinch: zoom
        Assert.Null(CanvasZoom.WheelPan(0, 100, shift: true, ctrl: true));      // Ctrl wins
        Assert.Equal(100.0, CanvasZoom.WheelPan(0, 100, shift: true, ctrl: false));   // Shift + wheel (deltaY): right
        Assert.Equal(-100.0, CanvasZoom.WheelPan(-100, 0, shift: true, ctrl: false)); // Shift + wheel (deltaX): left
        Assert.Equal(25.0, CanvasZoom.WheelPan(25, 0, shift: false, ctrl: false));    // sideways swipe or tilt: pan
    }

    [Fact]
    public void The_wheel_and_pinch_zoom_smoothly_in_and_out_within_25_and_200()
    {
        var pinchedOut = CanvasZoom.WheelZoom(40, -4);  // a small pinch step zooms in a little
        Assert.InRange(pinchedOut, 40.5, 41.5);
        var pinchedIn = CanvasZoom.WheelZoom(40, 4);
        Assert.InRange(pinchedIn, 38.5, 39.5);

        // A mouse notch (~100 px) is capped: about a third, not a jump to the limits.
        Assert.InRange(CanvasZoom.WheelZoom(100, -100), 130, 140);
        Assert.InRange(CanvasZoom.WheelZoom(100, 100), 70, 77);

        Assert.Equal(200, CanvasZoom.WheelZoom(190, -100));
        Assert.Equal(25, CanvasZoom.WheelZoom(26, 100));

        // Many small pinch steps add up when the exact zoom is kept between events.
        var zoom = 40.0;
        for (var i = 0; i < 20; i++)
        {
            zoom = CanvasZoom.WheelZoom(zoom, -2);
        }

        Assert.InRange(zoom, 47, 50);
    }

    [Theory]
    [InlineData(0, 0, 300, 200, 40, 982)]        // board narrower than the panel: centred
    [InlineData(500, 120, 640, 310, 100, 982)]   // board wider than the panel, scrolled
    [InlineData(1200, 900, 20, 450, 200, 982)]
    public void Zooming_keeps_the_board_point_under_the_pointer(
        double scrollLeft, double scrollTop, double pointerX, double pointerY, int zoom, double panelWidth)
    {
        var (cx, cy) = CanvasZoom.CanvasPoint(scrollLeft, scrollTop, pointerX, pointerY, zoom, panelWidth);

        foreach (var next in new[] { 25, 33, 75, 125, 200 })
        {
            var (left, top) = CanvasZoom.ScrollToKeep(cx, cy, pointerX, pointerY, next, panelWidth);
            var (x, y) = CanvasZoom.CanvasPoint(left, top, pointerX, pointerY, next, panelWidth);
            Assert.Equal(cx, x, 6);
            Assert.Equal(cy, y, 6);
        }
    }

    [Fact]
    public void The_board_point_under_the_pointer_accounts_for_the_centring_and_the_scroll()
    {
        // At 40 % the 960 px wide board is centred in a 982 px panel: it starts 11 px in.
        Assert.Equal(11, CanvasZoom.BoardLeft(982, 40));
        Assert.Equal((0.0, 0.0), CanvasZoom.CanvasPoint(0, 0, 11, 0, 40, 982));
        Assert.Equal((1200.0, 700.0), CanvasZoom.CanvasPoint(0, 0, 491, 280, 40, 982));

        // At 100 % it is wider than the panel: no centring, the scroll counts.
        Assert.Equal(0, CanvasZoom.BoardLeft(982, 100));
        Assert.Equal((800.0, 450.0), CanvasZoom.CanvasPoint(500, 300, 300, 150, 100, 982));

        // Zooming in from 40 % to 100 % around the board's centre scrolls to keep it under the pointer.
        Assert.Equal((709.0, 420.0), CanvasZoom.ScrollToKeep(1200, 700, 491, 280, 100, 982));
    }
}
