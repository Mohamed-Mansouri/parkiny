using System.Globalization;
using System.Text;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>What the analysis says about one review: a sentiment and 1–3 themes (a bit set of <see cref="ReviewTheme"/>).</summary>
public sealed record ReviewTagResult(ReviewSentiment Sentiment, int ThemeBits);

/// <summary>
/// The automatic analysis, « Analyse automatique (sans IA) » (009 R6): the stars give the sentiment, keywords in French and
/// English give the themes. It never produces a summary, a suggestion or a flag.
/// </summary>
public static class RuleBasedAnalyzer
{
    private static readonly IReadOnlyList<(ReviewTheme Theme, string[] Keywords)> Lists =
        ReviewAnalysisRules.Themes.Where(t => t != ReviewTheme.Other).Select(t => (t, ReviewKeywords.Of(t).ToArray())).ToList();

    public static ReviewTagResult Tag(int stars, string? text)
    {
        var sentiment = stars <= 2 ? ReviewSentiment.Negative : stars == 3 ? ReviewSentiment.Neutral : ReviewSentiment.Positive;
        return new ReviewTagResult(sentiment, ThemesOf(text));
    }

    /// <summary>The theme bit set of a text: at most 3 themes, most keyword hits first then the fixed order, <c>other</c> when none.</summary>
    public static int ThemesOf(string? text)
    {
        var words = Words(text);
        var hits = new List<(ReviewTheme Theme, int Hits, int Order)>();
        var order = 0;
        foreach (var (theme, keywords) in Lists)
        {
            var count = words.Count(w => keywords.Any(k => Matches(k, w)));
            if (count > 0)
            {
                hits.Add((theme, count, order));
            }

            order++;
        }

        if (hits.Count == 0)
        {
            return (int)ReviewTheme.Other;
        }

        return ReviewAnalysisRules.ToBits(
            hits.OrderByDescending(h => h.Hits).ThenBy(h => h.Order).Take(ReviewAnalysisRules.MaxThemesPerReview).Select(h => h.Theme));
    }

    private static bool Matches(string keyword, string word) =>
        word == keyword || (keyword.Length >= ReviewKeywords.PrefixLength && word.StartsWith(keyword, StringComparison.Ordinal));

    /// <summary>Lower-cased, accent-free words made of letters and digits.</summary>
    public static IReadOnlyList<string> Words(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var folded = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            folded.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return folded.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}
