# Packaged verification troubleshooting

Official CLI errors also: [winapp-troubleshoot skill](https://github.com/microsoft/WinAppCli/blob/main/plugins/winapp/skills/winapp-troubleshoot/SKILL.md) and [Debugging with Package Identity](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging).

## winapp CLI not found

```powershell
winget install Microsoft.winappcli --source winget
# or
pwsh -File scripts/windows/Install-WinAppCli.ps1
# later: Install-WinAppCli.ps1 -Upgrade
```

Restart terminal. Verify: `winapp --version` and `winapp --help`. Public preview — flags can change.

## Developer Mode (`0x800704EC`)

`winapp run` / package registration requires Developer Mode. Enable **Settings → Privacy & security → For developers**, then retry.

## Conflicting package (`0x80073CFB`)

Stale development registration. Then:

```powershell
pwsh -File scripts/windows/Unregister-PackagedApp.ps1 -Force
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode Detach
```

## AppX file locked (MSB3026 / MSB3027)

1. `pwsh -File scripts/windows/Stop-ChurchPresenter.ps1`
2. Retry build once.
3. If lock lists **Microsoft Visual Studio** and no `ChurchPresenter` process: ask user to stop debugging in VS — do not kill `devenv`.

## REGDB_E_CLASSNOTREG / app exits within seconds of launch

**Symptom:** `TypeInitializationException` / `COMException REGDB_E_CLASSNOTREG` from Windows App Runtime auto-initialize, or `Run-PackagedApp.ps1` reports the process died within 2s.

Loose-layout identity is **AUMID activation**, not “the exe on disk has identity.”

| Cause | Fix |
|-------|-----|
| MCP `launch_app` or raw `ChurchPresenter.exe` | `Run-PackagedApp.ps1 -Mode Detach` only |
| `winapp run` used source `Package.appxmanifest` (`$targetnametoken$`, no runtime dependency) | Scripts require **built** `AppxManifest.xml` next to the exe. Rebuild. |
| Stale dev registration | `Unregister-PackagedApp.ps1` then relaunch; `-Clean` if LocalState is corrupt |

`dotnet run` on this csproj is identity-aware via `Microsoft.Windows.SDK.BuildTools.WinApp`, but agents still use the scripts (stop + last-run.json + `--detach`).

Capture full stack:

```powershell
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput
```

Read `.agent-logs/debug-output-*.log`.

## winapp run fails — manifest / package

1. Build first: `Build-PackagedApp.ps1`
2. Confirm `AppxManifest.xml` beside `ChurchPresenter.exe` includes a `Microsoft.WindowsAppRuntime.*` `PackageDependency` (version follows the Windows App SDK package, not a hardcoded 1.x string)
3. Do not pass source `Package.appxmanifest` to `winapp run`
4. Stale registration: `Unregister-PackagedApp.ps1`

## `--json` parse errors

winapp may print an update banner before JSON. `Run-PackagedApp.ps1` extracts the `{...}` object. If it still fails, check `winapp --version` and re-run with `-VerboseWinApp`.

## MCP server not found (`server: winapp`)

Cursor exposes WinApp MCP as **`project-0-church-presenter-winapp`** (`.cursor/mcp.json` key is `winapp` → `npx -y winapp-mcp`).

```text
CallMcpTool server=project-0-church-presenter-winapp toolName=attach_to_pid arguments={"pid": <from last-run.json>}
```

Official CLI fallback: `pwsh -File scripts/windows/Invoke-WinAppUi.ps1 inspect --interactive`

## MCP attach finds no process

- Read `.agent-logs/last-run.json` — confirm `pid` and `phase: running` (DebugOutput now writes this when the PID line appears, not only after exit)
- If launch died within 2s, use `DebugOutput`
- `attach_to_pid` parameter is **`pid`** (not `processId`)
- Prefer PID over `attach_to_app` when multiple instances are possible

## Launch failed — auto-diagnose (`windowOk`/`mainWindowTitle`)

`Run-PackagedApp.ps1` waits for a main window by default (`-WindowTimeoutSeconds`, default 15) and records `windowOk` + `mainWindowTitle` + `sourceExeHash` in `last-run.json`. Detach mode **throws** if no main window appears.

- `windowOk: false` or a `Detach` throw → the app started but never presented a window. Re-run with `-AutoDiagnose` (or `-Mode DebugOutput -CaptureSeconds 25`) and `Get-DebugDiagnostics.ps1 -Grep`.
- `-NoWindowCheck` is only for deliberate headless runs (e.g., testing a foreground-only process) — do not use it to hide a window problem.
- `0xC000027B` (WinUI composition fail-fast) needs `-Symbols` to resolve PDBs. Known sensitive path: re-attaching the Show preview while a slide is live on output.

## `wait_for_input_idle` returns NotImplemented

Known WinApp MCP limitation on some WinUI 3 hosts. Fallback: `get_snapshot` maxDepth 3–4, `find_elements`, or `winapp ui inspect`.

## Switching tabs / navigation looks stale

- Top-level tabs are `SelectorBar` → `SelectorBarItem`. Use **`invoke_element`** / `winapp ui invoke` (SelectionItem). Plain click may not select.
- Editor/Reflow are **disabled** until a presentation is open — `read_element` `IsEnabled` first.
- `invalidate_cache` then re-snapshot; confirm with `Capture-ChurchPresenterScreenshot.ps1`.

## Screenshots black, empty, or showing Cursor instead of the app

WinApp MCP `take_screenshot*` uses FlaUI/GDI against a window bitmap. On this WinUI 3 host that often yields a black/empty PNG, a token-crushed crop that hides icons, or the wrong HWND (Cursor). **Do not** “fix” that by switching to Windows-MCP or Cursor Agent CLI computer-use — those DXGI desktop grabs include overlays and lose AutomationId control. Cursor CLI `--computer-use` is for macOS/Linux self-hosted workers, not this Windows desktop session.

```powershell
pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1
pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1 -Focus
pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1 -CaptureScreen
```

Then **Read** the PNG path from JSON. `-CaptureScreen` is BitBlt of the screen (flyouts/`ContentDialog`); needs an unlocked desktop and can include occluding windows.

## A control "isn't showing up" / an action seems to do nothing

1. `Capture-ChurchPresenterScreenshot.ps1` (`-CaptureScreen` for dialogs/flyouts)
2. The page `.xaml` (`x:Name` / `AutomationProperties.AutomationId`)
3. `get_snapshot` / `winapp ui inspect`

`ContentDialog` buttons are often absent from the main-window tree. The user may be clicking in the same app — re-snapshot.

## Capturing logs and crash stacks

```powershell
pwsh -File scripts/windows/Stop-ChurchPresenter.ps1
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput
```

`--debug-output` is a **debugger**. Do not attach Visual Studio at the same time. MCP and `winapp ui` may still attach.

Crash / `0xC000027B`:

```powershell
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput -Symbols
```

First run downloads symbols (minutes). Resolved stack + `.dmp` under `%LocalAppData%\Temp\winapp-dumps\`. If DbgEng downloads are blocked, set `WINAPP_DBGTOOLS_DIR` per Microsoft debugging docs.

## RoFailFast 0xC000027B (composition)

Native fail-fast from a closed/cross-thread `CompositionObject` — no managed exception. Capture with `-Mode DebugOutput -Symbols`. Known sensitive path: re-attaching the Show preview while a slide is live on output.

## Clean state

```powershell
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -CleanAppData
```
