namespace Parkiny.Shared.Feedback;

/// <summary>A review's overall tone (009 data-model.md: <c>ReviewTags.Sentiment</c>, tinyint 0/1/2).</summary>
public enum ReviewSentiment : byte
{
    Negative = 0,
    Neutral = 1,
    Positive = 2,
}

/// <summary>
/// The fixed themes. The value is the bit stored in <c>ReviewTags.Themes</c> (smallint bit set); the wire code is the
/// lowercase English name (see <see cref="ReviewAnalysisRules.ThemeCode"/>).
/// </summary>
public enum ReviewTheme : short
{
    Cleanliness = 1,
    Safety = 2,
    Price = 4,
    Access = 8,
    Lighting = 16,
    Availability = 32,
    Staff = 64,
    Other = 128,
}

/// <summary>Where an analysis comes from (<c>ReviewAnalyses.Source</c>, tinyint).</summary>
public enum AnalysisSource : byte
{
    /// <summary>« Analyse automatique (sans IA) ».</summary>
    Rules = 0,

    Ai = 1,
}

/// <summary>The kind of problem the AI saw in a review (<c>ReviewTags.FlagCode</c>, tinyint).</summary>
public enum ReviewFlagCode : byte
{
    Abusive = 0,
    Insulting = 1,
    Spam = 2,
}

/// <summary>
/// M4's AI-analysis limits and codes (009 spec, data-model.md, contracts/review-ai.md). The wire codes are lowercase
/// English; the client shows its own text for each.
/// </summary>
public static class ReviewAnalysisRules
{
    /// <summary>Commented reviews needed before an analysis can run.</summary>
    public const int MinimumReviews = 5;

    /// <summary>Newest commented reviews sent to the analysis.</summary>
    public const int MaxReviews = 50;

    /// <summary>One review text, cut after this many characters (same as a review comment).</summary>
    public const int MaxText = FeedbackRules.MaxComment;

    public const int MaxSummary = 600;

    public const int MaxSuggestion = 200;

    public const int MaxFlagReason = 120;

    public const int MaxSuggestions = 3;

    /// <summary>A review gets 1–3 themes.</summary>
    public const int MaxThemesPerReview = 3;

    // ---- aiNote codes: why an analysis is automatic -----------------------------------------------------------

    public const string AiOff = "ai_off";
    public const string AiBusy = "ai_busy";
    public const string AiFailed = "ai_failed";
    public const string AiTimeout = "ai_timeout";

    public static readonly IReadOnlyList<string> AiNotes = [AiOff, AiBusy, AiFailed, AiTimeout];

    // ---- problem codes -----------------------------------------------------------------------------------------

    public const string AnalysisRunning = "analysis_running";
    public const string NotEnoughReviews = "not_enough_reviews";

    /// <summary>The themes in their display order (data-model.md).</summary>
    public static readonly IReadOnlyList<ReviewTheme> Themes =
    [
        ReviewTheme.Cleanliness, ReviewTheme.Safety, ReviewTheme.Price, ReviewTheme.Access,
        ReviewTheme.Lighting, ReviewTheme.Availability, ReviewTheme.Staff, ReviewTheme.Other,
    ];

    /// <summary>The bit set holding every theme (255); <c>CK_ReviewTags_Themes</c> allows 1..255.</summary>
    public const short AllThemesMask = 255;

    public static string ThemeCode(ReviewTheme theme) => theme switch
    {
        ReviewTheme.Cleanliness => "cleanliness",
        ReviewTheme.Safety => "safety",
        ReviewTheme.Price => "price",
        ReviewTheme.Access => "access",
        ReviewTheme.Lighting => "lighting",
        ReviewTheme.Availability => "availability",
        ReviewTheme.Staff => "staff",
        ReviewTheme.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(theme)),
    };

    public static bool TryParseTheme(string? code, out ReviewTheme theme)
    {
        foreach (var t in Themes)
        {
            if (string.Equals(ThemeCode(t), code?.Trim(), StringComparison.Ordinal))
            {
                theme = t;
                return true;
            }
        }

        theme = default;
        return false;
    }

    public static string SentimentCode(ReviewSentiment sentiment) => sentiment switch
    {
        ReviewSentiment.Negative => "negative",
        ReviewSentiment.Neutral => "neutral",
        ReviewSentiment.Positive => "positive",
        _ => throw new ArgumentOutOfRangeException(nameof(sentiment)),
    };

    public static bool TryParseSentiment(string? code, out ReviewSentiment sentiment)
    {
        switch (code?.Trim())
        {
            case "negative": sentiment = ReviewSentiment.Negative; return true;
            case "neutral": sentiment = ReviewSentiment.Neutral; return true;
            case "positive": sentiment = ReviewSentiment.Positive; return true;
            default: sentiment = default; return false;
        }
    }

    public static string FlagCodeText(ReviewFlagCode code) => code switch
    {
        ReviewFlagCode.Abusive => "abusive",
        ReviewFlagCode.Insulting => "insulting",
        ReviewFlagCode.Spam => "spam",
        _ => throw new ArgumentOutOfRangeException(nameof(code)),
    };

    public static bool TryParseFlag(string? code, out ReviewFlagCode flag)
    {
        switch (code?.Trim())
        {
            case "abusive": flag = ReviewFlagCode.Abusive; return true;
            case "insulting": flag = ReviewFlagCode.Insulting; return true;
            case "spam": flag = ReviewFlagCode.Spam; return true;
            default: flag = default; return false;
        }
    }

    public static string SourceCode(AnalysisSource source) => source == AnalysisSource.Ai ? "ai" : "rules";

    /// <summary>True for a bit set of 1 to <see cref="MaxThemesPerReview"/> known themes.</summary>
    public static bool IsValidThemeSet(int bits)
    {
        if (bits is < 1 or > AllThemesMask)
        {
            return false;
        }

        return int.PopCount(bits) <= MaxThemesPerReview;
    }

    /// <summary>The themes of a bit set, in display order.</summary>
    public static IReadOnlyList<ReviewTheme> ThemesOf(int bits) => Themes.Where(t => (bits & (int)t) != 0).ToList();

    public static int ToBits(IEnumerable<ReviewTheme> themes) => themes.Aggregate(0, (acc, t) => acc | (int)t);
}
