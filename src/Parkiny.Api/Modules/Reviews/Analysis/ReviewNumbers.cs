using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>
/// The numbers of an analysis, always computed by the server from the validated tags (009 D2), for the AI and the rules alike:
/// the model returns no count at all.
/// </summary>
public static class ReviewNumbers
{
    public const int TopThemes = 5;

    /// <summary>Whole percentages by the largest-remainder method; they add up to 100 (ties: positive, neutral, negative).</summary>
    public static ReviewSharesDto Shares(IReadOnlyList<ReviewTagResult> tags)
    {
        if (tags.Count == 0)
        {
            return new ReviewSharesDto(0, 0, 0);
        }

        // Order of ties: positive, neutral, negative.
        int[] counts =
        [
            tags.Count(t => t.Sentiment == ReviewSentiment.Positive),
            tags.Count(t => t.Sentiment == ReviewSentiment.Neutral),
            tags.Count(t => t.Sentiment == ReviewSentiment.Negative),
        ];
        var n = tags.Count;
        var floors = counts.Select(c => c * 100 / n).ToArray();
        var remainders = counts.Select(c => c * 100 % n).ToArray();
        var left = 100 - floors.Sum();
        foreach (var i in Enumerable.Range(0, 3).OrderByDescending(i => remainders[i]).ThenBy(i => i).Take(left))
        {
            floors[i]++;
        }

        return new ReviewSharesDto(floors[0], floors[1], floors[2]);
    }

    /// <summary>The top themes: count of reviews, most frequent sentiment (a tie gives neutral), by count then fixed order, at most 5.</summary>
    public static IReadOnlyList<ReviewThemeDto> Themes(IReadOnlyList<ReviewTagResult> tags)
    {
        var result = new List<(ReviewTheme Theme, int Count, ReviewSentiment Sentiment)>();
        foreach (var theme in ReviewAnalysisRules.Themes)
        {
            var carrying = tags.Where(t => (t.ThemeBits & (int)theme) != 0).ToList();
            if (carrying.Count == 0)
            {
                continue;
            }

            result.Add((theme, carrying.Count, MostFrequent(carrying)));
        }

        // OrderByDescending is stable: equal counts keep the fixed theme order.
        return result
            .OrderByDescending(r => r.Count)
            .Take(TopThemes)
            .Select(r => new ReviewThemeDto(
                ReviewAnalysisRules.ThemeCode(r.Theme), r.Count, ReviewAnalysisRules.SentimentCode(r.Sentiment)))
            .ToList();
    }

    private static ReviewSentiment MostFrequent(IReadOnlyList<ReviewTagResult> tags)
    {
        var groups = tags.GroupBy(t => t.Sentiment).Select(g => (Sentiment: g.Key, Count: g.Count())).OrderByDescending(g => g.Count).ToList();
        return groups.Count > 1 && groups[0].Count == groups[1].Count ? ReviewSentiment.Neutral : groups[0].Sentiment;
    }
}
