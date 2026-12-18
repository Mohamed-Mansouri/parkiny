using System.Globalization;

namespace Parkiny.Shared.Feedback;

/// <summary>
/// M4's limits and small rules, shared by the server and the forms (006 spec FR-003–FR-005, FR-010, FR-014;
/// research R3, R4). Every length is checked after trimming.
/// </summary>
public static class FeedbackRules
{
    public const int MinStars = 1;
    public const int MaxStars = 5;

    /// <summary>A review's comment (optional) and the Owner's reply.</summary>
    public const int MaxComment = 500;

    public const int MaxReply = 500;

    public const int MinDescription = 10;
    public const int MaxDescription = 1000;

    /// <summary>A complaint message, 1–1000.</summary>
    public const int MaxMessage = 1000;

    /// <summary>The reason for hiding a review, 5–300.</summary>
    public const int MinReason = 5;

    public const int MaxReason = 300;

    /// <summary>Every list is paged by 20.</summary>
    public const int PageSize = 20;

    /// <summary>The longest comment list <c>IReviewTexts</c> may return, and its default.</summary>
    public const int MaxTexts = 200;

    public const int DefaultTexts = 50;

    public static bool StarsInRange(int stars) => stars is >= MinStars and <= MaxStars;

    /// <summary>Trims; a blank comment is stored as none (FR-003).</summary>
    public static string? NormalizeComment(string? comment)
    {
        var trimmed = comment?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>The length of the trimmed text (null counts as 0).</summary>
    public static int TrimmedLength(string? text) => text?.Trim().Length ?? 0;

    /// <summary>
    /// « Sami Ben Ali » → « Sami B. »: the first word, then the first letter of the <b>last</b> word with a period;
    /// one word is returned as is; blank gives an empty name (the page shows <c>Reviews_Anonymous</c>).
    /// </summary>
    public static string ReviewerName(string? displayName)
    {
        var words = (displayName ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
        {
            return "";
        }

        if (words.Length == 1)
        {
            return words[0];
        }

        var initial = new StringInfo(words[^1]).SubstringByTextElements(0, 1).ToUpper(CultureInfo.InvariantCulture);
        return $"{words[0]} {initial}.";
    }

    /// <summary>The mean to one decimal, half up (3.25 → 3.3), as the page and M2 show it.</summary>
    public static double RoundAverage(double average) => Math.Round(average, 1, MidpointRounding.AwayFromZero);

    /// <summary>The average of a sum and a count to one decimal, half up; exact in integers so 3.25 never drifts.</summary>
    public static double RoundAverage(long starsSum, int count)
    {
        // tenths = round-half-up(sum * 10 / count), computed with integers.
        var tenths = ((starsSum * 20) + count) / (2L * count);
        return tenths / 10.0;
    }
}
