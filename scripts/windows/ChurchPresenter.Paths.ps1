# Shared path and tooling helpers for ChurchPresenter agent E2E scripts.
# Official CLI: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/
# Local CLI is folder-mode `winapp run <build-output>` (verified against winapp 0.3.2).

Set-StrictMode -Version Latest

function Get-RepoRoot {
    $root = Resolve-Path (Join-Path $PSScriptRoot '../..')
    return $root.Path
}

function Get-WinAppMcpServerName {
    # Cursor MCP tool server id (display name in .cursor/mcp.json may still be "winapp").
    return 'project-0-church-presenter-winapp'
}

function Get-WinAppOfficialDocs {
    [ordered]@{
        overview      = 'https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/'
        usage         = 'https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/usage'
        debugging     = 'https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging'
        uiAutomation  = 'https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation'
        dotnetGuide   = 'https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/guides/dotnet'
        aiTesting     = 'https://learn.microsoft.com/windows/apps/develop/ai-assisted/testing'
        github        = 'https://github.com/microsoft/WinAppCli'
        mcpUpstream   = 'https://github.com/floatingbrij/desktop-pilot-mcp/blob/main/DOCUMENTATION.md'
    }
}

function Get-ChurchPresenterProjectPaths {
    $repoRoot = Get-RepoRoot
    [ordered]@{
        RepoRoot      = $repoRoot
        ProjectFile   = Join-Path $repoRoot 'apps/windows/ChurchPresenter/ChurchPresenter.csproj'
        Manifest      = Join-Path $repoRoot 'apps/windows/ChurchPresenter/Package.appxmanifest'
        AgentLogs     = Join-Path $repoRoot '.agent-logs'
        ProcessName   = 'ChurchPresenter'
        Executable    = 'ChurchPresenter.exe'
        Configuration = 'Debug'
        Platform      = 'x64'
    }
}

function Get-ChurchPresenterRunFolder {
    param(
        [string] $Configuration = 'Debug',
        [string] $Platform = 'x64'
    )

    $repoRoot = Get-RepoRoot
    $searchRoot = Join-Path $repoRoot "apps/windows/ChurchPresenter/bin/$Platform/$Configuration"
    if (-not (Test-Path $searchRoot)) {
        throw "Build output not found at '$searchRoot'. Run Build-PackagedApp.ps1 first."
    }

    $exeFiles = @(Get-ChildItem -Path $searchRoot -Recurse -Filter ChurchPresenter.exe -File -ErrorAction SilentlyContinue)
    if (-not $exeFiles) {
        throw "ChurchPresenter.exe not found under '$searchRoot'. Run Build-PackagedApp.ps1 first."
    }

    # Prefer the newest build output; when multiple TFMs exist after an upgrade, avoid launching a stale folder.
    $chosen = $exeFiles | Sort-Object LastWriteTime -Descending | Select-Object -First 1

    return $chosen.Directory.FullName
}

function Get-ChurchPresenterAppXPath {
    param(
        [string] $Configuration = 'Debug',
        [string] $Platform = 'x64'
    )

    return Get-ChurchPresenterRunFolder -Configuration $Configuration -Platform $Platform
}

function Get-ChurchPresenterBuiltManifest {
    param(
        [string] $Configuration = 'Debug',
        [string] $Platform = 'x64'
    )

    $runFolder = Get-ChurchPresenterRunFolder -Configuration $Configuration -Platform $Platform
    $builtManifest = Join-Path $runFolder 'AppxManifest.xml'
    if (Test-Path $builtManifest) {
        return $builtManifest
    }

    throw @"
Built AppxManifest.xml not found at '$builtManifest'.
Run Build-PackagedApp.ps1 first. Do not pass source Package.appxmanifest to ``winapp run``:
it still contains a target-name placeholder and has no Windows App Runtime PackageDependency.
The WinUI/MSIX build writes the resolved manifest next to ChurchPresenter.exe.
"@
}

function Get-WinAppLayoutDirectory {
    $logs = Ensure-AgentLogsDirectory
    $layout = Join-Path $logs 'winapp-layout'
    if (-not (Test-Path $layout)) {
        New-Item -ItemType Directory -Path $layout -Force | Out-Null
    }
    return $layout
}

function Ensure-AgentLogsDirectory {
    $logs = (Get-ChurchPresenterProjectPaths).AgentLogs
    if (-not (Test-Path $logs)) {
        New-Item -ItemType Directory -Path $logs -Force | Out-Null
    }
    return $logs
}

function Get-WinAppCliInfo {
    $winapp = Get-Command winapp -ErrorAction SilentlyContinue
    if (-not $winapp) {
        return $null
    }

    $version = $null
    try {
        $version = (& winapp --version 2>$null | Out-String).Trim()
        if ([string]::IsNullOrWhiteSpace($version)) {
            $version = $null
        }
    }
    catch {
        $version = $null
    }

    [ordered]@{
        Path    = $winapp.Source
        Version = $version
        Docs    = Get-WinAppOfficialDocs
    }
}

function Assert-WinAppCli {
    $info = Get-WinAppCliInfo
    if ($info) {
        $versionLabel = if ($info.Version) { $info.Version } else { 'unknown' }
        Write-Host "winapp CLI $($info.Path) (version $versionLabel)"
        return $info
    }

    throw @"
Microsoft winapp CLI is required but not on PATH.
The CLI is in public preview. Install (once):
  winget install Microsoft.winappcli --source winget
or: pwsh -File scripts/windows/Install-WinAppCli.ps1
Then restart the terminal and re-run.
Docs: https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/
"@
}

function ConvertFrom-WinAppJsonOutput {
    param(
        [Parameter(Mandatory)]
        [AllowEmptyString()]
        [string] $Text
    )

    $trimmed = $Text.Trim()
    if (-not $trimmed) {
        throw 'winapp produced empty output where JSON was expected.'
    }

    try {
        return $trimmed | ConvertFrom-Json
    }
    catch {
        # Daily update banners and progress lines can precede JSON (winapp 0.3.2+).
        $start = $trimmed.IndexOf('{')
        $end = $trimmed.LastIndexOf('}')
        if ($start -ge 0 -and $end -gt $start) {
            $slice = $trimmed.Substring($start, $end - $start + 1)
            try {
                return $slice | ConvertFrom-Json
            }
            catch {
                # fall through
            }
        }

        throw "Could not parse winapp --json output: $trimmed"
    }
}

function ConvertTo-WinAppProcessId {
    param(
        [Parameter(Mandatory)]
        [AllowEmptyString()]
        [string] $Text,

        [object] $JsonObject
    )

    if ($JsonObject) {
        foreach ($name in @('ProcessId', 'pid', 'processId', 'Pid')) {
            $prop = $JsonObject.PSObject.Properties[$name]
            if ($prop -and $prop.Value) {
                return [int]$prop.Value
            }
        }
    }

    foreach ($pattern in @(
            'launched \(PID:\s*(\d+)\)',
            'Process ID:\s*(\d+)',
            'ProcessId:\s*(\d+)',
            '"pid"\s*:\s*(\d+)',
            '\bPID:\s*(\d+)'
        )) {
        $match = [regex]::Match($Text, $pattern, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
        if ($match.Success) {
            return [int]$match.Groups[1].Value
        }
    }

    return $null
}

function Get-WinAppRunIdentity {
    param([object] $JsonObject)

    $aumid = $null
    $family = $null
    $fullName = $null
    if ($JsonObject) {
        foreach ($pair in @(
                @{ Name = 'AUMID'; Target = 'aumid' },
                @{ Name = 'aumid'; Target = 'aumid' },
                @{ Name = 'PackageFamilyName'; Target = 'family' },
                @{ Name = 'packageFamilyName'; Target = 'family' },
                @{ Name = 'PackageFullName'; Target = 'fullName' },
                @{ Name = 'packageFullName'; Target = 'fullName' }
            )) {
            $prop = $JsonObject.PSObject.Properties[$pair.Name]
            if ($prop -and $prop.Value) {
                switch ($pair.Target) {
                    'aumid' { $aumid = [string]$prop.Value }
                    'family' { $family = [string]$prop.Value }
                    'fullName' { $fullName = [string]$prop.Value }
                }
            }
        }
    }

    [ordered]@{
        Aumid             = $aumid
        PackageFamilyName = $family
        PackageFullName   = $fullName
    }
}

function Get-ChurchPresenterLastRunPid {
    $lastRun = Join-Path (Get-ChurchPresenterProjectPaths).AgentLogs 'last-run.json'
    if (Test-Path $lastRun) {
        try {
            $data = Get-Content $lastRun -Raw | ConvertFrom-Json
        }
        catch {
            $data = $null
        }

        if ($data) {
            $attach = $data.PSObject.Properties['mcpAttachArgs']
            if ($attach -and $attach.Value) {
                $pidProp = $attach.Value.PSObject.Properties['pid']
                if ($pidProp -and $pidProp.Value) {
                    return [int]$pidProp.Value
                }
            }

            $pidProp = $data.PSObject.Properties['pid']
            if ($pidProp -and $pidProp.Value) {
                return [int]$pidProp.Value
            }
        }
    }

    $named = @(Get-Process -Name (Get-ChurchPresenterProjectPaths).ProcessName -ErrorAction SilentlyContinue)
    if ($named.Count -eq 1) {
        return [int]$named[0].Id
    }

    return $null
}

function Get-ChurchPresenterExeHash {
    param(
        [string] $Configuration = 'Debug',
        [string] $Platform = 'x64'
    )

    try {
        $runFolder = Get-ChurchPresenterRunFolder -Configuration $Configuration -Platform $Platform
        $exe = Join-Path $runFolder 'ChurchPresenter.exe'
        if (-not (Test-Path -LiteralPath $exe)) { return $null }
        return (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    }
    catch {
        return $null
    }
}

function Wait-ChurchPresenterMainWindow {
    param(
        [Parameter(Mandatory)]
        [int] $ProcessId,
        [int] $TimeoutSeconds = 15
    )

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $deadline = $TimeoutSeconds
    $handle = [IntPtr]::Zero
    $title = $null

    while ($sw.Elapsed.TotalSeconds -lt $deadline) {
        $proc = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
        if (-not $proc) { break }
        if ($proc.MainWindowHandle -ne 0) {
            $handle = $proc.MainWindowHandle
            $title = $proc.MainWindowTitle
            break
        }
        Start-Sleep -Milliseconds 500
    }

    $aliveNow = $null -ne (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue)
    [ordered]@{
        ok             = $handle -ne [IntPtr]::Zero
        windowHandle   = if ($handle -ne [IntPtr]::Zero) { [long]$handle } else { $null }
        title          = $title
        elapsedSeconds = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
        processAlive   = $aliveNow
    }
}

function Get-DebugOutputLogList {
    $logs = Join-Path (Get-ChurchPresenterProjectPaths).AgentLogs 'debug-output-*.log'
    $files = @(Get-ChildItem -Path $logs -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending)
    $result = @()
    foreach ($f in $files) {
        $result += [ordered]@{
            path        = $f.FullName
            bytes       = $f.Length
            modifiedUtc = $f.LastWriteTimeUtc.ToString('o')
        }
    }
    return $result
}

function Get-WinAppDumpList {
    if (-not $env:LOCALAPPDATA) { return @() }
    $dumpRoot = Join-Path $env:LOCALAPPDATA 'Temp\winapp-dumps'
    if (-not (Test-Path -LiteralPath $dumpRoot)) { return @() }

    $files = @(Get-ChildItem -Path $dumpRoot -Recurse -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending)
    $result = @()
    foreach ($f in $files) {
        $result += [ordered]@{
            path        = $f.FullName
            bytes       = $f.Length
            modifiedUtc = $f.LastWriteTimeUtc.ToString('o')
        }
    }
    return $result
}

function Get-DefaultCrashMarkerPattern {
    return 'RoFailFast|0xC000027B|0xC000027b|Unhandled exception|Unhandled Exception|fail-fast|fail fast|Fatal|Exception|error'
}

function Test-CrashMarkerText {
    param(
        [Parameter(Mandatory)]
        [AllowEmptyString()]
        [string] $Text,
        [string] $Pattern
    )

    if ([string]::IsNullOrWhiteSpace($Pattern)) {
        $Pattern = Get-DefaultCrashMarkerPattern
    }

    if ([string]::IsNullOrWhiteSpace($Text)) {
        return @()
    }

    $matches = @([regex]::Matches($Text, $Pattern, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase) |
        ForEach-Object { $_.Value } | Sort-Object -Unique)
    return @($matches)
}

function Write-AgentRunManifest {
    param(
        [hashtable] $Data,
        [string] $Path = ''
    )

    $logs = Ensure-AgentLogsDirectory
    if ([string]::IsNullOrWhiteSpace($Path)) {
        $manifestPath = Join-Path $logs 'last-run.json'
    }
    else {
        $manifestPath = $Path
    }
    $cli = Get-WinAppCliInfo
    $payload = [ordered]@{
        timestampUtc = (Get-Date).ToUniversalTime().ToString('o')
        winappCli    = if ($cli) {
            [ordered]@{
                path    = $cli.Path
                version = $cli.Version
            }
        }
        else { $null }
        officialDocs = Get-WinAppOfficialDocs
    }
    foreach ($key in $Data.Keys) {
        $payload[$key] = $Data[$key]
    }

    $payload | ConvertTo-Json -Depth 8 | Set-Content -Path $manifestPath -Encoding utf8
    return $manifestPath
}
