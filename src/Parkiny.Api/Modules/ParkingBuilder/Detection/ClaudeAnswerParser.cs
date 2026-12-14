using System.Text.Json;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Detection;

/// <summary>
/// Reads what <c>claude -p --output-format json</c> prints (003 contracts/detector.md "Reading the answer"):
/// the CLI's wrapper <c>{"type":"result","is_error":false,"result":"…"}</c>, then the model's rows JSON in
/// <c>result</c>, strictly. Anything that isn't exactly that throws <see cref="DetectionUnavailableException"/>,
/// never a partial guess. An empty <c>rows</c> list is a valid "none found".
/// </summary>
public static class ClaudeAnswerParser
{
    private static readonly HashSet<int> Angles = [.. AutoFill.Angles];

    /// <summary>The rows of a CLI answer for an image of <paramref name="width"/> × <paramref name="height"/> pixels.</summary>
    public static IReadOnlyList<DetectedRow> Parse(string stdout, int width, int height) =>
        ParseRows(ResultText(stdout), width, height);

    /// <summary>The <c>result</c> text of the CLI wrapper (an object, or an array whose last result item is used).</summary>
    public static string ResultText(string stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            throw new DetectionUnavailableException("The detector printed nothing.");
        }

        try
        {
            using var doc = JsonDocument.Parse(stdout);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
            {
                root = root.EnumerateArray().LastOrDefault(e =>
                    e.ValueKind == JsonValueKind.Object && e.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() == "result");
            }

            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new DetectionUnavailableException("The detector's answer has no result.");
            }

            if (root.TryGetProperty("is_error", out var isError) && isError.ValueKind == JsonValueKind.True)
            {
                throw new DetectionUnavailableException("The detector answered with an error.");
            }

            if (root.TryGetProperty("subtype", out var subtype) && subtype.ValueKind == JsonValueKind.String && subtype.GetString() != "success")
            {
                throw new DetectionUnavailableException("The detector did not finish: " + subtype.GetString());
            }

            if (!root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.String)
            {
                throw new DetectionUnavailableException("The detector's answer has no result text.");
            }

            return result.GetString()!;
        }
        catch (JsonException e)
        {
            throw new DetectionUnavailableException("The detector's output is not JSON.", e);
        }
    }

    /// <summary>The model's rows JSON, checked strictly. A ```json fence around it is tolerated, nothing else.</summary>
    public static IReadOnlyList<DetectedRow> ParseRows(string text, int width, int height)
    {
        var json = StripFence(text.Trim());
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array)
            {
                throw new DetectionUnavailableException("The answer has no rows list.");
            }

            var list = new List<DetectedRow>(rows.GetArrayLength());
            foreach (var row in rows.EnumerateArray())
            {
                list.Add(ReadRow(row, width, height));
            }

            return list;
        }
        catch (JsonException e)
        {
            throw new DetectionUnavailableException("The answer is not JSON.", e);
        }
        catch (InvalidOperationException e)
        {
            throw new DetectionUnavailableException("The answer has a value of the wrong kind.", e);
        }
    }

    private static DetectedRow ReadRow(JsonElement row, int width, int height)
    {
        if (row.ValueKind != JsonValueKind.Object)
        {
            throw new DetectionUnavailableException("A row is not an object.");
        }

        var x1 = Coordinate(row, "x1", width);
        var y1 = Coordinate(row, "y1", height);
        var x2 = Coordinate(row, "x2", width);
        var y2 = Coordinate(row, "y2", height);
        var depth = Number(row, "depth");
        if (!(depth > 0))
        {
            throw new DetectionUnavailableException("A row's depth must be greater than 0.");
        }

        var count = Integer(row, "count");
        if (count is < AutoFill.MinCount or > AutoFill.MaxCount)
        {
            throw new DetectionUnavailableException("A row's count must be 1–99.");
        }

        var angle = Integer(row, "angle");
        if (!Angles.Contains(angle))
        {
            throw new DetectionUnavailableException("A row's angle must be 90, 60, 45 or 0.");
        }

        var side = Property(row, "side");
        var rowSide = side.ValueKind == JsonValueKind.String ? side.GetString() switch
        {
            "left" => RowSide.Left,
            "right" => RowSide.Right,
            _ => (RowSide?)null,
        } : null;

        return rowSide is { } s
            ? new DetectedRow(x1, y1, x2, y2, depth, count, angle, s)
            : throw new DetectionUnavailableException("A row's side must be left or right.");
    }

    private static JsonElement Property(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) ? value : throw new DetectionUnavailableException($"A row has no {name}.");

    private static double Number(JsonElement row, string name)
    {
        var value = Property(row, name);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number) || !double.IsFinite(number))
        {
            throw new DetectionUnavailableException($"A row's {name} is not a number.");
        }

        return number;
    }

    private static int Integer(JsonElement row, string name)
    {
        var number = Number(row, name);
        return number == Math.Floor(number) && number is >= int.MinValue and <= int.MaxValue
            ? (int)number
            : throw new DetectionUnavailableException($"A row's {name} is not a whole number.");
    }

    private static double Coordinate(JsonElement row, string name, int size)
    {
        var number = Number(row, name);
        return number >= 0 && number <= size ? number : throw new DetectionUnavailableException($"A row's {name} is outside the image.");
    }

    private static string StripFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal) || !text.EndsWith("```", StringComparison.Ordinal) || text.Length < 6)
        {
            return text;
        }

        var firstLine = text.IndexOf('\n', StringComparison.Ordinal);
        return firstLine < 0 ? text : text[(firstLine + 1)..^3].Trim();
    }
}
