# Publishes the current checkout into the folder that the Start menu shortcut
# "ChurchPresenter (fresh start)" opens, so the installed app is always the last build.
# Run it after each commit to fresh-start.
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\ChurchPresenter Fresh Start'),
    [switch]$NoStart
)
$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot 'ChurchPresenter\ChurchPresenter.csproj'
$stage = Join-Path ([IO.Path]::GetTempPath()) 'ChurchPresenter-install-stage'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }

dotnet publish $project -c Release -p:Platform=x64 -o $stage
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

# Close only the installed copy. Test copies that run from other folders stay open.
$installedExe = Join-Path $InstallDir 'ChurchPresenter.exe'
$running = Get-Process ChurchPresenter -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and ($_.Path -ieq $installedExe) }
foreach ($p in $running) {
    $p.CloseMainWindow() | Out-Null
    if (-not $p.WaitForExit(8000)) { Stop-Process -Id $p.Id -Force -Confirm:$false }
}

New-Item -ItemType Directory -Force $InstallDir | Out-Null
robocopy $stage $InstallDir /E /NFL /NDL /NJH /NJS /NP | Out-Null
# Robocopy codes 0-7 mean success; 8 and higher mean that a copy failed.
if ($LASTEXITCODE -ge 8) { throw "robocopy failed with exit code $LASTEXITCODE" }
Remove-Item -Recurse -Force $stage

$commit = git -C $PSScriptRoot rev-parse --short HEAD
Write-Host "Installed $commit to $InstallDir"

if (-not $NoStart) { Start-Process $installedExe -WorkingDirectory $InstallDir }
