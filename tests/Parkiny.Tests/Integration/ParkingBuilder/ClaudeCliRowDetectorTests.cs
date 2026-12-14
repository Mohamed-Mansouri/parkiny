using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Parkiny.Api.Modules.ParkingBuilder.Detection;

namespace Parkiny.Tests.Integration.ParkingBuilder;

/// <summary>
/// Runs only when <c>PARKINY_CLAUDE_TESTS=1</c> is set and <c>claude</c> is on PATH: it starts the
/// developer's signed-in Claude Code, so it is never part of a normal <c>dotnet test</c> run (003 T036).
/// </summary>
public sealed class ClaudeFactAttribute : FactAttribute
{
    public ClaudeFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("PARKINY_CLAUDE_TESTS") != "1")
        {
            Skip = "Opt-in: set PARKINY_CLAUDE_TESTS=1 to run the real claude -p detector.";
        }
        else if (!OnPath("claude"))
        {
            Skip = "claude is not on PATH.";
        }
    }

    private static bool OnPath(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => File.Exists(Path.Combine(dir, name)) || File.Exists(Path.Combine(dir, name + ".exe")));
}

/// <summary>
/// <see cref="ClaudeCliRowDetector"/> (003 T036; contracts/detector.md, research.md R10): the locked-down
/// arguments of variant notools-at, always checked; the real CLI only on demand (<see cref="ClaudeFactAttribute"/>).
/// </summary>
public sealed class ClaudeCliRowDetectorTests
{
    [Fact]
    public void The_arguments_are_the_locked_down_notools_at_variant()
    {
        var args = ClaudeCliRowDetector.Arguments();

        Assert.Equal("-p", args[0]);
        Assert.StartsWith("@image.jpg\n", args[1], StringComparison.Ordinal);
        Assert.Equal(RowInstruction.Prompt, args[1]);
        Assert.Equal(
            ["--tools", "", "--output-format", "json", "--max-turns", "3", "--strict-mcp-config", "--mcp-config", """{"mcpServers":{}}""",
             "--setting-sources", "project", "--no-session-persistence"],
            args.Skip(2));
        Assert.DoesNotContain("--allowedTools", args); // it would approve Read everywhere (spike round 1)
        Assert.DoesNotContain("--dangerously-skip-permissions", args);
    }

    [Fact]
    public async Task A_missing_cli_is_unavailable_and_the_temp_folder_is_removed()
    {
        var before = Directory.GetDirectories(Path.GetTempPath(), "parkiny-detect-*").Length;
        var detector = new ClaudeCliRowDetector(
            Options.Create(new DetectionOptions { ClaudePath = "parkiny-no-such-claude-cli" }),
            NullLogger<ClaudeCliRowDetector>.Instance);

        await Assert.ThrowsAsync<DetectionUnavailableException>(
            () => detector.DetectAsync(new DetectionImage(TestImages.Jpeg(), 40, 20), CancellationToken.None));

        Assert.Equal(before, Directory.GetDirectories(Path.GetTempPath(), "parkiny-detect-*").Length);
    }

    [ClaudeFact]
    public async Task The_real_cli_finds_spaces_on_an_evaluation_image()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Parkiny.sln")))
        {
            dir = dir.Parent;
        }

        var bytes = await File.ReadAllBytesAsync(Path.Combine(dir!.FullName, "specs", "003-ai-space-detection", "eval", "1-tunis-city-geant.jpg"));
        var check = Parkiny.Shared.ParkingBuilder.LevelImageRules.Check(bytes);
        var detector = new ClaudeCliRowDetector(Options.Create(new DetectionOptions()), NullLogger<ClaudeCliRowDetector>.Instance);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(55));

        var rects = await detector.DetectAsync(new DetectionImage(bytes, check.PixelWidth, check.PixelHeight), limit.Token);

        Assert.NotEmpty(rects);
    }
}
