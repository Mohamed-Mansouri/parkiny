<#
.SYNOPSIS
  003 T062: the evaluation runs of validation.md part 1 (research.md R8), on the one eval image.

.DESCRIPTION
  Run it on the demo machine, signed in to Claude Code, with PowerShell 7, from the repo root:

    pwsh -ExecutionPolicy Bypass -File tools/claude-eval.ps1

  It runs, each in a fresh temp folder that holds only image.jpg, with the detector's own flags
  (variant notools-at: no tools, no MCP servers, project settings only, no session saved, 3 turns at most;
  contracts/detector.md):
    C1, C2, C3  option C, the row instruction of RowInstruction.cs (the app's prompt), 3 times;
    B1          option B's "every space" prompt (research.md "Option B"), once, for comparison only.

  The image is resized to a long side of 1600 px when it is larger (the detection copy's size, R10).

  Results go to specs/003-ai-space-detection/eval/runs/<time>/ (in the repo, so the build session can
  read them): <run>.out (the CLI's JSON wrapper), .err, .exit, and summary.txt with, per run, the time,
  the rows and spaces of C (sum of the rows' counts, before the app's ratio guard and overlap filter) or
  the spaces of B. The outputs hold no secrets (the CLI's session id at most). Nothing else changes.

  What it doesn't measure: correct / wrong / missed spaces need Med's hand count and a judgement by eye
  on an overlay (validation.md "Measures"); the builder's "Détecter" on the same image is that overlay.
#>
param(
    [string]$Image = "specs/003-ai-space-detection/eval/1-tunis-city-geant.jpg",
    [string]$Claude = "claude",
    [int]$Runs = 3
)

#Requires -Version 7
$ErrorActionPreference = "Stop"
$Image = (Resolve-Path $Image).Path
$Claude = (Get-Command $Claude).Source
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$results = Join-Path (Resolve-Path "specs/003-ai-space-detection/eval").Path "runs/$stamp"
New-Item -ItemType Directory -Path $results | Out-Null

# The detector's flags (ClaudeCliRowDetector.Arguments, notools-at), after "-p <prompt>".
$Flags = @(
    "--tools", "",
    "--output-format", "json",
    "--max-turns", "3",
    "--strict-mcp-config", "--mcp-config", '{"mcpServers":{}}',
    "--setting-sources", "project",
    "--no-session-persistence"
)

# Option C: must stay the same text as src/Parkiny.Api/Modules/ParkingBuilder/Detection/RowInstruction.cs.
$RowInstruction = @'
Answer with JSON only, no other text, in this shape:
{ "rows": [ { "x1": 0, "y1": 0, "x2": 0, "y2": 0, "depth": 0, "count": 0, "angle": 90, "side": "left" } ] }
The image is an aerial view of a car park. Coordinates are pixels of the image, origin at the top left.
A row is a straight run of same-size parking spaces side by side.
(x1, y1)-(x2, y2) is the row's front edge, along the aisle. depth is how far the spaces reach from that edge.
count counts every space in the row, including those under a car.
angle is 90, 60, 45 or 0: the spaces' angle to the edge. side is left or right of the direction x1 -> x2.
Only parking spaces count: no aisles, entrances or zones. If there are none, answer { "rows": [] }.
'@

# Option B (research.md "Option B: vision API returning JSON spaces"): every space as a rotated rectangle.
$EverySpace = @'
Answer with JSON only, no other text, in this shape:
{ "spaces": [ { "x": 0, "y": 0, "width": 0, "length": 0, "angle": 0 } ] }
The image is an aerial view of a car park. Coordinates are pixels of the image, origin at the top left.
Return every parking space as a rotated rectangle: (x, y) is its centre, width is its short side, length
is its long side, angle is its clockwise rotation in degrees. Count every space, including those under a car.
Only parking spaces count: no aisles, entrances or zones. If there are none, answer { "spaces": [] }.
'@

# The detection copy: long side at most 1600 px.
Add-Type -AssemblyName System.Drawing
$copy = Join-Path ([IO.Path]::GetTempPath()) "parkiny-eval-$stamp.jpg" # not kept: the eval image is already in the repo
$bmp = [System.Drawing.Image]::FromFile($Image)
try {
    $scale = [Math]::Min(1.0, 1600.0 / [Math]::Max($bmp.Width, $bmp.Height))
    if ($scale -lt 1.0) {
        $w = [int][Math]::Round($bmp.Width * $scale); $h = [int][Math]::Round($bmp.Height * $scale)
        $small = New-Object System.Drawing.Bitmap $w, $h
        $g = [System.Drawing.Graphics]::FromImage($small)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.DrawImage($bmp, 0, 0, $w, $h); $g.Dispose()
        $small.Save($copy, [System.Drawing.Imaging.ImageFormat]::Jpeg); $small.Dispose()
    }
    else {
        Copy-Item $Image $copy
        $w = $bmp.Width; $h = $bmp.Height
    }
}
finally { $bmp.Dispose() }

function Invoke-Run([string]$name, [string]$text) {
    $sandbox = Join-Path ([IO.Path]::GetTempPath()) ("parkiny-detect-" + [guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $sandbox | Out-Null
    Copy-Item $copy (Join-Path $sandbox "image.jpg")
    try {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $Claude
        $psi.WorkingDirectory = $sandbox
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.RedirectStandardInput = $true
        $psi.UseShellExecute = $false
        foreach ($a in @("-p", "@image.jpg`n$text") + $Flags) { [void]$psi.ArgumentList.Add($a) }

        $watch = [Diagnostics.Stopwatch]::StartNew()
        $p = [Diagnostics.Process]::Start($psi)
        $out = $p.StandardOutput.ReadToEndAsync()
        $err = $p.StandardError.ReadToEndAsync()
        $p.StandardInput.Close()
        if (-not $p.WaitForExit(180000)) { $p.Kill($true) }
        $watch.Stop()
        $out.Result | Set-Content -Encoding utf8 (Join-Path $results "$name.out")
        $err.Result | Set-Content -Encoding utf8 (Join-Path $results "$name.err")
        $exit = if ($p.HasExited) { "$($p.ExitCode)" } else { "killed" }
        $exit | Set-Content (Join-Path $results "$name.exit")
        return [pscustomobject]@{ Name = $name; Seconds = $watch.Elapsed.TotalSeconds; Exit = $exit; Out = $out.Result }
    }
    finally { Remove-Item -Recurse -Force $sandbox }
}

# The answer inside the CLI's wrapper (an object, or an array whose last "result" item counts), fence tolerated.
function Get-Answer([string]$stdout) {
    try {
        $wrapper = $stdout | ConvertFrom-Json
        if ($wrapper -is [array]) { $wrapper = @($wrapper | Where-Object { $_.type -eq "result" })[-1] }
        if ($wrapper.is_error) { return $null }
        $text = "$($wrapper.result)".Trim()
        if ($text -match '^```(?:json)?\s*([\s\S]*?)\s*```$') { $text = $Matches[1] }
        return $text | ConvertFrom-Json
    }
    catch { return $null }
}

$summary = @("Image: $Image ($w x $h px copy)", "claude: $(& $Claude --version 2>&1)", "")
for ($i = 1; $i -le $Runs; $i++) {
    $r = Invoke-Run "C$i" $RowInstruction
    $answer = Get-Answer $r.Out
    $line = if ($answer -and $answer.rows -ne $null) {
        $rows = @($answer.rows)
        $angles = ($rows | Group-Object angle | ForEach-Object { "$($_.Name)x$($_.Count)" }) -join " "
        "rows {0,3}  spaces {1,4}  angles {2}" -f $rows.Count, (($rows | Measure-Object count -Sum).Sum ?? 0), $angles
    } else { "no readable answer" }
    $summary += "{0,-3} {1,6:N1} s  exit {2,-6} {3}" -f $r.Name, $r.Seconds, $r.Exit, $line
}

$r = Invoke-Run "B1" $EverySpace
$answer = Get-Answer $r.Out
$line = if ($answer -and $answer.spaces -ne $null) { "spaces {0,4}" -f @($answer.spaces).Count } else { "no readable answer" }
$summary += "{0,-3} {1,6:N1} s  exit {2,-6} {3}" -f $r.Name, $r.Seconds, $r.Exit, $line

Remove-Item -Force $copy
$summary | Tee-Object -FilePath (Join-Path $results "summary.txt")
Write-Host ""
Write-Host "Results: $results (in the repo; tell Claude the folder name)"
