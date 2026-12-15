namespace Parkiny.Api.Modules.ParkingBuilder.Detection;

/// <summary>
/// The fixed prompt of <see cref="ClaudeCliRowDetector"/> (003 contracts/detector.md "Row instruction and JSON
/// shape"). No user text is ever added to it. It starts with the <c>@image.jpg</c> reference that Claude Code
/// expands into the image (variant notools-at, chosen by Med after the spike, P-0084): the detector runs with
/// no tools, so nothing is read at run time.
/// </summary>
public static class RowInstruction
{
    /// <summary>File name of the detection copy in the detector's temp folder.</summary>
    public const string ImageFile = "image.jpg";

    public const string Text =
        """
        Answer with JSON only, no other text, in this shape:
        { "rows": [ { "x1": 0, "y1": 0, "x2": 0, "y2": 0, "depth": 0, "count": 0, "angle": 90, "side": "left" } ] }
        The image is an aerial view of a car park. Coordinates are pixels of the image, origin at the top left.
        A row is a straight run of same-size parking spaces side by side.
        (x1, y1)-(x2, y2) is the row's front edge, along the aisle. depth is how far the spaces reach from that edge.
        count counts every space in the row, including those under a car.
        angle is 90, 60, 45 or 0: the spaces' angle to the edge. side is left or right of the direction x1 -> x2.
        Only parking spaces count: no aisles, entrances or zones. If there are none, answer { "rows": [] }.
        """;

    /// <summary>The whole prompt: the image reference, then the instruction.</summary>
    public const string Prompt = "@" + ImageFile + "\n" + Text;
}
