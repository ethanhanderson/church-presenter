# Install or upgrade Microsoft winapp CLI (public preview).
# Official: winget install Microsoft.winappcli --source winget
# Docs: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/

[CmdletBinding()]
param(
    [switch] $SkipIfPresent,
    [switch] $Upgrade
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Update-SessionPath {
    $env:Path = [System.Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' +
        [System.Environment]::GetEnvironmentVariable('Path', 'User')
}

function Get-WinAppOnPath {
    Update-SessionPath
    return Get-Command winapp -ErrorAction SilentlyContinue
}

$existing = Get-WinAppOnPath
if ($existing -and $SkipIfPresent -and -not $Upgrade) {
    Write-Host "winapp CLI already available: $($existing.Source)"
    exit 0
}

if ($existing -and -not $Upgrade) {
    $version = (& winapp --version 2>$null | Out-String).Trim()
    Write-Host "winapp CLI already available: $($existing.Source) (version $version)"
    Write-Host "Re-run with -Upgrade to install the latest winget package."
    exit 0
}

if (-not $existing) {
    Write-Host "Installing Microsoft winapp CLI via winget..."
    winget install Microsoft.winappcli --source winget --accept-package-agreements --accept-source-agreements
}
else {
    Write-Host "Upgrading Microsoft winapp CLI via winget..."
    winget upgrade Microsoft.winappcli --source winget --accept-package-agreements --accept-source-agreements
}

$installed = Get-WinAppOnPath
if (-not $installed) {
    throw "winapp still not on PATH after install. Open a new terminal or add the install directory to PATH."
}

$version = (& winapp --version 2>$null | Out-String).Trim()
Write-Host "winapp CLI ready: $($installed.Source) (version $version)"
Write-Host "Docs: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/"
Write-Host "Verify: winapp --help"
