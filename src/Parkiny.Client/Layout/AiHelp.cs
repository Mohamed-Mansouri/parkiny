using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;

namespace Parkiny.Client.Layout;

/// <summary>
/// P-0204: the explanations behind the "?" button of every AI feature. Each one is a fixed HTML fragment written by us,
/// one file per feature and language in <c>Help/Ai/&lt;feature&gt;.&lt;fr|en&gt;.html</c>, embedded in the client assembly
/// (works in Blazor WebAssembly with no request, and in the tests). Never user input: it is the only content shown as markup.
/// </summary>
public static class AiHelp
{
    public const string BuilderDetect = "builder-detect";
    public const string SearchAssistant = "search-assistant";
    public const string PriceSuggestion = "price-suggestion";
    public const string ReviewAnalysis = "review-analysis";
    public const string ReviewFlags = "review-flags";

    /// <summary>Every AI feature that has a "?" and its explanation (a test checks that each has a file in both languages).</summary>
    public static readonly IReadOnlyList<string> Features = [BuilderDetect, SearchAssistant, PriceSuggestion, ReviewAnalysis, ReviewFlags];

    public static readonly IReadOnlyList<string> Languages = ["fr", "en"];

    private static readonly ConcurrentDictionary<string, string> Cache = new();

    /// <summary>The page language for the explanation: "en" for English cultures, "fr" otherwise.</summary>
    public static string LanguageOf(CultureInfo culture) => culture.TwoLetterISOLanguageName == "en" ? "en" : "fr";

    /// <summary>The HTML fragment of a feature in a language ("fr" or "en"), cached; empty when the file does not exist.</summary>
    public static string Template(string feature, string language) =>
        Cache.GetOrAdd(feature + "." + language, _ => Read(feature, language));

    public static string Template(string feature, CultureInfo culture) => Template(feature, LanguageOf(culture));

    private static string Read(string feature, string language)
    {
        var assembly = typeof(AiHelp).Assembly;
        var suffix = $".Help.Ai.{feature}.{language}.html";
        var name = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(suffix, StringComparison.Ordinal));
        if (name is null)
        {
            return string.Empty;
        }

        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
