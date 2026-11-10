# One-shot crash/startup diagnostics for the packaged ChurchPresenter app (REQ-VER-048).
#   * Lists .agent-logs/debug-output-*.log newest-first
#   * Greps the newest (or -Log) session for crash markers (RoFailFast, 0xC000027B,
#     Unhandled exception, fail-fast, Fatal, Exception, error)
#   * Lists winapp crash dumps under %LocalAppData%\Temp\winapp-dumps
#
# Examples:
#   pwsh -File scripts/windows/Get-DebugDiagnostics.ps1 -Grep            # markers in newest log + dumps
#   pwsh -File scripts/windows/Get-DebugDiagnostics.ps1 -Grep -Tail 80   # markers + last 80 lines
#   pwsh -File scripts/windows/Get-DebugDiagnostics.ps1 -Log .agent-logs/debug-output-20260917-101500.log -Tail 40
#   pwsh -File scripts/windows/Get-DebugDiagnostics.ps1 -Json            # structured output for agents

[CmdletBinding()]
param(
    [string] $Log,
    [string] $Grep,                 # regex; default: crash-marker pattern
    [int] $Tail = 0,                # lines to tail from the effective log
    [switch] $DumpsOnly,
    [switch] $Json
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. "$PSScriptRoot/ChurchPresenter.Paths.ps1"

$allLogs = @(Get-DebugOutputLogList)
$allDumps = @(Get-WinAppDumpList)

$effectiveLog = $null
if ($Log) {
    if (-not (Test-Path -LiteralPath $Log)) {
        throw "Log not found: $Log"
    }
    $effectiveLog = (Resolve-Path -LiteralPath $Log).Path
}
elseif ($allLogs.Count -gt 0) {
    $effectiveLog = $allLogs[0].path
}

$pattern = $Grep
if ([string]::IsNullOrWhiteSpace($pattern) -and (-not $DumpsOnly)) {
    $pattern = Get-DefaultCrashMarkerPattern
}

$haveLog = $null -ne $effectiveLog
$matchesOut = @()
$tailOut = @()
$logText = $null

if ($haveLog -and $pattern) {
    try {
        $logText = Get-Content -LiteralPath $effectiveLog -Raw -ErrorAction Stop
    }
    catch {
        $logText = $null
        Write-Warning "Could not read $effectiveLog (still being written?): $($_.Exception.Message)"
    }
}

if ($logText) {
    if ($pattern) {
        $matchesOut = @([regex]::Matches($logText, $pattern, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase) |
            ForEach-Object { $_.Value } | Sort-Object -Unique)
    }
    $allLines = $logText -split "`r?`n"
    if ($Tail -gt 0) {
        $start = [Math]::Max(0, $allLines.Count - $Tail)
        for ($i = $start; $i -lt $allLines.Count; $i++) {
            $tailOut += $allLines[$i]
        }
    }
}

if ($Json) {
    [ordered]@{
        logs          = $allLogs
        effectiveLog  = $effectiveLog
        dumps         = $allDumps
        grepPattern   = $pattern
        markers       = $matchesOut
        tail          = $tailOut
        next          = 'Read the debug-output log; for native fail-fast use Run-PackagedApp.ps1 -Mode DebugOutput -Symbols and read the .dmp.'
    } | ConvertTo-Json -Depth 8
    exit 0
}

Write-Host "=== ChurchPresenter crash/startup diagnostics ===" -ForegroundColor Cyan
if ($effectiveLog) {
    Write-Host "Effective log: $effectiveLog"
}
else {
    Write-Host "No debug-output log found in .agent-logs. Capture one: Run-PackagedApp.ps1 -Mode DebugOutput (-CaptureSeconds 25)." -ForegroundColor Yellow
}

if ($pattern) {
    $label = if ($Grep) { 'Grep pattern' } else { 'Crash markers' }
    Write-Host "`n--- $label ---" -ForegroundColor Yellow
    if ($matchesOut.Count -eq 0) {
        Write-Host 'No markers found in the effective log.'
    }
    else {
        $matchesOut | ForEach-Object { Write-Host "  $_" }
    }
}

if ($allLogs.Count -gt 0) {
    Write-Host "`n--- debug-output logs (newest first) ---" -ForegroundColor Yellow
    $allLogs | Select-Object -First 5 | ForEach-Object {
        Write-Host "  $($_.modifiedUtc)  $($_.bytes) B  $($_.path)"
    }
}

if ($allDumps.Count -gt 0) {
    Write-Host "`n--- winapp crash dumps ---" -ForegroundColor Yellow
    $allDumps | Select-Object -First 5 | ForEach-Object {
        Write-Host "  $($_.modifiedUtc)  $($_.bytes) B  $($_.path)"
    }
}

if ($Tail -gt 0 -and $tailOut.Count -gt 0) {
    Write-Host "`n--- last $Tail lines ---" -ForegroundColor Yellow
    $tailOut | ForEach-Object { Write-Host $_ }
}

Write-Host ""
Write-Host 'Diagnostics complete. For a managed stack, read the log; for native fail-fast, re-run with -Symbols and inspect the .dmp.'
exit 0