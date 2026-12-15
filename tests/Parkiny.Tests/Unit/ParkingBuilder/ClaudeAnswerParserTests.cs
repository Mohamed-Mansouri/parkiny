using System.Text.Json;
using Parkiny.Api.Modules.ParkingBuilder.Detection;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// <see cref="ClaudeAnswerParser"/> (003 T031; contracts/detector.md "Reading the answer"): the CLI's JSON
/// wrapper, then the rows JSON, strictly. Anything else is <see cref="DetectionUnavailableException"/>, never
/// a partial guess. The wrapper fixtures are in <c>Fixtures/claude</c> (see its README).
/// </summary>
public sealed class ClaudeAnswerParserTests
{
    private const int Width = 1600;
    private const int Height = 900;

    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Unit", "ParkingBuilder", "Fixtures", "claude", name));

    /// <summary>A success wrapper around <paramref name="result"/>, as the CLI prints it.</summary>
    private static string Wrap(string result) =>
        JsonSerializer.Serialize(new { type = "result", subtype = "success", is_error = false, result });

    private const string GoodRow = """{ "x1": 10, "y1": 20, "x2": 610, "y2": 20, "depth": 200, "count": 6, "angle": 90, "side": "right" }""";

    [Fact]
    public void The_rows_fixture_gives_its_rows()
    {
        var rows = ClaudeAnswerParser.Parse(Fixture("rows.json"), Width, Height);

        Assert.Equal(
            [
                new DetectedRow(120, 300, 720, 300, 200, 6, 90, RowSide.Right),
                new DetectedRow(120, 280, 720, 280, 200, 6, 90, RowSide.Left),
            ],
            rows);
    }

    // The real answer from the T001 spike round 2 (claude 2.1.340, variant notools-at) on
    // eval/1-tunis-city-geant.jpg, 955 × 575 pixels: copied unchanged (P-0085).
    private const int SpikeWidth = 955;
    private const int SpikeHeight = 575;

    [Fact]
    public void The_real_spike_answer_gives_its_28_rows()
    {
        var rows = ClaudeAnswerParser.Parse(Fixture("spike-rows.json"), SpikeWidth, SpikeHeight);

        Assert.Equal(28, rows.Count);
        Assert.Equal(new DetectedRow(130, 50, 130, 352, 35, 14, 90, RowSide.Left), rows[0]);
        Assert.Equal(new DetectedRow(875, 315, 875, 526, 35, 10, 90, RowSide.Right), rows[^1]);
        Assert.Equal(294, rows.Sum(r => r.Count));
        // Double rows: each left row is followed by its right partner, 70 px further along x.
        for (var i = 0; i < rows.Count; i += 2)
        {
            Assert.Equal(RowSide.Left, rows[i].Side);
            Assert.Equal(RowSide.Right, rows[i + 1].Side);
            Assert.Equal(70, rows[i + 1].X1 - rows[i].X1);
        }
    }

    [Fact]
    public void Every_real_spike_row_expands_to_its_spaces_inside_the_image()
    {
        var rows = ClaudeAnswerParser.Parse(Fixture("spike-rows.json"), SpikeWidth, SpikeHeight);

        foreach (var row in rows)
        {
            var spaces = RowExpansion.Expand(row);
            Assert.Equal(row.Count, spaces.Count);
            Assert.All(spaces, s =>
            {
                Assert.InRange(s.X, 0, SpikeWidth);
                Assert.InRange(s.Y, 0, SpikeHeight);
            });
        }
    }

    [Fact]
    public void The_real_spike_answer_is_unavailable_on_a_smaller_copy() =>
        // x2 = 875 is outside a 800-pixel-wide copy: the whole answer is refused, never cut.
        Assert.Throws<DetectionUnavailableException>(() => ClaudeAnswerParser.Parse(Fixture("spike-rows.json"), 800, SpikeHeight));

    [Fact]
    public void The_no_rows_fixture_is_none_found() =>
        Assert.Empty(ClaudeAnswerParser.Parse(Fixture("norows.json"), Width, Height));

    [Fact]
    public void The_error_fixture_is_unavailable() =>
        Assert.Throws<DetectionUnavailableException>(() => ClaudeAnswerParser.Parse(Fixture("error.json"), Width, Height));

    [Fact]
    public void A_plain_rows_answer_without_a_fence_is_read() =>
        Assert.Single(ClaudeAnswerParser.Parse(Wrap($$"""{ "rows": [ {{GoodRow}} ] }"""), Width, Height));

    [Fact]
    public void An_array_wrapper_uses_its_last_result_item()
    {
        var stdout = $$"""[ { "type": "system" }, { "type": "result", "is_error": false, "result": {{JsonSerializer.Serialize($$"""{ "rows": [ {{GoodRow}} ] }""")}} } ]""";

        Assert.Single(ClaudeAnswerParser.Parse(stdout, Width, Height));
    }

    [Theory]
    [InlineData("")] // nothing printed
    [InlineData("not json")] // the wrapper isn't JSON
    [InlineData("""{ "type": "result", "is_error": false }""")] // no result text
    [InlineData("""{ "type": "result", "subtype": "error_max_turns", "is_error": false, "result": "{ \"rows\": [] }" }""")] // ran out of turns
    public void A_wrapper_that_cant_be_read_is_unavailable(string stdout) =>
        Assert.Throws<DetectionUnavailableException>(() => ClaudeAnswerParser.Parse(stdout, Width, Height));

    public static TheoryData<string> BadAnswers => new()
    {
        "I can see six spaces.", // not JSON
        $$"""Here are the rows: { "rows": [ {{GoodRow}} ] }""", // text around the JSON
        """{ "spaces": [] }""", // no rows list
        """{ "rows": [ { "x1": 10, "y1": 20, "x2": 610, "y2": 20, "depth": 200, "count": 6, "angle": 90 } ] }""", // a missing field
        """{ "rows": [ { "x1": NaN, "y1": 20, "x2": 610, "y2": 20, "depth": 200, "count": 6, "angle": 90, "side": "right" } ] }""", // NaN
        """{ "rows": [ { "x1": 10, "y1": 20, "x2": 1601, "y2": 20, "depth": 200, "count": 6, "angle": 90, "side": "right" } ] }""", // outside the image
        """{ "rows": [ { "x1": -1, "y1": 20, "x2": 610, "y2": 20, "depth": 200, "count": 6, "angle": 90, "side": "right" } ] }""", // outside the image
        """{ "rows": [ { "x1": 10, "y1": 20, "x2": 610, "y2": 20, "depth": 0, "count": 6, "angle": 90, "side": "right" } ] }""", // depth 0
        """{ "rows": [ { "x1": 10, "y1": 20, "x2": 610, "y2": 20, "depth": 200, "count": 0, "angle": 90, "side": "right" } ] }""", // count 0
        """{ "rows": [ { "x1": 10, "y1": 20, "x2": 610, "y2": 20, "depth": 200, "count": 100, "angle": 90, "side": "right" } ] }""", // count 100
        """{ "rows": [ { "x1": 10, "y1": 20, "x2": 610, "y2": 20, "depth": 200, "count": 2.5, "angle": 90, "side": "right" } ] }""", // not whole
        """{ "rows": [ { "x1": 10, "y1": 20, "x2": 610, "y2": 20, "depth": 200, "count": 6, "angle": 30, "side": "right" } ] }""", // angle 30
        """{ "rows": [ { "x1": 10, "y1": 20, "x2": 610, "y2": 20, "depth": 200, "count": 6, "angle": 90, "side": "up" } ] }""", // side up
        """{ "rows": [ { "x1": "10", "y1": 20, "x2": 610, "y2": 20, "depth": 200, "count": 6, "angle": 90, "side": "right" } ] }""", // a string number
        """{ "rows": [ 42 ] }""", // a row that isn't an object
    };

    [Theory]
    [MemberData(nameof(BadAnswers))]
    public void An_answer_that_breaks_a_rule_is_unavailable_never_a_partial_guess(string answer) =>
        Assert.Throws<DetectionUnavailableException>(() => ClaudeAnswerParser.Parse(Wrap(answer), Width, Height));

    [Fact]
    public void The_edges_of_the_image_and_the_count_limits_are_accepted()
    {
        var answer = """
            { "rows": [
              { "x1": 0, "y1": 0, "x2": 1600, "y2": 900, "depth": 0.5, "count": 1, "angle": 0, "side": "left" },
              { "x1": 0, "y1": 0, "x2": 1600, "y2": 900, "depth": 10, "count": 99, "angle": 45, "side": "right" },
              { "x1": 0, "y1": 0, "x2": 1600, "y2": 900, "depth": 10, "count": 2, "angle": 60, "side": "right" }
            ] }
            """;

        Assert.Equal(3, ClaudeAnswerParser.Parse(Wrap(answer), Width, Height).Count);
    }
}
