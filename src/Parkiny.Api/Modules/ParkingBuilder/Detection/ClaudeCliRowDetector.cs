using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Options;
using Parkiny.Shared.ParkingBuilder;

namespace Parkiny.Api.Modules.ParkingBuilder.Detection;

/// <summary>
/// Option C, rows, through the developer's signed-in Claude Code CLI in print mode (003 research.md R10,
/// contracts/detector.md "How <c>ClaudeCliRowDetector</c> runs"; Med, P-0081, P-0084). There is no API key.
/// <list type="number">
/// <item>The detection copy is written as <c>image.jpg</c> into a new, empty temp folder.</item>
/// <item><c>claude</c> runs there with <see cref="Arguments"/> (no shell): variant notools-at, chosen after
/// the spike: no tools at all, the image passed as <c>@image.jpg</c> in a fixed prompt, no MCP servers, only
/// project settings (the folder has none), no saved session, 3 turns.</item>
/// <item>The <c>result</c> text is parsed strictly (<see cref="ClaudeAnswerParser"/>) and each row is
/// expanded with the auto-fill geometry (<see cref="RowExpansion"/>).</item>
/// <item>On the token (55 s, or the client's cancel) the process tree is killed; the folder is always
/// deleted.</item>
/// </list>
/// </summary>
public sealed class ClaudeCliRowDetector(IOptions<DetectionOptions> options, ILogger<ClaudeCliRowDetector> logger) : ISpaceDetector
{
    public bool SendsImageOutside => true;

    public bool IsAvailable => true;

    /// <summary>The CLI arguments after the executable (contracts/detector.md step 2).</summary>
    public static IReadOnlyList<string> Arguments() =>
    [
        "-p", RowInstruction.Prompt,
        "--tools", string.Empty,
        "--output-format", "json",
        "--max-turns", "3",
        "--strict-mcp-config",
        "--mcp-config", """{"mcpServers":{}}""",
        "--setting-sources", "project",
        "--no-session-persistence",
    ];

    public async Task<IReadOnlyList<PixelRect>> DetectAsync(DetectionImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        var folder = Path.Combine(Path.GetTempPath(), "parkiny-detect-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, RowInstruction.ImageFile), image.Bytes.ToArray(), cancellationToken);
            var stdout = await RunAsync(folder, cancellationToken);
            var rows = ClaudeAnswerParser.Parse(stdout, image.PixelWidth, image.PixelHeight);
            return rows.SelectMany(RowExpansion.Expand)
                .Select(s => new PixelRect(s.X, s.Y, s.Width, s.Length, s.Rotation))
                .ToList();
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(e, "Could not delete the detection folder {Folder}", folder);
            }
        }
    }

    private async Task<string> RunAsync(string folder, CancellationToken ct)
    {
        var start = new ProcessStartInfo(options.Value.ClaudePath)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in Arguments())
        {
            start.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new DetectionUnavailableException("The claude process did not start.");
        }
        catch (Win32Exception e)
        {
            throw new DetectionUnavailableException("The claude CLI was not found.", e);
        }

        using (process)
        {
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
            try
            {
                await process.WaitForExitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                Kill(process);
                throw;
            }

            var stdout = await output;
            if (process.ExitCode != 0)
            {
                logger.LogWarning("claude exited with code {Code}: {Errors}", process.ExitCode, Shorten(await errors));
                throw new DetectionUnavailableException($"claude exited with code {process.ExitCode}.");
            }

            return stdout;
        }
    }

    private void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            logger.LogWarning(e, "Could not stop the claude process");
        }
    }

    private static string Shorten(string text) => text.Length <= 500 ? text : text[..500];
}
