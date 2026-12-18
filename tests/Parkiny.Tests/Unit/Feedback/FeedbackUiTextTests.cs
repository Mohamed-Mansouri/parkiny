extern alias client;

using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using client::Parkiny.Client.Resources;
using Parkiny.Shared.Core;
using Parkiny.Shared.Feedback;

namespace Parkiny.Tests.Unit.Feedback;

/// <summary>
/// 006 resource parity (T044): the keys the reviews and complaints pages build at run time
/// (<c>L[$"Claims_Status_{status}"]</c>, <c>L[$"Feedback_Error_{code}"]</c>…) can't be found by <c>UiTextTests</c>' search for literal
/// keys, so each is checked here in French and in English. Every <c>Reviews_*</c>, <c>Claims_*</c>, <c>Moderation_*</c>, <c>Owner_*</c>
/// and <c>Feedback_*</c> key exists in both files, and the 006 razor files hold no hard-coded text.
/// </summary>
public sealed class FeedbackUiTextTests
{
    private static readonly ResourceManager Texts = new(typeof(UiText));

    private static readonly string[] Prefixes = ["Reviews_", "Claims_", "Moderation_", "Owner_", "Feedback_", "Nav_MyReviews", "Nav_MyComplaints", "Nav_OwnerFeedback", "Nav_AdminComplaints", "Nav_Moderation", "ReviewAi_"];

    public static TheoryData<string> RunTimeKeys()
    {
        var keys = new List<string>();
        keys.AddRange(Enum.GetNames<ComplaintCategory>().Select(n => $"Claims_Cat_{n}"));
        keys.AddRange(Enum.GetNames<ComplaintStatus>().Select(n => $"Claims_Status_{n}"));
        keys.AddRange(Enum.GetNames<AuthorRole>().Select(n => $"Claims_Role_{n}"));
        keys.AddRange(Enum.GetNames<ComplaintPaymentState>().Select(n => $"Claims_Payment_{n}"));
        keys.AddRange(Enum.GetNames<ModerationAction>().Select(n => $"Moderation_Action_{n}"));
        keys.AddRange(FeedbackProblemTypes.All.Select(code => $"Feedback_Error_{code}"));
        keys.Add($"Feedback_Error_{FeedbackProblemTypes.ReasonLength}");
        keys.Add("Feedback_Error_rate_limited");

        // 009: keys built at run time by the analysis panel, the chips, the filters and the Administrator's flags.
        keys.AddRange(ReviewAnalysisRules.Themes.Select(t => $"ReviewAi_Theme_{Cap(ReviewAnalysisRules.ThemeCode(t))}"));
        keys.AddRange(Enum.GetValues<ReviewSentiment>().Select(s => $"ReviewAi_Sentiment_{Cap(ReviewAnalysisRules.SentimentCode(s))}"));
        keys.AddRange(Enum.GetValues<ReviewFlagCode>().Select(f => $"ReviewAi_Flag_{Cap(ReviewAnalysisRules.FlagCodeText(f))}"));
        keys.AddRange(ReviewAnalysisRules.AiNotes.Select(n => "ReviewAi_Note" + string.Concat(n.Split('_').Select(Cap))));
        keys.Add($"Feedback_Error_{ReviewAnalysisRules.AnalysisRunning}");
        keys.Add($"Feedback_Error_{ReviewAnalysisRules.NotEnoughReviews}");
        return new TheoryData<string>(keys.Distinct());
    }

    [Theory]
    [MemberData(nameof(RunTimeKeys))]
    public void A_run_time_key_has_a_text_in_both_languages(string key)
    {
        Assert.False(string.IsNullOrWhiteSpace(Texts.GetString(key, CultureInfo.GetCultureInfo("fr"))), $"fr: {key}");
        Assert.False(string.IsNullOrWhiteSpace(Texts.GetString(key, CultureInfo.GetCultureInfo("en"))), $"en: {key}");
    }

    [Fact]
    public void Every_006_key_exists_in_both_files_with_the_same_placeholders()
    {
        var french = Read("UiText.resx");
        var english = Read("UiText.en.resx");
        var ours = french.Keys.Concat(english.Keys).Where(k => Prefixes.Any(p => k.StartsWith(p, StringComparison.Ordinal))).Distinct().ToList();

        Assert.NotEmpty(ours);
        Assert.Empty(ours.Where(k => !french.ContainsKey(k)).Select(k => "missing fr: " + k));
        Assert.Empty(ours.Where(k => !english.ContainsKey(k)).Select(k => "missing en: " + k));
        Assert.Empty(ours.Where(k => Placeholders(french[k]).SetEquals(Placeholders(english[k])) is false).Select(k => "placeholders differ: " + k));
    }

    [Fact]
    public void The_analysis_texts_differ_between_the_two_languages()
    {
        foreach (var key in new[] { "ReviewAi_Analyse", "ReviewAi_AdminBadge", "ReviewAi_AdminNoAnalysis", "ReviewAi_Theme_Cleanliness", "ReviewAi_NoteReplaced" })
        {
            Assert.NotEqual(Texts.GetString(key, CultureInfo.GetCultureInfo("fr")), Texts.GetString(key, CultureInfo.GetCultureInfo("en")));
        }
    }

    [Fact]
    public void The_two_languages_differ_for_the_status_labels()
    {
        // A copy-pasted French text in the English file would pass the parity tests above.
        foreach (var key in Enum.GetNames<ComplaintStatus>().Select(n => $"Claims_Status_{n}"))
        {
            Assert.NotEqual(Texts.GetString(key, CultureInfo.GetCultureInfo("fr")), Texts.GetString(key, CultureInfo.GetCultureInfo("en")));
        }
    }

    [Fact]
    public void The_reviews_razor_files_hold_no_hard_coded_text()
    {
        var module = Path.Combine(RepoRoot(), "src", "Parkiny.Client", "Modules", "Reviews");
        var comments = new Regex(@"@\*.*?\*@|<!--.*?-->", RegexOptions.Singleline);
        var code = new Regex(@"@code\s*\{.*", RegexOptions.Singleline);
        var between = new Regex(@">([^<>@{}=;""()\[\]?]*\p{L}[^<>@{}=;""()\[\]?]*)<");
        var attribute = new Regex(@"\b(title|aria-label|placeholder|alt|Label|HelperText|ErrorText|Text)=""([^""@]*\p{L}[^""]*)""");

        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(module, "*.razor", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        {
            var markup = code.Replace(comments.Replace(File.ReadAllText(file), ""), "");
            found.AddRange(between.Matches(markup).Select(m => m.Groups[1].Value.Trim())
                .Concat(attribute.Matches(markup).Select(m => $"{m.Groups[1].Value}=\"{m.Groups[2].Value}\""))
                .Where(text => text.Length > 0)
                .Select(text => $"{Path.GetFileName(file)}: {text}"));
        }

        Assert.Empty(found);
    }

    private static string Cap(string code) => char.ToUpperInvariant(code[0]) + code[1..];

    private static Dictionary<string, string> Read(string file) =>
        XDocument.Load(Path.Combine(RepoRoot(), "src", "Parkiny.Client", "Resources", file)).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "");

    private static HashSet<string> Placeholders(string text) =>
        [.. Regex.Matches(text, @"\{\d+\}").Select(m => m.Value)];

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Parkiny.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Parkiny.sln not found above " + AppContext.BaseDirectory);
    }
}
