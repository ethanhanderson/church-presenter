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
# An installed copy that runs without a window, for an agent, has nothing to close. This saves and ends it.
$cli = Join-Path $InstallDir 'cpres.exe'
if (Test-Path $cli) { cmd /c "`"$cli`" stop >nul 2>&1"; Start-Sleep -Seconds 1 }
$running = Get-Process ChurchPresenter -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and ($_.Path -ieq $installedExe) }
Add-Type -Namespace Install -Name Windows -MemberDefinition @'
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string kind, string title);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
[DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
'@
foreach ($p in $running) {
    # Ask the operator's window by its title. CloseMainWindow can take the window of an output, and that one does not close.
    $closeMessage = 0x0010
    $window = [IntPtr]::Zero
    while (($window = [Install.Windows]::FindWindowEx(0, $window, [NullString]::Value, 'ChurchPresenter')) -ne 0) {
        $owner = 0
        [Install.Windows]::GetWindowThreadProcessId($window, [ref]$owner) | Out-Null
        if ($owner -eq $p.Id) { [Install.Windows]::PostMessage($window, $closeMessage, 0, 0) | Out-Null }
    }
    # The app stays open when it cannot save its last changes. A forced stop would lose them.
    if (-not $p.WaitForExit(8000)) { throw 'ChurchPresenter is still open. Look at its window, close it, and run this script again.' }
}

New-Item -ItemType Directory -Force $InstallDir | Out-Null
robocopy $stage $InstallDir /E /NFL /NDL /NJH /NJS /NP | Out-Null
# Robocopy codes 0-7 mean success; 8 and higher mean that a copy failed.
if ($LASTEXITCODE -ge 8) { throw "robocopy failed with exit code $LASTEXITCODE" }
Remove-Item -Recurse -Force $stage

$commit = git -C $PSScriptRoot rev-parse --short HEAD
Write-Host "Installed $commit to $InstallDir"

if (-not $NoStart) { Start-Process $installedExe -WorkingDirectory $InstallDir }
