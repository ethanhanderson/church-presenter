# End-to-end agent verification: tests, packaged build, packaged launch (winapp run --detach --json).
# Official winapp CLI: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging
#
# Default: build + relaunch after substantive app edits.
#   -SkipTests  common while editing (fast); -SkipBuild  rebuild already succeeded after latest edits (still stops + relaunches)
#   -SkipLaunch build/test only - not for completing app or UI work.
#   -Fast       iteration loop: skip tests + fast build (-NoRestore auto-retry, /m:4, no Debug XML docs) + relaunch.
#   -SmokeTest  after a successful relaunch, run the scripted `winapp ui` smoke test (Invoke-UISmokeTest.ps1).
#   -AutoDiagnose  on launch failure / no-main-window, re-run -Mode DebugOutput -CaptureSeconds and
#                  surface the log path + crash markers instead of failing with no evidence (REQ-VER-048).

[CmdletBinding()]
param(
    [switch] $SkipTests,
    [switch] $SkipBuild,
    [switch] $SkipLaunch,
    [switch] $CleanAppData,
    [switch] $InstallWinAppCli,
    [switch] $Fast,
    [switch] $SmokeTest,
    [switch] $AutoDiagnose
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. "$PSScriptRoot/ChurchPresenter.Paths.ps1"

$repoRoot = Get-RepoRoot
$paths = Get-ChurchPresenterProjectPaths
$lastRun = Join-Path $paths.AgentLogs 'last-run.json'
$summary = [ordered]@{
    repoRoot = $repoRoot
    steps    = @()
    success  = $true
}

if ($Fast) {
    Write-Host "Fast mode: skipping unit tests, fast packaged build, then relaunch." -ForegroundColor Yellow
    $SkipTests = $true
}

function Add-Step {
    param(
        [string] $Name,
        [bool] $Ok,
        [double] $Seconds = 0,
        [string] $Detail = ''
    )
    $summary.steps += [ordered]@{
        name    = $Name
        ok      = $Ok
        seconds = $Seconds
        detail  = $Detail
    }
    if (-not $Ok) { $summary.success = $false }
}

function Invoke-Timed {
    param(
        [string] $Name,
        [scriptblock] $Action
    )
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    & $Action
    $sw.Stop()
    return [Math]::Round($sw.Elapsed.TotalSeconds, 1)
}

Write-Host "=== ChurchPresenter agent E2E verification ===" -ForegroundColor Cyan

if ($InstallWinAppCli) {
    try {
        $seconds = Invoke-Timed 'install-winapp-cli' {
            & "$PSScriptRoot/Install-WinAppCli.ps1"
        }
        Add-Step 'install-winapp-cli' $true $seconds
    }
    catch {
        Add-Step 'install-winapp-cli' $false 0 $_.Exception.Message
        throw
    }
}

if (-not $SkipLaunch) {
    try {
        Assert-WinAppCli | Out-Null
        Add-Step 'assert-winapp-cli' $true 0
    }
    catch {
        Add-Step 'assert-winapp-cli' $false 0 $_.Exception.Message
        Write-Host $_.Exception.Message
        Write-Host "Re-run with -InstallWinAppCli or install manually: winget install Microsoft.winappcli --source winget"
        exit 1
    }
}

& "$PSScriptRoot/Stop-ChurchPresenter.ps1" | Out-Null
Add-Step 'stop-app' $true 0

if (-not $SkipTests) {
    $coreSeconds = Invoke-Timed 'test-core' {
        Write-Host "`n--- dotnet test (Core) ---" -ForegroundColor Yellow
        dotnet test (Join-Path $repoRoot 'tests/ChurchPresenter.Core.Tests/ChurchPresenter.Core.Tests.csproj') --nologo
    }
    $coreOk = $LASTEXITCODE -eq 0
    Add-Step 'test-core' $coreOk $coreSeconds "exit=$LASTEXITCODE"

    $appSeconds = Invoke-Timed 'test-app' {
        Write-Host "`n--- dotnet test (App) ---" -ForegroundColor Yellow
        dotnet test (Join-Path $repoRoot 'tests/ChurchPresenter.App.Tests/ChurchPresenter.App.Tests.csproj') --nologo
    }
    $appOk = $LASTEXITCODE -eq 0
    Add-Step 'test-app' $appOk $appSeconds "exit=$LASTEXITCODE"

    if (-not ($coreOk -and $appOk)) {
        $summary | ConvertTo-Json -Depth 6 | Write-Host
        throw 'Unit tests failed. Fix tests before UI verification (see skill for the pre-existing-failure -SkipTests path).'
    }
}

if (-not $SkipBuild) {
    $buildSeconds = Invoke-Timed 'build-packaged' {
        Write-Host "`n--- packaged build ---" -ForegroundColor Yellow
        if ($Fast) {
            & "$PSScriptRoot/Build-PackagedApp.ps1" -SkipStop -Fast
        }
        else {
            & "$PSScriptRoot/Build-PackagedApp.ps1" -SkipStop
        }
    }
    $buildOk = $LASTEXITCODE -eq 0
    Add-Step 'build-packaged' $buildOk $buildSeconds (Get-ChurchPresenterAppXPath)
    if (-not $buildOk) {
        $summary | ConvertTo-Json -Depth 6 | Write-Host
        exit 1
    }
}

if ($SkipLaunch) {
    Add-Step 'launch-packaged' $true 0 'skipped'
}
else {
    $launchSeconds = Invoke-Timed 'launch-packaged' {
        Write-Host "`n--- packaged launch (detach) ---" -ForegroundColor Yellow
        $launchArgs = @{
            Mode = 'Detach'
        }
        if ($CleanAppData) { $launchArgs.Clean = $true }

        & "$PSScriptRoot/Run-PackagedApp.ps1" @launchArgs
    }
    $launchOk = $LASTEXITCODE -eq 0
    $detail = if (Test-Path $lastRun) { Get-Content $lastRun -Raw } else { 'no last-run.json' }
    Add-Step 'launch-packaged' $launchOk $launchSeconds $detail

    if (-not $launchOk) {
        if ($AutoDiagnose) {
            Write-Host "`n--- auto-diagnose: bounded DebugOutput capture ---" -ForegroundColor Yellow
            $diagSeconds = Invoke-Timed 'auto-diagnose' {
                & "$PSScriptRoot/Run-PackagedApp.ps1" -Mode DebugOutput -CaptureSeconds 25
            }
            $logFile = $null
            if (Test-Path $lastRun) {
                try {
                    $runData = Get-Content $lastRun -Raw | ConvertFrom-Json
                    $logFile = $runData.logFile
                }
                catch { $logFile = $null }
            }
            if (-not $logFile) {
                $logs = @(Get-DebugOutputLogList)
                if ($logs.Count -gt 0) { $logFile = $logs[0].path }
            }
            $markers = @()
            if ($logFile -and (Test-Path $logFile)) {
                $markers = @(Test-CrashMarkerText -Text (Get-Content $logFile -Raw))
            }
            $diagDetail = "log=$logFile markers=$($markers -join ',')"
            Add-Step 'auto-diagnose' ($null -ne $logFile) $diagSeconds $diagDetail
            Write-Host "Automatic DebugOutput capture: $diagDetail"
            Write-Host "Run Get-DebugDiagnostics.ps1 with -Log '$logFile' -Grep for matches in context."
        }
        else {
            Write-Host "Launch failed. Capture evidence: Run-PackagedApp.ps1 -Mode DebugOutput (-CaptureSeconds 25; -Symbols for WinUI 0xC000027B)." -ForegroundColor Yellow
        }

        $summary | ConvertTo-Json -Depth 8 | Write-Host
        Write-AgentRunManifest @{
            phase   = 'e2e-failed'
            summary = $summary
        } -Path (Join-Path $paths.AgentLogs 'e2e-summary.json') | Out-Null
        exit 1
    }
}

if ($SmokeTest -and -not $SkipLaunch) {
    Write-Host "`n--- scripted UI smoke test (winapp ui) ---" -ForegroundColor Yellow
    $smokeSeconds = Invoke-Timed 'ui-smoke' {
        & "$PSScriptRoot/Invoke-UISmokeTest.ps1"
    }
    $smokeOk = $LASTEXITCODE -eq 0
    Add-Step 'ui-smoke' $smokeOk $smokeSeconds (Join-Path $paths.AgentLogs 'ui-smoke-last.json')
    if (-not $smokeOk) {
        Write-Host "UI smoke test failed - read .agent-logs/ui-smoke-last.json and the screenshot, then fix.`n" -ForegroundColor Red
    }
}

$cli = Get-WinAppCliInfo
$docs = Get-WinAppOfficialDocs
$pidValue = Get-ChurchPresenterLastRunPid
$lastRunData = $null
if (Test-Path $lastRun) {
    try { $lastRunData = Get-Content $lastRun -Raw | ConvertFrom-Json } catch { $lastRunData = $null }
}
$summary.next = [ordered]@{
    skill          = '.agents/skills/winapp-mcp-winui/SKILL.md'
    winappVersion  = if ($cli) { $cli.Version } else { $null }
    mcpServer      = (Get-WinAppMcpServerName)
    mcpServerAlias = 'winapp'
    attach         = 'Read .agent-logs/last-run.json then attach_to_pid with mcpAttachArgs.pid (WinApp MCP is a UIA client, not a debugger).'
    officialUi     = 'pwsh -File scripts/windows/Invoke-WinAppUi.ps1 inspect --interactive'
    screenshot     = 'pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1  # then Read the PNG; not MCP take_screenshot'
    uiSmoke        = 'pwsh -File scripts/windows/Invoke-UISmokeTest.ps1  # scripted shell round-trip; .agent-logs/ui-smoke-last.json'
    debugDiagnose  = 'pwsh -File scripts/windows/Get-DebugDiagnostics.ps1 -Grep  # newest log + crash markers + dumps'
    edgeChecklist  = '.agents/skills/winapp-mcp-winui/SKILL.md -> Before claiming done (edge-case checklist)'
    uiFlows        = '.agents/skills/winapp-mcp-winui/references/churchpresenter-ui-flows.md'
    tools          = '.agents/skills/winapp-mcp-winui/references/winapp-mcp-tools.md'
    officialDocs   = $docs
    onFailure      = 'Run-PackagedApp.ps1 -Mode DebugOutput -CaptureSeconds 25 (add -Symbols for WinUI 0xC000027B); then Get-DebugDiagnostics.ps1 -Grep.'
    windowOk       = if ($lastRunData) { $lastRunData.windowOk } else { $null }
    windowTitle    = if ($lastRunData) { $lastRunData.windowTitle } else { $null }
}

$summaryPath = Write-AgentRunManifest @{
    phase         = 'e2e-ready'
    summary       = $summary
    pid           = $pidValue
    mcpAttachArgs = if ($pidValue) { @{ pid = $pidValue } } else { $null }
    mcpTool       = 'attach_to_pid'
    mcpServer     = (Get-WinAppMcpServerName)
} 

Write-AgentRunManifest @{
    phase   = 'e2e-summary'
    summary = $summary
} -Path (Join-Path $paths.AgentLogs 'e2e-summary.json') | Out-Null

Write-Host ""
Write-Host "=== E2E verification ready (winapp run + optional MCP / winapp ui / smoke) ===" -ForegroundColor Green
Write-Host "Summary: $summaryPath"
Write-Host "Steps + seconds: .agent-logs/e2e-summary.json"
Write-Host ""
foreach ($step in $summary.steps) {
    $mark = if ($step.ok) { 'PASS' } else { 'FAIL' }
    Write-Host ("  [{0}] {1,-20} {2,6}s" -f $mark, $step.name, $step.seconds)
}
$summary | ConvertTo-Json -Depth 8 | Write-Host

if (-not $summary.success) {
    exit 1
}
exit 0