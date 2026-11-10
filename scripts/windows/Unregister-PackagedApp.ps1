# Remove sideloaded ChurchPresenter development package registration.
# Official: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/usage#unregister
# Only removes packages registered in development mode (winapp run / create-debug-identity).

[CmdletBinding()]
param(
    [switch] $Force,
    [switch] $Json
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. "$PSScriptRoot/ChurchPresenter.Paths.ps1"

Assert-WinAppCli | Out-Null

$paths = Get-ChurchPresenterProjectPaths
$args = @('unregister', '--manifest', $paths.Manifest)
if ($Force) { $args += '--force' }
if ($Json) { $args += '--json' }

Write-Host "winapp $($args -join ' ')"
& winapp @args
exit $LASTEXITCODE
