<#
.SYNOPSIS
Downloads the Windows MIDI Services preview NuGet package into packages/local and checks its SHA-256 (C819).

.DESCRIPTION
Windows.Devices.Midi2 0.99.107-preview.15 is a GitHub release asset of microsoft/MIDI (tag inbox-preview-15), not a nuget.org package.
The repo-root nuget.config maps Windows.Devices.Midi2 to packages/local only. Run this once per clone before the first restore.
Requires the GitHub CLI (gh), signed in.
#>
[CmdletBinding()]
param(
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$target = Join-Path $repoRoot 'packages\local'
$fileName = 'Windows.Devices.Midi2.0.99.107-preview.15.nupkg'
$expectedSha256 = '267a321f3d07ab4c6702684c674cf001f4198a91cc73d5d061dd03f160ff5c3f'
$path = Join-Path $target $fileName

function Test-PackageHash([string]$file) {
    (Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash.ToLowerInvariant() -eq $expectedSha256
}

if ((Test-Path -LiteralPath $path) -and -not $Force) {
    if (Test-PackageHash $path) {
        Write-Host "$fileName is present and its SHA-256 matches."
        return
    }

    throw "$path exists but its SHA-256 does not match $expectedSha256. Delete it, or run with -Force."
}

if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
    throw 'The GitHub CLI (gh) is not installed. Install it with: winget install GitHub.cli'
}

New-Item -ItemType Directory -Force -Path $target | Out-Null

# Download into a new empty folder first, so a bad file never sits in the NuGet source.
$staging = Join-Path ([IO.Path]::GetTempPath()) ("cp-midi2-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $staging | Out-Null
try {
    gh release download inbox-preview-15 -R microsoft/MIDI -p $fileName -D $staging
    if ($LASTEXITCODE -ne 0) {
        throw "gh release download failed with exit code $LASTEXITCODE."
    }

    $downloaded = Join-Path $staging $fileName
    if (-not (Test-PackageHash $downloaded)) {
        throw "SHA-256 mismatch for $fileName. Expected $expectedSha256. The file was not installed."
    }

    Move-Item -LiteralPath $downloaded -Destination $path -Force
    Write-Host "Installed $fileName in $target (SHA-256 verified)."
}
finally {
    Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
}
