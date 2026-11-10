# Capture ChurchPresenter visual evidence via official `winapp ui screenshot`.
# Docs: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation
#
# Default path is Windows.Graphics.Capture (DWM-composited window). That is the
# reliable still for this WinUI 3 host - not WinApp MCP take_screenshot (FlaUI/GDI)
# and not a desktop DXGI computer-use grab (those pick up Cursor overlays).
#
# Examples:
#   pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1
#   pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1 -CaptureScreen
#   pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1 -Selector InspectorRotateQuarter
#   pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1 -Focus -Output .agent-logs/editor.png

[CmdletBinding()]
param(
    [string] $Output,
    [string] $Selector,
    [int] $WindowHwnd = 0,
    [switch] $CaptureScreen,
    [switch] $Focus
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Native stderr is captured via 2>&1 below; do not let pwsh 7.3+ re-raise it as a terminating error.
$PSNativeCommandUseErrorActionPreference = $false

. "$PSScriptRoot/ChurchPresenter.Paths.ps1"

Assert-WinAppCli | Out-Null

$paths = Get-ChurchPresenterProjectPaths
$logs = Ensure-AgentLogsDirectory

if ([string]::IsNullOrWhiteSpace($Output)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $Output = Join-Path $logs "ui-$stamp.png"
}
elseif (-not [System.IO.Path]::IsPathRooted($Output)) {
    $Output = Join-Path $paths.RepoRoot $Output
}

$parent = Split-Path -Parent $Output
if ($parent -and -not (Test-Path $parent)) {
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
}

$invoke = @('ui', 'screenshot')
if ($Selector) {
    $invoke += $Selector
}
$invoke += @('--json', '--output', $Output)

if ($WindowHwnd -ne 0) {
    $invoke += @('-w', "$WindowHwnd")
}
else {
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

if ($CaptureScreen) {
    $invoke += '--capture-screen'
}
elseif ($Focus) {
    $invoke += '--focus'
}

Write-Host "winapp $($invoke -join ' ')"
$cliText = & winapp @invoke 2>&1 | Out-String
$exitCode = $LASTEXITCODE
if ($exitCode -ne 0) {
    throw "winapp ui screenshot failed (exit $exitCode).`n$cliText"
}

$cliJson = $null
try {
    $cliJson = ConvertFrom-WinAppJsonOutput -Text $cliText
}
catch {
    Write-Warning $_.Exception.Message
}

$resolvedPath = $Output
if ($cliJson) {
    foreach ($name in @('path', 'output', 'file', 'FilePath', 'screenshot')) {
        $prop = $cliJson.PSObject.Properties[$name]
        if ($prop -and $prop.Value) {
            $candidate = [string]$prop.Value
            if (Test-Path -LiteralPath $candidate) {
                $resolvedPath = $candidate
                break
            }
        }
    }
}

if (-not (Test-Path -LiteralPath $resolvedPath)) {
    throw "Screenshot file was not written to '$resolvedPath'. CLI output:`n$cliText"
}

$file = Get-Item -LiteralPath $resolvedPath
if ($file.Length -lt 256) {
    throw "Screenshot at '$($file.FullName)' is too small ($($file.Length) bytes) to be a valid PNG."
}

$image = [ordered]@{
    width       = $null
    height      = $null
    likelyBlank = $false
}

try {
    Add-Type -AssemblyName System.Drawing
    $stream = [System.IO.File]::Open($file.FullName, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    try {
        $img = [System.Drawing.Image]::FromStream($stream, $false, $false)
        $image.width = $img.Width
        $image.height = $img.Height
        $bmp = New-Object System.Drawing.Bitmap $img
        $img.Dispose()
        # Inset samples: WinUI DWM rounded corners at 0,0 are often black/transparent.
        $insetX = [Math]::Max(8, [int]($bmp.Width * 0.1))
        $insetY = [Math]::Max(8, [int]($bmp.Height * 0.1))
        # Precompute scalars: inside @(...) literals, `- 384, 196` parses as negation of a
        # comma-array (op_Subtraction on Object[]), so never inline a bare subtraction before a comma.
        $wEnd = $bmp.Width - 1
        $hEnd = $bmp.Height - 1
        $points = @(
            @($insetX, $insetY),
            @(($wEnd - $insetX), $insetY),
            @($insetX, ($hEnd - $insetY)),
            @(($wEnd - $insetX), ($hEnd - $insetY)),
            @([int]($bmp.Width / 2), [int]($bmp.Height / 2))
        )
        $maxChannel = 0
        foreach ($pt in $points) {
            $c = $bmp.GetPixel($pt[0], $pt[1])
            foreach ($channel in @($c.R, $c.G, $c.B)) {
                if ($channel -gt $maxChannel) { $maxChannel = $channel }
            }
        }
        $bmp.Dispose()
        $image.likelyBlank = $maxChannel -lt 8
    }
    finally {
        $stream.Dispose()
    }
}
catch {
    Write-Warning "Could not inspect PNG pixels: $($_.Exception.Message)"
}

$mode = 'wgc'
if ($CaptureScreen) {
    $mode = 'screen'
}
elseif ($cliJson) {
    foreach ($name in @('mode', 'captureMode', 'capture_mode')) {
        $prop = $cliJson.PSObject.Properties[$name]
        if ($prop -and $prop.Value) {
            $mode = [string]$prop.Value
            break
        }
    }
}

$result = [ordered]@{
    ok          = -not [bool]$image.likelyBlank
    path        = $file.FullName
    bytes       = $file.Length
    width       = $image.width
    height      = $image.height
    mode        = $mode
    likelyBlank = [bool]$image.likelyBlank
    captureScreen = [bool]$CaptureScreen
    next        = 'Read the PNG with the file Read tool so the image is in context. Keep WinApp MCP / winapp ui inspect for the UIA tree - do not switch control to Windows-MCP or Cursor CLI computer-use.'
    officialDocs = (Get-WinAppOfficialDocs).uiAutomation
}

if ($image.likelyBlank) {
    Write-Warning "Screenshot looks blank/black. Re-run with -Focus, or -CaptureScreen for flyouts/ContentDialog overlays (needs an unlocked desktop)."
}

$result | ConvertTo-Json -Depth 6
if ($image.likelyBlank) {
    exit 2
}
exit 0
