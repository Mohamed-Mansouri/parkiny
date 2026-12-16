using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.Bookings.Assistant;

namespace Parkiny.Tests.Unit.Bookings;

/// <summary>
/// What leaves the server (007 T005, T006, T010; FR-002, FR-003, research.md R2, R5): the masked sentence,
/// the prompt, the CLI's arguments, and the per-Driver gate.
/// </summary>
public sealed class AssistantTextTests
{
    [Theory]
    [InlineData("écrivez-moi à sami.ben@example.tn demain 9h", "écrivez-moi à … demain 9h")]
    [InlineData("ma voiture 123 TU 4567 demain", "ma voiture … demain")]
    [InlineData("ma voiture 123TU4567 demain", "ma voiture … demain")]
    [InlineData("ma voiture 45 تونس 1234", "ma voiture …")]
    [InlineData("plaque RS 12345 à Tunis", "plaque … à Tunis")]
    [InlineData("appelez le 22 123 456 ou +216 98 765 432", "appelez le … ou …")]
    [InlineData("tel 22123456 svp", "tel … svp")]
    [InlineData("tel 71.12.34.56", "tel …")]
    public void Personal_data_is_masked(string sentence, string masked) =>
        Assert.Equal(masked, SentenceMask.Apply(sentence));

    [Theory]
    [InlineData("le 2026-12-24 de 18h à 23h pour 2 heures")]
    [InlineData("Lac 2 mercredi de 8h30 à 17h")]
    [InlineData("near Gare de Tunis Friday 8:20 to 9:50")]
    [InlineData("pour 30 heures")]
    public void Dates_times_and_places_are_not_masked(string sentence) =>
        Assert.Equal(sentence, SentenceMask.Apply(sentence));

    [Fact]
    public void The_prompt_holds_the_date_the_weekday_and_the_sentence_on_its_last_line()
    {
        var prompt = AssistantPrompt.Build("près de Tunis City\ndemain\r\nà 9h", new DateOnly(2026, 12, 14));

        Assert.Contains("Today is Monday 2026-12-14.", prompt, StringComparison.Ordinal);
        Assert.EndsWith("Sentence: près de Tunis City demain  à 9h\n", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("{today}", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("{weekday}", prompt, StringComparison.Ordinal);
        Assert.StartsWith("Answer with JSON only", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sentence_that_looks_like_a_placeholder_is_left_as_typed()
    {
        var prompt = AssistantPrompt.Build("{today} {weekday}", new DateOnly(2026, 12, 14));

        Assert.EndsWith("Sentence: {today} {weekday}\n", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void The_prompt_file_is_the_one_the_eval_script_reads()
    {
        var file = Path.Combine(RepoRoot(), "src", "Parkiny.Api", "Modules", "Bookings", "Assistant", "assistant-prompt.txt");
        var script = File.ReadAllText(Path.Combine(RepoRoot(), "tools", "assistant-eval.ps1"));

        Assert.Equal(File.ReadAllText(file).Replace("\r\n", "\n").TrimEnd() + "\n", AssistantPrompt.Template);
        Assert.Contains("src/Parkiny.Api/Modules/Bookings/Assistant/assistant-prompt.txt", script, StringComparison.Ordinal);
    }

    [Fact]
    public void The_cli_gets_no_prompt_argument_and_the_lock_down_flags()
    {
        var arguments = ClaudeCliAssistant.Arguments();

        Assert.Equal(
            ["-p", "--tools", "", "--output-format", "json", "--max-turns", "3", "--strict-mcp-config",
             "--mcp-config", """{"mcpServers":{}}""", "--setting-sources", "project", "--no-session-persistence"],
            arguments);
        var script = File.ReadAllText(Path.Combine(RepoRoot(), "tools", "assistant-eval.ps1"));
        foreach (var flag in arguments.Where(a => a.StartsWith("--", StringComparison.Ordinal)))
        {
            Assert.Contains($"\"{flag}\"", script, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void One_analysis_per_driver_and_a_global_cap()
    {
        var gate = new AssistGate(Options.Create(new AssistantOptions { MaxConcurrent = 2 }));
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var (first, _) = gate.TryEnter(a);
        Assert.NotNull(first);
        Assert.Equal(AssistRefusal.DriverBusy, gate.TryEnter(a).Refusal);
        var (second, _) = gate.TryEnter(b);
        Assert.NotNull(second);
        Assert.Equal(AssistRefusal.Full, gate.TryEnter(c).Refusal);

        first!.Dispose();
        first.Dispose(); // twice is harmless
        var (third, refusal) = gate.TryEnter(c);
        Assert.NotNull(third);
        Assert.Equal(AssistRefusal.None, refusal);
    }

    internal static string RepoRoot()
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
