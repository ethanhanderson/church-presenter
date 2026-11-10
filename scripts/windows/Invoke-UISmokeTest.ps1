# Scripted UI smoke test for the packaged ChurchPresenter app using official `winapp ui` only (no MCP).
# Docs: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation
#
# Verifies (REQ-VER-049):
#   1. UIA connection to the launched PID            (winapp ui status)
#   2. A visible top-level window                    (winapp ui list-windows)
#   3. Presence of shell AutomationIds               (winapp ui wait-for)
#   4. Settings -> Show invoke round-trip            (winapp ui invoke; SelectionItem pattern)
#   5. Media-panel toggle round-trip                 (winapp ui invoke x2 + app alive)
#   6. Final screenshot via Capture-ChurchPresenterScreenshot.ps1 (WGC), then Read the PNG
#
# Output: per-check pass/fail JSON -> .agent-logs/ui-smoke-last.json  (default -JsonPath)
# Exit:   0 all checks passed; 1 a check failed; 2 target app not found.
#
# WinApp MCP is the complementary tool for DEEP interactive flows (tree snapshots, typing,
# dialog internals). This smoke test is the repeatable CLI gate agents run on functional tasks;
# toggle with -Deep for a best-effort Editor round-trip when a presentation is open.

[CmdletBinding()]
param(
    [int] $TargetPid,
    [switch] $SkipScreenshot,
    [int] $WaitTimeoutSeconds = 10,
    [string] $Only,
    [switch] $Deep,
    [string] $JsonPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Native stderr is captured via 2>&1 below; do not let pwsh 7.3+ re-raise it as a terminating error.
$PSNativeCommandUseErrorActionPreference = $false

. "$PSScriptRoot/ChurchPresenter.Paths.ps1"

$paths = Get-ChurchPresenterProjectPaths
if ([string]::IsNullOrWhiteSpace($JsonPath)) {
    $JsonPath = Join-Path $paths.AgentLogs 'ui-smoke-last.json'
}

if (-not $env:WINAPP_UI_WORKFLOW_ID) {
    $env:WINAPP_UI_WORKFLOW_ID = [guid]::NewGuid().ToString()
}

$shellIds = @(
    'ShowSelectorItem',
    'EditorSelectorItem',
    'SettingsSelectorItem',
    'MediaPanelToggleButton',
    'AudienceTitleToggle',
    'StageTitleToggle'
)

$checks = @()
$allOk = $true

function Add-Check {
    param(
        [string] $Name,
        [bool] $Ok,
        [double] $Seconds = 0,
        [string] $Detail = ''
    )
    $script:checks += [ordered]@{
        name    = $Name
        ok      = $Ok
        seconds = [Math]::Round($Seconds, 1)
        detail  = $Detail
    }
    if (-not $Ok) { $script:allOk = $false }
}

function Invoke-UiCli {
    param([string[]] $ArgsList)
    $text = & winapp @ArgsList 2>&1 | Out-String
    return [pscustomobject]@{
        ExitCode = $LASTEXITCODE
        Text     = $text.Trim()
    }
}

function Write-SmokeResult {
    param($Data)
    $path = $Data.jsonPath
    $Data | ConvertTo-Json -Depth 8 | Set-Content -Path $path -Encoding utf8
    $label = if ($Data.ok) { 'PASS' } else { 'FAIL' }
    $color = if ($Data.ok) { 'Green' } else { 'Red' }
    Write-Host ""
    Write-Host ("UI smoke result: {0}" -f $label) -ForegroundColor $color
    foreach ($c in $Data.checks) {
        $mark = if ($c.ok) { 'PASS' } else { 'FAIL' }
        Write-Host ("  [{0}] {1,-24} {2,5}s  {3}" -f $mark, $c.name, $c.seconds, $c.detail)
    }
    Write-Host "Details: $path"
    $Data | ConvertTo-Json -Depth 8 | Write-Host
}

function Wait-ForSelector {
    param(
        [string] $Selector,
        [int] $TargetPid,
        [int] $TimeoutMs = 8000
    )
    $r = Invoke-UiCli @('ui', 'wait-for', $Selector, '-a', "$TargetPid", '--timeout', "$TimeoutMs", '--json')
    return $r.ExitCode -eq 0
}

# --- resolve target ----------------------------------------------------
$sw = [System.Diagnostics.Stopwatch]::StartNew()
if (-not $TargetPid) { $TargetPid = Get-ChurchPresenterLastRunPid }
if (-not $TargetPid) {
    Write-Host 'No PID: no .agent-logs/last-run.json and no ChurchPresenter process. Relaunch first (Run-PackagedApp.ps1 -Mode Detach).' -ForegroundColor Red
    exit 2
}
$proc = Get-Process -Id $TargetPid -ErrorAction SilentlyContinue
if (-not $proc) {
    Write-Host "PID $TargetPid is not running. Relaunch first; never attach to a stale PID (CON-VER-004)." -ForegroundColor Red
    exit 2
}
$sw.Stop()
Add-Check 'resolve-target' $true $sw.Elapsed.TotalSeconds "pid=$TargetPid"

$presenceTimeoutMs = ([Math]::Max(3, [Math]::Min($WaitTimeoutSeconds, 8))) * 1000

# --- connect ------------------------------------------------------------
$sw.Restart()
$status = Invoke-UiCli @('ui', 'status', '-a', "$TargetPid", '--json')
$sw.Stop()
Add-Check 'connect-uid' ($status.ExitCode -eq 0) $sw.Elapsed.TotalSeconds ($status.Text.Substring(0, [Math]::Min(120, $status.Text.Length)))

# --- main window --------------------------------------------------------
$sw.Restart()
$windows = Invoke-UiCli @('ui', 'list-windows', '-a', "$TargetPid", '--json')
$sw.Stop()
$windowOkText = ($windows.ExitCode -eq 0 -and
    ($windows.Text -match 'Church Presenter' -or $windows.Text -match 'churchpresenter' -or $windows.Text -match "\b$TargetPid\b" -or $windows.Text -match '\{'))
Add-Check 'main-window' $windowOkText $sw.Elapsed.TotalSeconds ($windows.Text.Substring(0, [Math]::Min(120, $windows.Text.Length)))

if ($Only) {
    # Single-target verification: wait + cropped screenshot of that AutomationId.
    $sw.Restart()
    $found = Wait-ForSelector -Selector $Only -TargetPid $TargetPid -TimeoutMs $presenceTimeoutMs
    $sw.Stop()
    Add-Check "presence:$Only" $found $sw.Elapsed.TotalSeconds
    if ($found -and -not $SkipScreenshot) {
        $sw.Restart()
        & "$PSScriptRoot/Capture-ChurchPresenterScreenshot.ps1" -Selector $Only | Out-Null
        $shotOk = $LASTEXITCODE -eq 0
        $sw.Stop()
        Add-Check "screenshot:$Only" $shotOk $sw.Elapsed.TotalSeconds
        if (-not $shotOk) { $script:allOk = $false }
    }

    $result = [ordered]@{
        ok        = $allOk
        pid       = $TargetPid
        mode      = "only:$Only"
        checks    = $checks
        jsonPath  = $JsonPath
        next      = 'Read the screenshot PNG with the Read tool. For deep tree state use WinApp MCP get_snapshot / winapp ui inspect.'
    }
    Write-SmokeResult $result
    if (-not $allOk) { exit 1 }
    exit 0
}

# --- presence of shell AutomationIds -------------------------------------
foreach ($id in $shellIds) {
    $sw.Restart()
    $found = Wait-ForSelector -Selector $id -TargetPid $TargetPid -TimeoutMs $presenceTimeoutMs
    $sw.Stop()
    Add-Check "presence:$id" $found $sw.Elapsed.TotalSeconds
}

# --- Settings -> Show round-trip ------------------------------------------
$sw.Restart()
$invokeSettings = Invoke-UiCli @('ui', 'invoke', 'SettingsSelectorItem', '-a', "$TargetPid", '--json')
$settingsOk = $invokeSettings.ExitCode -eq 0
if ($settingsOk) { $settingsOk = Wait-ForSelector -Selector 'SettingsSelectorItem' -TargetPid $TargetPid -TimeoutMs 5000 }
if ($settingsOk) {
    $invokeShow = Invoke-UiCli @('ui', 'invoke', 'ShowSelectorItem', '-a', "$TargetPid", '--json')
    $settingsOk = $invokeShow.ExitCode -eq 0
}
if ($settingsOk) { $settingsOk = Wait-ForSelector -Selector 'MediaPanelToggleButton' -TargetPid $TargetPid -TimeoutMs 8000 }
$sw.Stop()
Add-Check 'roundtrip-settings-show' $settingsOk $sw.Elapsed.TotalSeconds

# --- media-panel toggle ----------------------------------------------------
$sw.Restart()
$toggle1 = Invoke-UiCli @('ui', 'invoke', 'MediaPanelToggleButton', '-a', "$TargetPid", '--json')
Start-Sleep -Milliseconds 1000
$alive1 = $null -ne (Get-Process -Id $TargetPid -ErrorAction SilentlyContinue)
$toggle2 = Invoke-UiCli @('ui', 'invoke', 'MediaPanelToggleButton', '-a', "$TargetPid", '--json')
Start-Sleep -Milliseconds 1000
$alive2 = $null -ne (Get-Process -Id $TargetPid -ErrorAction SilentlyContinue)
$sw.Stop()
$toggleOk = ($toggle1.ExitCode -eq 0) -and ($toggle2.ExitCode -eq 0) -and $alive1 -and $alive2
Add-Check 'media-toggle' $toggleOk $sw.Elapsed.TotalSeconds "invokes=$($toggle1.ExitCode)/$($toggle2.ExitCode) alive=$alive1/$alive2"

# --- Deep: best-effort Editor round-trip when a presentation is open --------
if ($Deep) {
    $sw.Restart()
    $prop = Invoke-UiCli @('ui', 'get-property', 'EditorSelectorItem', '-a', "$TargetPid", '-p', 'IsEnabled', '--json')
    $deepText = 'skipped (IsEnabled unknown or property unsupported)'
    if ($prop.ExitCode -eq 0 -and $prop.Text -match '(?i)true') {
        $invokeEditor = Invoke-UiCli @('ui', 'invoke', 'EditorSelectorItem', '-a', "$TargetPid", '--json')
        $deepOk = $invokeEditor.ExitCode -eq 0
        if ($deepOk) { $deepOk = Wait-ForSelector -Selector 'EditorSelectorItem' -TargetPid $TargetPid -TimeoutMs 5000 }
        if ($deepOk) {
            $backShow = Invoke-UiCli @('ui', 'invoke', 'ShowSelectorItem', '-a', "$TargetPid", '--json')
            $deepOk = $backShow.ExitCode -eq 0 -and (Wait-ForSelector -Selector 'MediaPanelToggleButton' -TargetPid $TargetPid -TimeoutMs 8000)
        }
        $deepText = if ($deepOk) { 'editor-roundtrip-ok' } else { 'editor-roundtrip-failed' }
    }
    $sw.Stop()
    Add-Check 'deep-editor' $true $sw.Elapsed.TotalSeconds $deepText   # best-effort: never fails the smoke
}

# --- final screenshot + alive ------------------------------------------------------------------
if (-not $SkipScreenshot) {
    $sw.Restart()
    & "$PSScriptRoot/Capture-ChurchPresenterScreenshot.ps1" | Out-Null
    $shotOk = $LASTEXITCODE -eq 0
    $sw.Stop()
    Add-Check 'screenshot' $shotOk $sw.Elapsed.TotalSeconds
}

$sw.Restart()
$aliveFinal = $null -ne (Get-Process -Id $TargetPid -ErrorAction SilentlyContinue)
$sw.Stop()
Add-Check 'alive-final' $aliveFinal $sw.Elapsed.TotalSeconds "pid=$TargetPid"

$result = [ordered]@{
    ok       = $allOk
    pid      = $TargetPid
    mode     = 'smoke'
    shellIds = $shellIds
    checks   = $checks
    jsonPath = $JsonPath
    next     = 'Read the screenshot PNG with the Read tool; .agent-logs/ui-smoke-last.json has per-check details. For deep tree state (dialogs, typing, virtualized lists) use WinApp MCP (server project-0-church-presenter-winapp, attach_to_pid).'
}

Write-SmokeResult $result
if (-not $allOk) { exit 1 }
exit 0