using Parkiny.Api.Modules.ParkingBuilder.Detection;

namespace Parkiny.Tests.Unit.ParkingBuilder;

/// <summary>
/// 003 T062: <c>tools/claude-eval.ps1</c> measures option C with the app's own prompt and flags, so its copy
/// of the row instruction must stay the text of <see cref="RowInstruction"/>, and it must not drop a
/// lock-down flag of <see cref="ClaudeCliRowDetector.Arguments"/>.
/// </summary>
public sealed class EvaluationScriptTests
{
    private static string Script()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "tools", "claude-eval.ps1");
            if (File.Exists(path))
            {
                return File.ReadAllText(path).ReplaceLineEndings("\n");
            }
        }

        throw new InvalidOperationException("tools/claude-eval.ps1 not found");
    }

    [Fact]
    public void The_script_asks_option_C_with_the_apps_row_instruction()
    {
        var script = Script();
        var start = script.IndexOf("$RowInstruction = @'\n", StringComparison.Ordinal) + "$RowInstruction = @'\n".Length;
        var end = script.IndexOf("\n'@", start, StringComparison.Ordinal);

        Assert.Equal(RowInstruction.Text.ReplaceLineEndings("\n"), script[start..end]);
    }

    [Fact]
    public void The_script_keeps_every_lock_down_flag_of_the_detector()
    {
        var script = Script();

        foreach (var flag in ClaudeCliRowDetector.Arguments().Where(a => a.StartsWith("--", StringComparison.Ordinal)))
        {
            Assert.Contains($"\"{flag}\"", script, StringComparison.Ordinal);
        }
    }
}
