<#
.SYNOPSIS
  007 T015: runs the search assistant's evaluation sentences through the real Claude Code CLI (SC-001,
  research.md R12).

.DESCRIPTION
  Run it on the demo machine, signed in to Claude Code, with PowerShell 7, from the repo root:

    pwsh -ExecutionPolicy Bypass -File tools/assistant-eval.ps1

  For each sentence of specs/007-reservation-ai/eval/sentences.json it builds the app's own prompt
  (src/Parkiny.Api/Modules/Bookings/Assistant/assistant-prompt.txt, the file the API embeds) for the fixed
  evaluation day (Monday 2026-12-14, the tests' clock), then runs claude exactly as ClaudeCliAssistant does:
  in a fresh, empty temp folder, with the same flags (no tools, no MCP servers, project settings only, no
  session saved, 3 turns at most) and the prompt written to STDIN (never on the command line).

  The sentences hold no personal data. Results go to specs/007-reservation-ai/eval/runs/<time>/:
  <id>.out (the CLI's JSON wrapper, what the app parses), <id>.err, <id>.exit, and summary.txt (time and
  the model's answer per sentence). Give Claude the folder name: the .out files replace the hand-written
  fixtures in tests/Parkiny.Tests/Unit/Bookings/Fixtures/assistant/ and AssistantFixtureTests measures
  SC-001 on them. Nothing else changes.
#>
param(
    [string]$Claude = "claude",
    [string]$Only = ""
)

#Requires -Version 7
$ErrorActionPreference = "Stop"
$Claude = (Get-Command $Claude).Source
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$eval = (Resolve-Path "specs/007-reservation-ai/eval").Path
$results = Join-Path $eval "runs/$stamp"
New-Item -ItemType Directory -Path $results | Out-Null

# The app's prompt file, filled as AssistantPrompt.Build does (weekday, date, sentence last on one line).
$template = (Get-Content -Raw -Encoding utf8 "src/Parkiny.Api/Modules/Bookings/Assistant/assistant-prompt.txt").Replace("`r`n", "`n").TrimEnd() + "`n"
$set = Get-Content -Raw -Encoding utf8 (Join-Path $eval "sentences.json") | ConvertFrom-Json

# ClaudeCliAssistant.Arguments(): "-p" with no prompt argument, then the lock-down flags.
$Flags = @(
    "-p",
    "--tools", "",
    "--output-format", "json",
    "--max-turns", "3",
    "--strict-mcp-config", "--mcp-config", '{"mcpServers":{}}',
    "--setting-sources", "project",
    "--no-session-persistence"
)

function Invoke-Run([string]$name, [string]$prompt) {
    $sandbox = Join-Path ([IO.Path]::GetTempPath()) ("parkiny-assist-" + [guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $sandbox | Out-Null
    try {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $Claude
        $psi.WorkingDirectory = $sandbox
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.RedirectStandardInput = $true
        $psi.UseShellExecute = $false
        $psi.StandardInputEncoding = New-Object System.Text.UTF8Encoding($false)
        $psi.StandardOutputEncoding = [System.Text.Encoding]::UTF8
        foreach ($a in $Flags) { [void]$psi.ArgumentList.Add($a) }

        $watch = [Diagnostics.Stopwatch]::StartNew()
        $p = [Diagnostics.Process]::Start($psi)
        $out = $p.StandardOutput.ReadToEndAsync()
        $err = $p.StandardError.ReadToEndAsync()
        $p.StandardInput.Write($prompt)
        $p.StandardInput.Close()
        if (-not $p.WaitForExit(60000)) { $p.Kill($true) }
        $watch.Stop()
        $out.Result | Set-Content -Encoding utf8NoBOM -NoNewline (Join-Path $results "$name.out")
        $err.Result | Set-Content -Encoding utf8NoBOM (Join-Path $results "$name.err")
        $exit = if ($p.HasExited) { "$($p.ExitCode)" } else { "killed" }
        $exit | Set-Content (Join-Path $results "$name.exit")
        return [pscustomobject]@{ Seconds = $watch.Elapsed.TotalSeconds; Exit = $exit; Out = $out.Result }
    }
    finally { Remove-Item -Recurse -Force $sandbox }
}

function Get-Answer([string]$stdout) {
    try {
        $wrapper = $stdout | ConvertFrom-Json
        if ($wrapper -is [array]) { $wrapper = @($wrapper | Where-Object { $_.type -eq "result" })[-1] }
        if ($wrapper.is_error) { return "(error answer)" }
        return "$($wrapper.result)".Trim() -replace "\s+", " "
    }
    catch { return "(no readable answer)" }
}

$summary = @("Day: $($set.weekday) $($set.today)", "claude: $(& $Claude --version 2>&1)", "")
foreach ($s in $set.sentences) {
    if ($Only -and $s.id -ne $Only) { continue }
    $sentence = ($s.sentence -replace "\p{C}", " ").Trim()
    $prompt = $template.Replace("{weekday}", $set.weekday).Replace("{today}", $set.today).Replace("{sentence}", $sentence)
    $r = Invoke-Run $s.id $prompt
    $summary += "{0} {1,6:N1} s  exit {2,-6} {3}" -f $s.id, $r.Seconds, $r.Exit, (Get-Answer $r.Out)
}

$summary | Tee-Object -FilePath (Join-Path $results "summary.txt")
Write-Host ""
Write-Host "Results: $results (in the repo; tell Claude the folder name)"
