# Official Microsoft winapp UI Automation against the packaged ChurchPresenter process.
# Docs: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation
# Prefer AutomationId selectors. Chain with ';' not '&&' in PowerShell.
#
# Examples:
#   pwsh -File scripts/windows/Invoke-WinAppUi.ps1 inspect --interactive
#   pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1
#   pwsh -File scripts/windows/Invoke-WinAppUi.ps1 invoke ShowSelectorItem
#   pwsh -File scripts/windows/Invoke-WinAppUi.ps1 status -Json

[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [string] $Command,

    [Parameter(ValueFromRemainingArguments)]
    [string[]] $UiArgs,

    [switch] $Json
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. "$PSScriptRoot/ChurchPresenter.Paths.ps1"

Assert-WinAppCli | Out-Null

if (-not $env:WINAPP_UI_WORKFLOW_ID) {
    $env:WINAPP_UI_WORKFLOW_ID = [guid]::NewGuid().ToString()
}

$hasTarget = $false
if ($UiArgs) {
    foreach ($token in $UiArgs) {
        if ($token -in @('-a', '--app', '-w', '--window')) {
            $hasTarget = $true
            break
        }
    }
}

$invoke = @('ui', $Command)
if ($Json) { $invoke += '--json' }

if (-not $hasTarget) {
    $pidValue = Get-ChurchPresenterLastRunPid
    if ($pidValue) {
        $alive = Get-Process -Id $pidValue -ErrorAction SilentlyContinue
        if ($alive) {
            $invoke += @('-a', "$pidValue")
        }
        else {
            Write-Warning "last-run.json PID $pidValue is not running; targeting process name ChurchPresenter."
            $invoke += @('-a', 'ChurchPresenter')
        }
    }
    else {
        $invoke += @('-a', 'ChurchPresenter')
    }
}

if ($UiArgs) {
    $invoke += $UiArgs
}

Write-Host "winapp $($invoke -join ' ')"
& winapp @invoke
exit $LASTEXITCODE
