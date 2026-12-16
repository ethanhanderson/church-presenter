# Scripted UI smoke test for the packaged ChurchPresenter app using official `winapp ui` only (no MCP).
# Docs: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation
#
# Verifies (REQ-VER-049):
#   1. UIA connection to the launched PID            (winapp ui status)
#   2. A visible top-level window                    (winapp ui list-windows)
#   3. Presence of shell AutomationIds               (winapp ui wait-for)
#   4. Settings -> Show invoke round-trip            (winapp ui invoke; SelectionItem pattern)
#   5. Media-panel toggle round-trip                 (winapp ui invoke x2 + app alive)
#   6. -Layers: Layers, Looks, and Clear groups settings pages open with their key controls (C736)
#   7. Settings › Control opens, shows its status and MIDI inputs, and the app stays alive (C822)
#   8. Final screenshot via Capture-ChurchPresenterScreenshot.ps1 (WGC), then Read the PNG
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
    [switch] $Sidebar,
    [switch] $Layers,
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

# --- Sidebar (LIB-076): read-only checks on the real content root; only the filter text and pane toggle changes ------
function Get-UiMatches {
    param([string] $Query, [string] $Root, [int] $TargetPid)
    $r = Invoke-UiCli @('ui', 'search', $Query, '-a', "$TargetPid", '--root', $Root, '--json', '--max', '200')
    if ($r.ExitCode -ne 0) { return @() }
    try { return @(($r.Text | ConvertFrom-Json).matches) } catch { return @() }
}

if ($Sidebar) {
    $sidebarIds = @('ShowNavigationView', 'ShowItemsList', 'ShowOutlineAddButton', 'TogglePaneButton', 'ShowItemsAddButton', 'ShowItemsFilterBox')
    $sw.Restart()
    $missing = @($sidebarIds | Where-Object { -not (Wait-ForSelector -Selector $_ -TargetPid $TargetPid -TimeoutMs 5000) })
    $sw.Stop()
    Add-Check 'sidebar-ids' ($missing.Count -eq 0) $sw.Elapsed.TotalSeconds ("missing=" + ($missing -join ','))

    # Select the first library and assert rows appear.
    $sw.Restart()
    $lib = Get-UiMatches -Query 'Library:' -Root 'ShowNavigationView' -TargetPid $TargetPid | Select-Object -First 1
    $rowsOk = $false; $detail = 'no library in the content root'
    if ($lib) {
        Invoke-UiCli @('ui', 'click', $lib.selector, '-a', "$TargetPid") | Out-Null
        Start-Sleep -Milliseconds 700
        $rows = @(Get-UiMatches -Query 'PresentationReference:' -Root 'ShowItemsList' -TargetPid $TargetPid)
        $header = (Invoke-UiCli @('ui', 'get-value', 'ShowItemsHeaderText', '-a', "$TargetPid")).Text
        $rowsOk = ($rows.Count -gt 0) -and ($header -match '^\d+ ITEMS?')
        $detail = "rows=$($rows.Count) header='$header'"
    }
    $sw.Stop()
    Add-Check 'sidebar-library-rows' ($rowsOk -or -not $lib) $sw.Elapsed.TotalSeconds $detail

    # Filter: rows fall, header reads "N OF M ITEMS", then clear.
    $sw.Restart()
    $filterOk = $true; $detail = 'skipped (no rows)'
    if ($rowsOk) {
        # The AutoSuggestBox is a Group in UIA and has no value pattern, so the filter is typed with real keystrokes.
        Invoke-UiCli @('ui', 'send-keys', 'zz-no-such-row-zz', '--target', 'ShowItemsFilterBox', '--via', 'send-input', '-a', "$TargetPid") | Out-Null
        Start-Sleep -Milliseconds 900
        $after = @(Get-UiMatches -Query 'PresentationReference:' -Root 'ShowItemsList' -TargetPid $TargetPid)
        $h2 = (Invoke-UiCli @('ui', 'get-value', 'ShowItemsHeaderText', '-a', "$TargetPid")).Text
        Invoke-UiCli @('ui', 'send-keys', 'ctrl+a delete', '--target', 'ShowItemsFilterBox', '--via', 'send-input', '-a', "$TargetPid") | Out-Null
        Start-Sleep -Milliseconds 900
        $restored = @(Get-UiMatches -Query 'PresentationReference:' -Root 'ShowItemsList' -TargetPid $TargetPid)
        $filterOk = ($after.Count -lt $rows.Count) -and ($h2 -match '^\d+ OF \d+ ITEMS?') -and ($restored.Count -eq $rows.Count)
        $detail = "before=$($rows.Count) filtered=$($after.Count) header='$h2' restored=$($restored.Count)"
    }
    $sw.Stop()
    Add-Check 'sidebar-filter' $filterOk $sw.Elapsed.TotalSeconds $detail

    # Playlist header pattern, when a playlist exists.
    $sw.Restart()
    $pl = Get-UiMatches -Query 'Playlist:' -Root 'ShowNavigationView' -TargetPid $TargetPid | Select-Object -First 1
    $plOk = $true; $detail = 'skipped (no playlist)'
    if ($pl) {
        Invoke-UiCli @('ui', 'click', $pl.selector, '-a', "$TargetPid") | Out-Null
        Start-Sleep -Milliseconds 700
        $h3 = (Invoke-UiCli @('ui', 'get-value', 'ShowItemsHeaderText', '-a', "$TargetPid")).Text
        $plOk = $h3 -match '^\d+ ITEMS?( \S+ \d+ MINUTES?)?$'
        $detail = "header='$h3'"
    }
    $sw.Stop()
    Add-Check 'sidebar-playlist-header' $plOk $sw.Elapsed.TotalSeconds $detail

    # Outline add menu items.
    $sw.Restart()
    Invoke-UiCli @('ui', 'invoke', 'ShowOutlineAddButton', '-a', "$TargetPid") | Out-Null
    Start-Sleep -Milliseconds 600
    $menuText = (Invoke-UiCli @('ui', 'search', 'New Playlist Folder', '-a', "$TargetPid", '--json')).Text
    $menuOk = ($menuText -match 'New Playlist Folder') -and ((Invoke-UiCli @('ui', 'search', 'New Library', '-a', "$TargetPid", '--json')).Text -match 'New Library')
    Invoke-UiCli @('ui', 'send-keys', 'escape', '-a', "$TargetPid") | Out-Null
    $sw.Stop()
    Add-Check 'sidebar-add-menu' $menuOk $sw.Elapsed.TotalSeconds 'New Library and New Playlist Folder found'

    # Standard NavigationView pane toggle twice (closed rail, then open again).
    $sw.Restart()
    $t1 = Invoke-UiCli @('ui', 'invoke', 'TogglePaneButton', '-a', "$TargetPid")
    Start-Sleep -Milliseconds 500
    $t2 = Invoke-UiCli @('ui', 'invoke', 'TogglePaneButton', '-a', "$TargetPid")
    Start-Sleep -Milliseconds 500
    $sw.Stop()
    Add-Check 'sidebar-pane-toggle-x2' (($t1.ExitCode -eq 0) -and ($t2.ExitCode -eq 0) -and ($null -ne (Get-Process -Id $TargetPid -ErrorAction SilentlyContinue))) $sw.Elapsed.TotalSeconds "exit=$($t1.ExitCode)/$($t2.ExitCode)"
}

# --- Layers (C736): read-only checks of the Layers, Looks, and Clear groups settings pages -------
function Open-SettingsCard {
    param([string] $Card, [int] $TargetPid)
    # Show first, so Settings opens on its category list and not on the last page it showed.
    Invoke-UiCli @('ui', 'invoke', 'ShowSelectorItem', '-a', "$TargetPid") | Out-Null
    Wait-ForSelector -Selector 'MediaPanelToggleButton' -TargetPid $TargetPid -TimeoutMs 8000 | Out-Null
    Invoke-UiCli @('ui', 'invoke', 'SettingsSelectorItem', '-a', "$TargetPid") | Out-Null
    if (-not (Wait-ForSelector -Selector $Card -TargetPid $TargetPid -TimeoutMs 5000)) { return $false }
    return (Invoke-UiCli @('ui', 'invoke', $Card, '-a', "$TargetPid")).ExitCode -eq 0
}

if ($Layers) {
    $layerPages = @(
        @{ Name = 'layers-page'; Card = 'SettingsLayersCard'; Ids = @('LayersAddButton', 'LayersEnabled_slide', 'LayersResetButton') },
        @{ Name = 'looks-page'; Card = 'SettingsLooksCard'; Ids = @('LooksTabs', 'LooksNewButton') },
        @{ Name = 'clear-groups-page'; Card = 'SettingsClearGroupsCard'; Ids = @('AddClearGroupButton') }
    )
    foreach ($page in $layerPages) {
        $sw.Restart()
        $opened = Open-SettingsCard -Card $page.Card -TargetPid $TargetPid
        $missing = @()
        if ($opened) { $missing = @($page.Ids | Where-Object { -not (Wait-ForSelector -Selector $_ -TargetPid $TargetPid -TimeoutMs 5000) }) }
        $alive = $null -ne (Get-Process -Id $TargetPid -ErrorAction SilentlyContinue)
        $sw.Stop()
        Add-Check $page.Name ($opened -and $missing.Count -eq 0 -and $alive) $sw.Elapsed.TotalSeconds ("opened=$opened missing=" + ($missing -join ','))
    }

    # Return to Show so later checks and the operator start from the normal view.
    $sw.Restart()
    Invoke-UiCli @('ui', 'invoke', 'ShowSelectorItem', '-a', "$TargetPid") | Out-Null
    $backOk = Wait-ForSelector -Selector 'MediaPanelToggleButton' -TargetPid $TargetPid -TimeoutMs 8000
    $sw.Stop()
    Add-Check 'layers-return-show' $backOk $sw.Elapsed.TotalSeconds
}

# --- Settings › Control (C822): the page opens and lays out with the machine's MIDI devices ----------
# Regression: an empty SettingsCard description on a MIDI input row failed layout (0x80070057, fail-fast 0xC000027B).
$sw.Restart()
$controlOpened = Open-SettingsCard -Card 'SettingsControlCard' -TargetPid $TargetPid
$controlMissing = @()
if ($controlOpened) {
    $controlMissing = @(@('SettingsControlApiStatus', 'SettingsControlMidiRefresh') | Where-Object { -not (Wait-ForSelector -Selector $_ -TargetPid $TargetPid -TimeoutMs 5000) })
    Start-Sleep -Milliseconds 1500
}
$controlAlive = $null -ne (Get-Process -Id $TargetPid -ErrorAction SilentlyContinue)
if ($controlAlive) {
    Invoke-UiCli @('ui', 'invoke', 'ShowSelectorItem', '-a', "$TargetPid") | Out-Null
    Wait-ForSelector -Selector 'MediaPanelToggleButton' -TargetPid $TargetPid -TimeoutMs 8000 | Out-Null
}
$sw.Stop()
Add-Check 'settings-control-page' ($controlOpened -and $controlMissing.Count -eq 0 -and $controlAlive) $sw.Elapsed.TotalSeconds ("opened=$controlOpened alive=$controlAlive missing=" + ($controlMissing -join ','))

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
