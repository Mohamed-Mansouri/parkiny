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
}
