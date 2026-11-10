# Build the packaged ChurchPresenter WinUI app (x64 Debug).
#
# Speed knobs (fast iteration):
#   -Fast                = -NoRestore + -Parallel 4 + skip Debug XML docs
#   -NoRestore           = pass --no-restore (auto-retries WITH restore if the build fails)
#   -Parallel <n>        = MSBuild /m:<n> parallel nodes (verified: dotnet build forwards /m on this SDK)
#   -SkipDocumentation   = -p:GenerateDocumentationFile=false (Debug skips XML docs by default;
#                          nothing in the Debug loop reads the XML doc files)
#   -Documentation       = force XML docs back on (overrides the Debug default)
#
# Debug builds skip XML documentation generation by default (REQ-VER-046): the csproj sets
# GenerateDocumentationFile=true with NoWarn 1591, and the Debug loop never reads those .xml files.
# Use -Documentation if a tool/debugger needs them.

[CmdletBinding()]
param(
    [string] $Configuration = 'Debug',
    [string] $Platform = 'x64',
    [switch] $SkipStop,
    [switch] $NoRestore,
    [int] $Parallel = 0,
    [switch] $SkipDocumentation,
    [switch] $Documentation,
    [switch] $Fast
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. "$PSScriptRoot/ChurchPresenter.Paths.ps1"

$paths = Get-ChurchPresenterProjectPaths

if ($Fast) {
    $NoRestore = $true
    if ($Parallel -eq 0) { $Parallel = 4 }
    $SkipDocumentation = $true
}

if (-not $SkipStop) {
    & "$PSScriptRoot/Stop-ChurchPresenter.ps1"
}

$skipDocs = -not $Documentation -and ($SkipDocumentation -or $Configuration -eq 'Debug')

function New-BuildArgs {
    param(
        [bool] $WithRestore,
        [bool] $WithParallel
    )
    $args = @(
        'build',
        $paths.ProjectFile,
        '-c', $Configuration,
        "-p:Platform=$Platform",
        '--nologo'
    )
    if (-not $WithRestore) { $args += '--no-restore' }
    if ($WithParallel -and $Parallel -gt 1) { $args += "/m:$Parallel" }
    if ($skipDocs) { $args += '-p:GenerateDocumentationFile=false' }
    return ,$args
}

function Invoke-DotNetBuild {
    param([string[]] $BuildArgs)

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    Write-Host "dotnet $($BuildArgs -join ' ')"
    # Out-Host keeps dotnet's output on the console and OUT of this function's
    # success stream; otherwise $first below becomes [build lines...] + dict and
    # .exitCode fails under Set-StrictMode. $LASTEXITCODE survives the pipeline.
    dotnet @BuildArgs | Out-Host
    $exit = $LASTEXITCODE
    $sw.Stop()
    return [ordered]@{
        exitCode = $exit
        seconds  = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
    }
}

Write-Host "Building ChurchPresenter ($Configuration|$Platform)..."

$buildArgs = New-BuildArgs -WithRestore (-not $NoRestore) -WithParallel $true
$retries = @()
$first = Invoke-DotNetBuild -BuildArgs $buildArgs
$result = $first

if ($first.exitCode -ne 0) {
    if ($NoRestore) {
        # An asset file may be stale after a csproj or package change; never skip restore silently.
        Write-Host "Build failed with --no-restore (exit $($first.exitCode)); retrying once WITH restore..." -ForegroundColor Yellow
        $retries += 'with-restore'
        $result = Invoke-DotNetBuild -BuildArgs (New-BuildArgs -WithRestore $true -WithParallel $true)
    }

    if ($result.exitCode -ne 0 -and $Parallel -gt 1) {
        # A parallel-build node failure can be transient; retry once without /m.
        Write-Host "Build failed with /m:$Parallel (exit $($result.exitCode)); retrying once without parallel nodes..." -ForegroundColor Yellow
        $retries += 'without-parallel'
        $result = Invoke-DotNetBuild -BuildArgs (New-BuildArgs -WithRestore (-not $NoRestore) -WithParallel $false)
    }
}

if ($result.exitCode -ne 0) {
    throw "dotnet build failed with exit code $($result.exitCode)"
}

$appXPath = Get-ChurchPresenterAppXPath -Configuration $Configuration -Platform $Platform
Write-Host "Build succeeded in $($result.seconds)s. AppX layout: $appXPath"

$manifestPath = Write-AgentRunManifest @{
    phase         = 'built'
    appXPath      = $appXPath
    manifest      = $paths.Manifest
    configuration = $Configuration
    platform      = $Platform
    seconds       = $result.seconds
    fast          = [bool]$Fast
    noRestore     = [bool]$NoRestore
    parallel      = $Parallel
    skipDocs      = $skipDocs
    retries       = $retries
    msbuildArgs   = (New-BuildArgs -WithRestore (-not $NoRestore) -WithParallel $true) -join ' '
}

Write-Host "Wrote $manifestPath"