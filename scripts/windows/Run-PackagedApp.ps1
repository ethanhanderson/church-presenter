# Launch ChurchPresenter with package identity via Microsoft winapp CLI (folder mode).
# Official: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging
#
# winapp run registers a loose-layout package and launches via AUMID (not the raw .exe).
# --detach and --debug-output cannot be combined. --json cannot be combined with --debug-output.
# --symbols only applies with --debug-output (WinUI stowed-exception 0xC000027B triage).
#
# Launch readiness (REQ-VER-047): a Detach launch is not "running" until the main window
# appears (MainWindowHandle != 0). The script waits up to -WindowTimeoutSeconds, then records
# windowOk / mainWindowTitle / sourceExeHash in last-run.json. A process that stays alive
# without a window is a startup failure (XAML/XBF), not a launch.
#
# Bounded capture (REQ-VER-048): -CaptureSeconds caps a DebugOutput session so an agent can
# grab a crash/startup log without waiting for app exit. Only valid with -Mode DebugOutput.

[CmdletBinding()]
param(
    [ValidateSet('Detach', 'DebugOutput', 'Foreground', 'NoLaunch')]
    [string] $Mode = 'Detach',

    [string] $Configuration = 'Debug',
    [string] $Platform = 'x64',
    [string] $AppArgs,
    [switch] $Clean,
    [switch] $Symbols,
    [switch] $UnregisterOnExit,
    [switch] $VerboseWinApp,
    [int] $WindowTimeoutSeconds = 15,
    [switch] $NoWindowCheck,
    [int] $CaptureSeconds = 0
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Native stderr is captured via 2>&1 below; do not let pwsh 7.3+ re-raise it as a terminating error.
$PSNativeCommandUseErrorActionPreference = $false

. "$PSScriptRoot/ChurchPresenter.Paths.ps1"
. "$PSScriptRoot/ChurchPresenter.WindowPlacement.ps1"

$null = Assert-WinAppCli
$paths = Get-ChurchPresenterProjectPaths
$runFolder = Get-ChurchPresenterRunFolder -Configuration $Configuration -Platform $Platform
$builtManifestPath = Get-ChurchPresenterBuiltManifest -Configuration $Configuration -Platform $Platform
$logsDir = Ensure-AgentLogsDirectory
$layoutDir = Get-WinAppLayoutDirectory

if ($CaptureSeconds -lt 0) { throw '-CaptureSeconds must be >= 0.' }
if ($CaptureSeconds -gt 0 -and $Mode -ne 'DebugOutput') {
    throw '-CaptureSeconds is only valid with -Mode DebugOutput (bounded crash/startup log capture).'
}
if ($Mode -eq 'DebugOutput' -and $UnregisterOnExit) {
    throw '--unregister-on-exit cannot be combined with --debug-output. Official winapp run flags are mutually exclusive for detach/debug-output/no-launch.'
}
if ($Mode -eq 'Detach' -and $UnregisterOnExit) {
    throw '--unregister-on-exit cannot be combined with --detach.'
}
if ($Mode -eq 'NoLaunch' -and ($UnregisterOnExit -or $Symbols)) {
    throw '--no-launch cannot be combined with --unregister-on-exit or --symbols/--debug-output.'
}
if ($Symbols -and $Mode -ne 'DebugOutput') {
    throw '--symbols is only valid with -Mode DebugOutput (maps to winapp run --debug-output --symbols).'
}

$winappArgs = @(
    'run',
    $runFolder,
    '--manifest', $builtManifestPath,
    '--output-appx-directory', $layoutDir,
    '--executable', $paths.Executable
)

if ($Clean) { $winappArgs += '--clean' }
if ($VerboseWinApp) { $winappArgs += '--verbose' }
if ($AppArgs) { $winappArgs += @('--args', $AppArgs) }

switch ($Mode) {
    'Detach' {
        $winappArgs += @('--detach', '--json')
    }
    'DebugOutput' {
        $winappArgs += '--debug-output'
        if ($Symbols) { $winappArgs += '--symbols' }
    }
    'NoLaunch' {
        $winappArgs += @('--no-launch', '--json')
    }
    'Foreground' {
        if ($UnregisterOnExit) { $winappArgs += '--unregister-on-exit' }
    }
}

function Write-LaunchManifest {
    param(
        [string] $Phase,
        [object] $ProcessId,
        [string] $Aumid,
        [string] $PackageFamilyName,
        [string] $PackageFullName,
        [string] $LogFile,
        [object] $ExitCode,
        [object] $WindowOk,
        [string] $WindowTitle,
        [object] $WindowWaitSeconds,
        [string] $SourceExeHash
    )

    $alive = $null
    if ($ProcessId) {
        $alive = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    }

    $data = @{
        phase          = $Phase
        mode           = $Mode
        runFolder      = $runFolder
        appXPath       = $runFolder
        builtManifest  = $builtManifestPath
        processName    = $paths.ProcessName
        mcpServer      = (Get-WinAppMcpServerName)
        mcpServerAlias = 'winapp'
        mcpTool        = 'attach_to_pid'
        uiCli          = 'pwsh -File scripts/windows/Invoke-WinAppUi.ps1'
    }
    if ($ProcessId) {
        $data.pid = [int]$ProcessId
        $data.mcpAttachArgs = @{ pid = [int]$ProcessId }
    }
    if ($Aumid) { $data.aumid = $Aumid }
    if ($PackageFamilyName) { $data.packageFamilyName = $PackageFamilyName }
    if ($PackageFullName) { $data.packageFullName = $PackageFullName }
    if ($LogFile) { $data.logFile = $LogFile }
    if ($null -ne $ExitCode) { $data.exitCode = $ExitCode }
    if ($alive) {
        $data.mainWindowTitle = $alive.MainWindowTitle
    }
    if ($null -ne $WindowOk) { $data.windowOk = [bool]$WindowOk }
    if ($WindowTitle) { $data.windowTitle = $WindowTitle }
    if ($null -ne $WindowWaitSeconds) { $data.windowWaitSeconds = $WindowWaitSeconds }
    if ($SourceExeHash) { $data.sourceExeHash = $SourceExeHash }

    return Write-AgentRunManifest $data
}

$exeHash = Get-ChurchPresenterExeHash -Configuration $Configuration -Platform $Platform

Write-Host "Launching packaged app from: $runFolder"
Write-Host "Manifest: $builtManifestPath"
Write-Host "winapp $($winappArgs -join ' ')"
if ($exeHash) { Write-Host "Exe SHA-256 (freshness check): $exeHash" }

if ($Mode -eq 'Detach' -or $Mode -eq 'NoLaunch') {
    $jsonText = & winapp @winappArgs 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) {
        throw "winapp run failed (exit $LASTEXITCODE): $jsonText"
    }

    $launch = ConvertFrom-WinAppJsonOutput -Text $jsonText
    $identity = Get-WinAppRunIdentity -JsonObject $launch
    $pidValue = ConvertTo-WinAppProcessId -Text $jsonText -JsonObject $launch

    if ($Mode -eq 'NoLaunch') {
        Write-LaunchManifest -Phase 'registered' -ProcessId $null -Aumid $identity.Aumid -PackageFamilyName $identity.PackageFamilyName -PackageFullName $identity.PackageFullName | Out-Null
        Write-Host "Package registered without launching (--no-launch)."
        Write-Host "Launch via AUMID or scripts; do not start ChurchPresenter.exe from bin/."
        exit 0
    }

    if (-not $pidValue) {
        throw "winapp --json did not return a PID: $jsonText"
    }

    Start-Sleep -Seconds 2
    $alive = Get-Process -Id $pidValue -ErrorAction SilentlyContinue
    if (-not $alive) {
        throw @"
ChurchPresenter exited within 2s of launch (PID $pidValue).
Re-run: pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput
Common cause: unpackaged EXE / MCP launch_app, or a stale AppxManifest without a Windows App Runtime PackageDependency.
"@
    }

    $windowOk = $null
    $windowTitle = $null
    $windowWaitSeconds = $null
    if (-not $NoWindowCheck) {
        $window = Wait-ChurchPresenterMainWindow -ProcessId $pidValue -TimeoutSeconds $WindowTimeoutSeconds
        $windowOk = $window.ok
        $windowTitle = $window.title
        $windowWaitSeconds = $window.elapsedSeconds
        if (-not $windowOk) {
            throw @"
ChurchPresenter process is up (PID $pidValue) but no main window appeared within $($WindowTimeoutSeconds)s $(if ($window.processAlive) {''} else {'(process died)'}).
This is a startup failure (XAML/XBF/load), not a successful launch.
Capture evidence: pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput -CaptureSeconds 25
Add -Symbols for WinUI 0xC000027B. See .agents/skills/winapp-mcp-winui/references/troubleshooting.md.
"@
        }
        Write-Host "Main window ready in $($windowWaitSeconds)s: '$windowTitle'"
        try {
            Restore-ChurchPresenterOperatorWindowPlacement -ProcessId $pidValue | Out-Null
        }
        catch {
            Write-Warning "Could not restore the operator window monitor: $($_.Exception.Message)"
        }
    }

    $runManifestPath = Write-LaunchManifest -Phase 'running' -ProcessId $pidValue -Aumid $identity.Aumid -PackageFamilyName $identity.PackageFamilyName -PackageFullName $identity.PackageFullName -WindowOk $windowOk -WindowTitle $windowTitle -WindowWaitSeconds $windowWaitSeconds -SourceExeHash $exeHash

    Write-Host ""
    Write-Host "Packaged app launched (loose-layout identity via AUMID)."
    Write-Host "  PID:            $pidValue"
    Write-Host "  Main window:    $($alive.MainWindowTitle)"
    Write-Host "  MCP server:     $(Get-WinAppMcpServerName)"
    Write-Host "  MCP attach:     attach_to_pid(pid=$pidValue)"
    Write-Host "  Official UI:    pwsh -File scripts/windows/Invoke-WinAppUi.ps1 inspect --interactive"
    Write-Host "  Run manifest:   $runManifestPath"
    Write-Host ""
    exit 0
}

if ($Mode -eq 'DebugOutput') {
    $timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $logFile = Join-Path $logsDir "debug-output-$timestamp.log"
    Write-Host "Capturing OutputDebugString + exceptions to console and $logFile"
    Write-Host "winapp --debug-output is a real debugger. Do not also attach Visual Studio / WinDbg."
    Write-Host "WinApp MCP and winapp ui are UIA clients (not debuggers) and may attach to the PID."
    if ($Symbols) {
        Write-Host "Resolving native crash symbols (first run may take minutes)..."
    }
    if ($CaptureSeconds -gt 0) {
        Write-Host "Bounded capture: stopping the app $CaptureSeconds s after launch (PID detected) to return the log."
    }

    $capturedPid = $null
    $windowOk = $null
    $windowTitle = $null
    $placementRestored = $false
    $stoppedByCapture = $false
    $captureJob = $null
    $utf8 = New-Object System.Text.UTF8Encoding $false
    $logWriter = New-Object System.IO.StreamWriter($logFile, $false, $utf8)
    try {
        & winapp @winappArgs 2>&1 | ForEach-Object {
            $line = "$_"
            Write-Host $line
            $logWriter.WriteLine($line)
            $logWriter.Flush()
            if (-not $capturedPid) {
                $parsed = ConvertTo-WinAppProcessId -Text $line
                if ($parsed) {
                    $capturedPid = $parsed
                    Write-LaunchManifest -Phase 'running' -ProcessId $capturedPid -LogFile $logFile -SourceExeHash $exeHash | Out-Null
                    Write-Host "Wrote last-run.json (PID $capturedPid) for MCP attach / winapp ui while debug-output is recording."
                    if ($CaptureSeconds -gt 0) {
                        # The output loop runs only when the debugger writes a line, so the limit
                        # must run on its own thread; a silent app would otherwise never be stopped.
                        $captureJob = Start-ThreadJob -ArgumentList $capturedPid, $CaptureSeconds -ScriptBlock {
                            param([int] $TargetPid, [int] $Seconds)
                            Start-Sleep -Seconds $Seconds
                            $target = Get-Process -Id $TargetPid -ErrorAction SilentlyContinue
                            if (-not $target) { return [pscustomobject]@{ stopped = $false; windowOk = $null; title = $null } }
                            $hasWindow = $target.MainWindowHandle -ne 0
                            $title = $target.MainWindowTitle
                            Stop-Process -Id $TargetPid -Force -ErrorAction SilentlyContinue
                            [pscustomobject]@{ stopped = $true; windowOk = $hasWindow; title = $title }
                        }
                    }
                }
            }

            if ($capturedPid -and $null -eq $windowOk -and $CaptureSeconds -gt 0) {
                $proc = Get-Process -Id $capturedPid -ErrorAction SilentlyContinue
                if ($proc -and $proc.MainWindowHandle -ne 0) {
                    $windowOk = $true
                    $windowTitle = $proc.MainWindowTitle
                }
            }

            if ($capturedPid -and -not $placementRestored) {
                $proc = Get-Process -Id $capturedPid -ErrorAction SilentlyContinue
                if ($proc -and $proc.MainWindowHandle -ne 0) {
                    $placementRestored = $true
                    try {
                        Restore-ChurchPresenterOperatorWindowPlacement -ProcessId $capturedPid | Out-Null
                    }
                    catch {
                        Write-Warning "Could not restore the operator window monitor: $($_.Exception.Message)"
                    }
                }
            }

        }
        $exitCode = $LASTEXITCODE
    }
    finally {
        $logWriter.Dispose()
        if ($captureJob) {
            # The app has exited. Give the job time to return its result after Stop-Process;
            # a job that still sleeps after that means the app stopped before the limit.
            Wait-Job -Job $captureJob -Timeout 3 | Out-Null
            if ($captureJob.State -eq 'Running') {
                Stop-Job -Job $captureJob
            }
            else {
                $captureResult = Receive-Job -Job $captureJob -ErrorAction SilentlyContinue | Select-Object -Last 1
                if ($captureResult -and $captureResult.stopped) {
                    $stoppedByCapture = $true
                    if ($null -eq $windowOk) {
                        $windowOk = $captureResult.windowOk
                        $windowTitle = $captureResult.title
                    }
                    Write-Host "Capture limit ($CaptureSeconds s) reached; stopped ChurchPresenter (PID $capturedPid) to return the log."
                }
            }
            Remove-Job -Job $captureJob -Force
        }
    }

    if ($null -eq $windowOk -and $capturedPid) {
        $proc = Get-Process -Id $capturedPid -ErrorAction SilentlyContinue
        if ($proc -and $proc.MainWindowHandle -ne 0) {
            $windowOk = $true
            $windowTitle = $proc.MainWindowTitle
        }
        elseif ($CaptureSeconds -gt 0) {
            $windowOk = $false
        }
    }

    if ($capturedPid -and -not $placementRestored) {
        $proc = Get-Process -Id $capturedPid -ErrorAction SilentlyContinue
        if ($proc -and $proc.MainWindowHandle -ne 0) {
            try {
                Restore-ChurchPresenterOperatorWindowPlacement -ProcessId $capturedPid | Out-Null
            }
            catch {
                Write-Warning "Could not restore the operator window monitor: $($_.Exception.Message)"
            }
        }
    }

    Write-LaunchManifest -Phase 'debug-output-complete' -ProcessId $capturedPid -LogFile $logFile -ExitCode $exitCode -WindowOk $windowOk -WindowTitle $windowTitle -SourceExeHash $exeHash | Out-Null

    if ($stoppedByCapture) {
        Write-Host ""
        Write-Host "DebugOutput capture stopped after $CaptureSeconds s (bounded capture). Log: $logFile"
        Write-Host "Crash markers: run pwsh -File scripts/windows/Get-DebugDiagnostics.ps1 -Log '$logFile' -Grep"
        exit 0
    }

    exit $exitCode
}

& winapp @winappArgs
exit $LASTEXITCODE