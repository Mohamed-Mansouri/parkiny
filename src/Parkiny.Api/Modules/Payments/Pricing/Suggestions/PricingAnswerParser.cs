using System.Globalization;
using System.Text.Json;
using Parkiny.Shared.ParkingBuilder;
using Parkiny.Shared.Payments;

namespace Parkiny.Api.Modules.Payments.Pricing.Suggestions;

/// <summary>One validated AI result for one type, already inside the limits.</summary>
public sealed record ParsedSuggestion(
    SpaceType Type,
    int SuggestedMillimes,
    PriceLimit Limited,
    PriceConfidence Confidence,
    string ReasonFr,
    string ReasonEn);

/// <summary>
/// Reads the model's answer strictly (008 contracts/pricing-ai.md "What is read"). The answer is rejected as a
/// whole (<c>null</c>) when anything is wrong; otherwise each rate goes through <see cref="PriceLimits"/>.
/// </summary>
public static class PricingAnswerParser
{
    public static IReadOnlyList<ParsedSuggestion>? Parse(string? answer, IReadOnlyList<PricingTypeInput> expected)
    {
        if (string.IsNullOrWhiteSpace(answer) || expected.Count == 0)
        {
            return null;
        }

        var json = StripFence(answer.Trim());
        try
        {
            using var doc = JsonDocument.Parse(json);
            return ReadRoot(doc.RootElement, expected);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IReadOnlyList<ParsedSuggestion>? ReadRoot(JsonElement root, IReadOnlyList<PricingTypeInput> expected)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("suggestions", out var items)
            || items.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var result = new List<ParsedSuggestion>();
        foreach (var item in items.EnumerateArray())
        {
            var parsed = ReadItem(item, expected);
            if (parsed is null || result.Any(r => r.Type == parsed.Type))
            {
                return null;
            }

            result.Add(parsed);
        }

        return expected.All(e => result.Any(r => r.Type == e.Type)) && result.Count == expected.Count
            ? expected.Select(e => result.Single(r => r.Type == e.Type)).ToList()
            : null;
    }

    private static ParsedSuggestion? ReadItem(JsonElement item, IReadOnlyList<PricingTypeInput> expected)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var typeName = Text(item, "type")?.Trim();
        var known = expected.FirstOrDefault(e => string.Equals(e.Type.ToString(), typeName, StringComparison.OrdinalIgnoreCase));
        if (known is null)
        {
            return null;
        }

        if (!item.TryGetProperty("rateTnd", out var rate) || rate.ValueKind != JsonValueKind.Number
            || !decimal.TryParse(rate.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture, out var tnd)
            || tnd <= 0)
        {
            return null;
        }

        var millimes = tnd * 1000m;
        if (millimes != decimal.Truncate(millimes) // more than 3 decimals
            || millimes > (decimal)known.RateMillimes * PricingRules.RejectRatio
            || millimes * PricingRules.RejectRatio < known.RateMillimes)
        {
            return null;
        }

        var confidence = Text(item, "confidence")?.Trim().ToLowerInvariant() switch
        {
            "low" => (PriceConfidence?)PriceConfidence.Low,
            "medium" => PriceConfidence.Medium,
            "high" => PriceConfidence.High,
            _ => null,
        };
        var fr = Reason(item, "reasonFr");
        var en = Reason(item, "reasonEn");
        if (confidence is null || fr is null || en is null)
        {
            return null;
        }

        var limited = PriceLimits.Apply(known.RateMillimes, (int)millimes);
        return new ParsedSuggestion(known.Type, limited.Millimes, limited.Limited, confidence.Value, fr, en);
    }

    private static string? Reason(JsonElement item, string name)
    {
        var text = Text(item, name)?.Trim();
        return string.IsNullOrEmpty(text) || text.Length > PricingRules.MaxReasonLength ? null : text;
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>One surrounding code fence (<c>```json … ```</c>) is tolerated; anything else around the object is not.</summary>
    private static string StripFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal) || !text.EndsWith("```", StringComparison.Ordinal) || text.Length < 6)
        {
            return text;
        }

        var inner = text[3..^3];
        var newline = inner.IndexOf('\n');
        var firstLine = newline < 0 ? inner : inner[..newline];
        if (newline < 0 || !(firstLine.Trim().Length == 0 || firstLine.Trim().Equals("json", StringComparison.OrdinalIgnoreCase)))
        {
            return text;
        }

        return inner[(newline + 1)..].Trim();
    }
}
