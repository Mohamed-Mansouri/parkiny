using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Parkiny.Shared.Feedback;

namespace Parkiny.Api.Modules.Reviews.Analysis;

/// <summary>
/// The prompt of the AI analysis (009 contracts/review-ai.md): the fixed text of <c>review-prompt.txt</c> (embedded) and the
/// reviews between <c>&lt;&lt;&lt;REVIEWS</c> and <c>REVIEWS&gt;&gt;&gt;</c> as <c>[n] stars=s text</c>. Each text is cleaned
/// first: it is untrusted. Nothing else goes in: no id, date, name, parking, address or reply.
/// </summary>
public static partial class ReviewPromptBuilder
{
    public const string ResourceName = "Parkiny.Api.Modules.Reviews.Analysis.review-prompt.txt";

    private static readonly Lazy<string> TemplateText = new(ReadTemplate);

    public static string Template => TemplateText.Value;

    /// <summary>The prompt for the (at most 50) first reviews; positions are 1..N in this order.</summary>
    public static string Build(IReadOnlyList<CorpusReview> reviews)
    {
        var lines = reviews
            .Take(ReviewAnalysisRules.MaxReviews)
            .Select((r, i) => string.Create(CultureInfo.InvariantCulture, $"[{i + 1}] stars={Math.Clamp(r.Stars, 1, 5)} {Sanitise(r.Comment)}"));
        return Template.Replace("{reviews}", string.Join('\n', lines), StringComparison.Ordinal);
    }

    /// <summary>One line of untrusted text: no control character, no line break, at most 500 characters, no run of three delimiters.</summary>
    public static string Sanitise(string? text)
    {
        var cleaned = new StringBuilder(text?.Length ?? 0);
        foreach (var c in text ?? "")
        {
            if (c is '\r' or '\n' or '\t')
            {
                cleaned.Append(' ');
            }
            else if (!char.IsControl(c))
            {
                cleaned.Append(c);
            }
        }

        var line = cleaned.ToString().Trim();
        if (line.Length > ReviewAnalysisRules.MaxText)
        {
            var cut = ReviewAnalysisRules.MaxText;
            if (char.IsHighSurrogate(line[cut - 1]))
            {
                cut--;
            }

            line = line[..cut].TrimEnd();
        }

        // « <<< » and « >>> » can not stay together: a text can neither open nor close the block.
        return Delimiters().Replace(line, "$1 ");
    }

    [GeneratedRegex("([<>])(?=\\1\\1)")]
    private static partial Regex Delimiters();

    private static string ReadTemplate()
    {
        using var stream = typeof(ReviewPromptBuilder).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd() + "\n";
    }
}
