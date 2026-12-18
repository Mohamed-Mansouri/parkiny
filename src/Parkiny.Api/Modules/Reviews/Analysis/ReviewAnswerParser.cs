using System.Text.Json;
using System.Text.RegularExpressions;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>A validated tag of the model's answer: the review's position <c>1..N</c>, not its id.</summary>
public sealed record ParsedTag(int N, ReviewSentiment Sentiment, int ThemeBits);

/// <summary>A validated flag: the review's position, the code and the two reasons.</summary>
public sealed record ParsedFlag(int N, ReviewFlagCode Code, string ReasonFr, string ReasonEn);

/// <summary>A whole validated answer.</summary>
public sealed record ParsedAnalysis(
    IReadOnlyList<ParsedTag> Tags,
    string SummaryFr,
    string SummaryEn,
    IReadOnlyList<ReviewSuggestionDto> Suggestions,
    IReadOnlyList<ParsedFlag> Flags);

/// <summary>
/// Reads the model's answer strictly (009 contracts/review-ai.md "What is read", R4, D6). The whole answer is rejected
/// (<c>null</c>) when anything is wrong: the service then answers with the rules. The answer is data: it is only ever read
/// through these rules and never obeyed.
/// </summary>
public static partial class ReviewAnswerParser
{
    private static readonly string[] RootFields = ["reviews", "summaryFr", "summaryEn", "suggestions", "flags"];
    private static readonly string[] TagFields = ["n", "sentiment", "themes"];
    private static readonly string[] SuggestionFields = ["fr", "en"];
    private static readonly string[] FlagFields = ["n", "code", "reasonFr", "reasonEn"];

    public static ParsedAnalysis? Parse(string? answer, int count)
    {
        if (string.IsNullOrWhiteSpace(answer) || count < 1)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(StripFence(answer.Trim()));
            return ReadRoot(doc.RootElement, count);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ParsedAnalysis? ReadRoot(JsonElement root, int count)
    {
        if (!HasExactly(root, RootFields))
        {
            return null;
        }

        var tags = ReadTags(root.GetProperty("reviews"), count);
        var summaryFr = Summary(root.GetProperty("summaryFr"));
        var summaryEn = Summary(root.GetProperty("summaryEn"));
        var suggestions = ReadSuggestions(root.GetProperty("suggestions"));
        var flags = ReadFlags(root.GetProperty("flags"), count);
        return tags is null || summaryFr is null || summaryEn is null || suggestions is null || flags is null
            ? null
            : new ParsedAnalysis(tags, summaryFr, summaryEn, suggestions, flags);
    }

    private static IReadOnlyList<ParsedTag>? ReadTags(JsonElement items, int count)
    {
        if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() != count)
        {
            return null;
        }

        var seen = new HashSet<int>();
        var result = new List<ParsedTag>(count);
        foreach (var item in items.EnumerateArray())
        {
            if (!HasExactly(item, TagFields)
                || !Position(item.GetProperty("n"), count, out var n)
                || !seen.Add(n)
                || !ReviewAnalysisRules.TryParseSentiment(Plain(item.GetProperty("sentiment")), out var sentiment)
                || ReadThemes(item.GetProperty("themes")) is not { } bits)
            {
                return null;
            }

            result.Add(new ParsedTag(n, sentiment, bits));
        }

        return result;
    }

    /// <summary>1–3 distinct known themes; <c>other</c> only alone. Null when wrong.</summary>
    private static int? ReadThemes(JsonElement themes)
    {
        if (themes.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var length = themes.GetArrayLength();
        if (length is < 1 or > ReviewAnalysisRules.MaxThemesPerReview)
        {
            return null;
        }

        var bits = 0;
        foreach (var item in themes.EnumerateArray())
        {
            if (!ReviewAnalysisRules.TryParseTheme(Plain(item), out var theme) || (bits & (int)theme) != 0)
            {
                return null;
            }

            bits |= (int)theme;
        }

        return (bits & (int)ReviewTheme.Other) != 0 && length > 1 ? null : bits;
    }

    private static IReadOnlyList<ReviewSuggestionDto>? ReadSuggestions(JsonElement items)
    {
        if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() is < 2 or > ReviewAnalysisRules.MaxSuggestions)
        {
            return null;
        }

        var result = new List<ReviewSuggestionDto>();
        foreach (var item in items.EnumerateArray())
        {
            if (!HasExactly(item, SuggestionFields)
                || Bounded(item.GetProperty("fr"), ReviewAnalysisRules.MaxSuggestion) is not { } fr
                || Bounded(item.GetProperty("en"), ReviewAnalysisRules.MaxSuggestion) is not { } en)
            {
                return null;
            }

            result.Add(new ReviewSuggestionDto(fr, en));
        }

        return result;
    }

    private static IReadOnlyList<ParsedFlag>? ReadFlags(JsonElement items, int count)
    {
        if (items.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var seen = new HashSet<int>();
        var result = new List<ParsedFlag>();
        foreach (var item in items.EnumerateArray())
        {
            if (!HasExactly(item, FlagFields)
                || !Position(item.GetProperty("n"), count, out var n)
                || !seen.Add(n)
                || !ReviewAnalysisRules.TryParseFlag(Plain(item.GetProperty("code")), out var code)
                || Bounded(item.GetProperty("reasonFr"), ReviewAnalysisRules.MaxFlagReason) is not { } fr
                || Bounded(item.GetProperty("reasonEn"), ReviewAnalysisRules.MaxFlagReason) is not { } en)
            {
                return null;
            }

            result.Add(new ParsedFlag(n, code, fr, en));
        }

        return result;
    }

    /// <summary>3 or 4 sentences (D6: a sentence ends with <c>.</c>, <c>!</c> or <c>?</c> followed by a space or the end), at most 600 characters.</summary>
    private static string? Summary(JsonElement value)
    {
        var text = Bounded(value, ReviewAnalysisRules.MaxSummary);
        return text is not null && SentenceEnd().Count(text) is 3 or 4 ? text : null;
    }

    [GeneratedRegex(@"[.!?]+(?=\s|$)")]
    private static partial Regex SentenceEnd();

    /// <summary>The trimmed plain text: not empty, within <paramref name="max"/> characters, no control character.</summary>
    private static string? Bounded(JsonElement value, int max)
    {
        var text = Plain(value)?.Trim();
        return string.IsNullOrEmpty(text) || text.Length > max ? null : text;
    }

    private static string? Plain(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString();
        return text is null || text.Any(char.IsControl) ? null : text;
    }

    private static bool Position(JsonElement value, int count, out int n)
    {
        n = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out n) && n >= 1 && n <= count;
    }

    /// <summary>An object with exactly these properties, each once.</summary>
    private static bool HasExactly(JsonElement element, string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!names.Contains(property.Name) || !found.Add(property.Name))
            {
                return false;
            }
        }

        return found.Count == names.Length;
    }

    /// <summary>A single surrounding markdown code fence is tolerated (as in 008).</summary>
    private static string StripFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal) || !text.EndsWith("```", StringComparison.Ordinal) || text.Length < 6)
        {
            return text;
        }

        var inner = text[3..^3];
        var firstBreak = inner.IndexOf('\n', StringComparison.Ordinal);
        if (firstBreak >= 0 && inner[..firstBreak].Trim().All(char.IsLetter))
        {
            inner = inner[(firstBreak + 1)..];
        }

        return inner.Trim();
    }
}
