using System.Globalization;
using System.Text.Json;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Core;

namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>
/// What the model said (007 data-model.md <c>AssistantAnswer</c>): each field read on its own; a value of
/// the wrong kind or out of range is dropped, never guessed (FR-004).
/// </summary>
public sealed record AssistantAnswer(
    string? Place = null,
    bool MyPosition = false,
    string? Day = null,
    TimeOnly? Start = null,
    TimeOnly? End = null,
    int? DurationMinutes = null,
    bool Pmr = false,
    VehicleType? Vehicle = null)
{
    public static readonly AssistantAnswer Empty = new();
}

/// <summary>
/// Reads the assistant's output (007 contracts/assistant.md "Reading the model's answer"): the CLI wrapper
/// (<see cref="ResultText"/>, errors → <see cref="AssistantUnavailableException"/>), then the model's JSON
/// (<see cref="ParseAnswer"/>, never throws: anything unreadable is simply empty).
/// </summary>
public static class AssistantAnswerParser
{
    public const int MaxPlaceLength = 100;

    public const int MaxDurationMinutes = 7 * 24 * 60;

    private static readonly HashSet<string> Weekdays =
        ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    /// <summary>
    /// The <c>result</c> text of <c>claude -p --output-format json</c>'s wrapper (an object, or an array whose
    /// last <c>result</c> item counts). An error, another subtype or no text throws.
    /// </summary>
    public static string ResultText(string stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            throw new AssistantUnavailableException("The assistant printed nothing.");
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
                throw new AssistantUnavailableException("The assistant's output has no result.");
            }

            if (root.TryGetProperty("is_error", out var isError) && isError.ValueKind == JsonValueKind.True)
            {
                throw new AssistantUnavailableException("The assistant answered with an error.");
            }

            if (root.TryGetProperty("subtype", out var subtype) && subtype.ValueKind == JsonValueKind.String && subtype.GetString() != "success")
            {
                throw new AssistantUnavailableException("The assistant did not finish: " + subtype.GetString());
            }

            if (!root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.String)
            {
                throw new AssistantUnavailableException("The assistant's output has no result text.");
            }

            return result.GetString()!;
        }
        catch (JsonException e)
        {
            throw new AssistantUnavailableException("The assistant's output is not JSON.", e);
        }
    }

    /// <summary>The model's JSON, field by field. A ```json fence is tolerated; anything that is not an object is empty.</summary>
    public static AssistantAnswer ParseAnswer(string text)
    {
        var json = StripFence(text.Trim());
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return AssistantAnswer.Empty;
            }

            return new AssistantAnswer(
                Place: Text(root, "place"),
                MyPosition: True(root, "myPosition"),
                Day: Day(root),
                Start: Time(root, "start"),
                End: Time(root, "end"),
                DurationMinutes: Duration(root),
                Pmr: True(root, "pmr"),
                Vehicle: Vehicle(root));
        }
        catch (JsonException)
        {
            return AssistantAnswer.Empty;
        }
    }

    /// <summary>A time <c>H:mm</c> / <c>HH:mm</c>, 00:00–23:59 (<c>24:00</c> read as midnight); null otherwise.</summary>
    public static TimeOnly? ReadTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        if (text == "24:00")
        {
            return new TimeOnly(0, 0);
        }

        return TimeOnly.TryParseExact(text, ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;
    }

    private static bool True(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string? String(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? Text(JsonElement root, string name)
    {
        var text = String(root, name)?.Trim();
        return text is { Length: > 0 and <= MaxPlaceLength } ? text : null;
    }

    private static string? Day(JsonElement root)
    {
        var day = String(root, "day")?.Trim().ToLowerInvariant();
        return day switch
        {
            null => null,
            DayResolver.Today or DayResolver.Tomorrow or DayResolver.AfterTomorrow => day,
            _ when Weekdays.Contains(day) => day,
            _ when TunisTime.ParseDate(day) is not null => day,
            _ => null,
        };
    }

    private static TimeOnly? Time(JsonElement root, string name) => ReadTime(String(root, name));

    private static int? Duration(JsonElement root)
    {
        if (!root.TryGetProperty("durationMinutes", out var value) || value.ValueKind != JsonValueKind.Number
            || !value.TryGetDouble(out var number) || number != Math.Floor(number))
        {
            return null;
        }

        return number is >= 1 and <= MaxDurationMinutes ? (int)number : null;
    }

    private static VehicleType? Vehicle(JsonElement root) => String(root, "vehicle")?.Trim().ToLowerInvariant() switch
    {
        "car" => VehicleType.Car,
        "motorcycle" => VehicleType.Motorcycle,
        "van" => VehicleType.Van,
        _ => null,
    };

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
