using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Options;

namespace Parkiny.Api.Modules.Bookings.Assistant;

/// <summary>
/// Reads the sentence through the developer's signed-in Claude Code CLI in print mode (007 contracts/assistant.md
/// "How ClaudeCliAssistant runs"; locked down like 003's detector, research.md R1, R2). There is no API key.
/// <list type="number">
/// <item><c>claude</c> starts in a new, empty temp folder with <see cref="Arguments"/> (no shell): no tools, no
/// MCP servers, only project settings (the folder has none), no saved session.</item>
/// <item>The prompt is written to <b>stdin</b>: the Driver's text is never on a command line (a <c>.cmd</c>
/// shim would hand its arguments to <c>cmd.exe</c>).</item>
/// <item>On the token (18 s, or the client leaving) the process tree is killed; the folder is always deleted.</item>
/// </list>
/// </summary>
public sealed class ClaudeCliAssistant(IOptions<AssistantOptions> options, ILogger<ClaudeCliAssistant> logger) : IAssistant
{
    public bool IsAvailable => true;

    /// <summary>The CLI arguments after the executable; no prompt among them (it goes on stdin).</summary>
    public static IReadOnlyList<string> Arguments() =>
    [
        "-p",
        "--tools", string.Empty,
        "--output-format", "json",
        "--max-turns", "3",
        "--strict-mcp-config",
        "--mcp-config", """{"mcpServers":{}}""",
        "--setting-sources", "project",
        "--no-session-persistence",
    ];

    public async Task<string> AskAsync(string prompt, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(Path.GetTempPath(), "parkiny-assist-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            return AssistantAnswerParser.ResultText(await RunAsync(folder, prompt, cancellationToken));
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(e, "Could not delete the assistant folder {Folder}", folder);
            }
        }
    }

    private async Task<string> RunAsync(string folder, string prompt, CancellationToken ct)
    {
        var start = new ProcessStartInfo(options.Value.ClaudePath)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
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
            process = Process.Start(start) ?? throw new AssistantUnavailableException("The claude process did not start.");
        }
        catch (Win32Exception e)
        {
            throw new AssistantUnavailableException("The claude CLI was not found.", e);
        }

        using (process)
        {
            var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
            try
            {
                await process.StandardInput.WriteAsync(prompt.AsMemory(), ct);
                process.StandardInput.Close();
                await process.WaitForExitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                Kill(process);
                throw;
            }
            catch (IOException e)
            {
                Kill(process);
                throw new AssistantUnavailableException("The claude process closed its input.", e);
            }

            var stdout = await output;
            if (process.ExitCode != 0)
            {
                logger.LogWarning("claude exited with code {Code}: {Errors}", process.ExitCode, Shorten(await errors));
                throw new AssistantUnavailableException($"claude exited with code {process.ExitCode}.");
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
