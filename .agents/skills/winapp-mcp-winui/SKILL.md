---
name: winapp-mcp-winui
description: ChurchPresenter packaged build/launch/debug workflow using Microsoft winapp CLI scripts. Default stop → rebuild (when needed) → relaunch after substantive app changes. Drive the live UI with official `winapp ui` or WinApp MCP only for crash repro, functional testing, or agent-driven interaction — not routine UI/design unless the user asks. Do not use Visual Studio F5, MCP launch_app, or a raw ChurchPresenter.exe for verification.
---

# ChurchPresenter packaged verification (winapp CLI + optional UI automation)

**This is the only supported agent workflow** for building, launching, and logging the packaged WinUI app.

The **Microsoft winapp CLI is in public preview**. Features can change; run `winapp --version` and `winapp --help` on this machine (repo scripts were verified against **0.3.2**).

| Layer | Tool | When |
|-------|------|------|
| Build / stop / launch / logs | `scripts/windows/*.ps1` wrapping **Microsoft winapp CLI** (`winapp run`) | Compile gate; runtime verification; crash debugging |
| Official UI automation | **`winapp ui`** via `Invoke-WinAppUi.ps1` | Inspect, invoke, wait-for on the launched PID |
| Visual evidence | **`Capture-ChurchPresenterScreenshot.ps1`** (`winapp ui screenshot`, WGC) | Window/element PNG. Then **Read** the file. Not WinApp MCP `take_screenshot`. |
| Cursor UI automation | **WinApp MCP** (`project-0-church-presenter-winapp`, `npx winapp-mcp`) | Trees, invoke, wait. Third-party UIA client — **not** a debugger, **not** the screenshot path |

**Rule:** `.cursor/rules/windows-build-verification.mdc`

**Official Microsoft Learn**

- [winapp CLI overview](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/)
- [CLI usage (`run`, `unregister`, `ui`)](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/usage)
- [Debugging with package identity](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging)
- [UI Automation (`winapp ui`)](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation)
- [.NET guide](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/guides/dotnet)
- [AI-assisted testing](https://learn.microsoft.com/windows/apps/develop/ai-assisted/testing)

Repo detail: `references/official-guidance.md`, `references/winapp-ui.md`, `references/winapp-mcp-tools.md`.

## Stack (accurate)

ChurchPresenter is a **packaged WinUI 3** app (`EnableMsixTooling`, `Package.appxmanifest`). Identity-dependent APIs (output windows, `ApplicationData`, Windows App Runtime) need a **loose-layout package launched via AUMID**, which is what `winapp run` does.

- **Folder-mode `winapp run <build-output>`** is the agent launch path (matches winapp **0.3.2** help: input is a build folder). Scripts pass the **built** `AppxManifest.xml` beside `ChurchPresenter.exe` plus `--executable ChurchPresenter.exe` because the source manifest still has `$targetnametoken$`.
- **`Microsoft.Windows.SDK.BuildTools.WinApp`** is already referenced by the WinUI csproj. Official docs: `dotnet run` then invokes `winapp run` with identity. **Agents still must not use `dotnet run` as verification** — it does not stop the running app (AppX file lock), does not write `.agent-logs/last-run.json`, and does not `--detach` for MCP/`winapp ui`.
- **Visual Studio F5 / Debug Installed App Package** already handles identity for packaging projects ([Microsoft debugging guide](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging)). Humans may use it; **agents must not** — it is a different deploy than the scripts and locks `bin/.../AppX`.
- **MCP `launch_app` on `ChurchPresenter.exe`** and **starting the raw exe** skip AUMID activation. Loose-layout identity is tied to the activation path, not the file. That is the REGDB_E_CLASSNOTREG / early-exit failure.

Learn also documents **project-mode** `winapp run .csproj` and extra `winapp ui` verbs (hover, send-keys, record). Those may appear in a newer CLI than 0.3.2 — check `winapp --help` before using them. Do not call `winapp init` on this repo.

## When agents MUST use winapp scripts (build / launch / logs)

Run packaged build (and launch when runtime matters) when **any** of these apply:

1. **Big refactors** — output engine, pipeline, routing, packaging, startup, navigation shells
2. **Behavior changes** — logic, commands, playback, routing, dialogs, anything that must work at runtime
3. **User explicitly requests** — "test it", "verify", "run the app", "reproduce the crash"
4. **Before marking substantial Windows work complete** — build passes **and** app relaunched on that build (unless docs-only or pure Core with no host impact)

**Skip** for: comment/docs-only edits, or pure Application/Core changes with no WinUI/host impact (unit tests may suffice).

## CLI smoke vs WinApp MCP (best strengths)

Each tool has a sweet spot. Use the right one for the job:

| Purpose | Tool | Notes |
|---------|------|-------|
| **Repeatable scripted smoke** after every substantive change | `Invoke-UISmokeTest.ps1` (`winapp ui` CLI) | Per-check JSON → `.agent-logs/ui-smoke-last.json`. Best-effort: editor checks are presence-only. Never a hard fail for editor state |
| **Crash repro / native fail-fast** diagnostics | `Run-PackagedApp.ps1 -Mode DebugOutput -Symbols` → `Get-DebugDiagnostics.ps1 -Grep` | `-AutoDiagnose` automates this on launch failure |
| **Deep interactive functional testing** | WinApp MCP (`attach_to_pid` from `last-run.json`) or `Invoke-WinAppUi.ps1 inspect --interactive` | MCP is a UIA client, not a debugger; can attach alongside DebugOutput |
| **Visual stills** | `Capture-ChurchPresenterScreenshot.ps1` (official WGC) → **Read** the PNG | `-CaptureScreen` for flyouts/`ContentDialog` overlays (BitBlt; can include occluding windows) |
| **Tree / element inspection** | `winapp ui search`, `get-property`, `invoke` | Prefer `AutomationId` over visible name |

**CLI `winapp ui`** wins for repeatable scripted checks (smoke, round-trip, AutomationId presence) — no framework dependency, JSON output, deterministic. **WinApp MCP** wins for interactive multi-step flows the agent drives in real time — `get_snapshot`, `find_elements`, `invoke_element` in a conversation loop. **Do not** mix the two in the same verification step without a fresh PID (MCP attach after `winapp ui` invoke is fine if no relaunch occurred).

## Relaunch vs `winapp ui` vs WinApp MCP

| | **Relaunch (`winapp run`)** | **`winapp ui` / WinApp MCP** |
|---|---------------------------|------------------------------|
| **Purpose** | Load the latest packaged binary for user review | Agent drives or observes the live UI |
| **Default** | **Yes** after substantive app edits (including UI/layout/styling) | **No** — only when the task needs it |
| **Skip when** | Docs/comments only; pure Core with no host impact | Routine visual/design work (user reviews in the app) |

**UI/design work:** build + **relaunch**; automate only if the user asks or a functional regression is in scope.

Prefer **WinApp MCP** when already in Cursor tool-calling for **trees and input**. Prefer **`Invoke-WinAppUi.ps1`** for official inspect/invoke. Prefer **`Capture-ChurchPresenterScreenshot.ps1`** for stills. All target the PID in `.agent-logs/last-run.json`.

## When to automate the UI (task-by-task)

| **Use MCP or `winapp ui`** | **Usually skip** |
|----------------------------|------------------|
| Reproducing or diagnosing a **crash** / native fail-fast | **UI redesign** — layout, styling, spacing, theme tweaks |
| **Functional** testing — take-live, transport, clear layers, settings, dialogs | Visual polish the user will review themselves |
| Multi-step operator flows the agent must **execute** in-app | Design iteration ("make this panel cleaner") |
| User asks to automate, test, or verify in the running app | |

Functional flows: `references/churchpresenter-ui-flows.md`.

## Iteration loop — rebuild + relaunch on every app change

**Always (when building or relaunching):**

1. `Stop-ChurchPresenter.ps1` before packaged build or `winapp run`
2. **Relaunch** after substantive edits — **default**, including UI/layout/styling
3. Attach MCP / `winapp ui` only when needed — never against a PID from before your latest relaunch

**Rebuild when needed:** `Build-PackagedApp.ps1` (or orchestrator without `-SkipBuild`) after edits that should affect the running app. **`-SkipBuild` only** when a packaged build already **succeeded after your most recent edits**.

| Goal | Command |
|------|---------|
| Fast loop: skip tests + fast build + relaunch | `Invoke-AgentE2EVerification.ps1 -Fast` |
| Fast loop + scripted UI smoke | `Invoke-AgentE2EVerification.ps1 -Fast -SmokeTest` |
| Rebuild + relaunch + skip unit tests | `Invoke-AgentE2EVerification.ps1 -SkipTests` |
| Relaunch only (build already current) | `Invoke-AgentE2EVerification.ps1 -SkipTests -SkipBuild` |
| Launch failed → auto-diagnose (DebugOutput + crash-marker grep) | `Invoke-AgentE2EVerification.ps1 -AutoDiagnose` |
| Logs while iterating | `Stop-ChurchPresenter.ps1` then `Run-PackagedApp.ps1 -Mode DebugOutput` |
| Official inspect after detach launch | `Invoke-WinAppUi.ps1 inspect --interactive` |

```powershell
pwsh -File scripts/windows/Stop-ChurchPresenter.ps1
pwsh -File scripts/windows/Build-PackagedApp.ps1 -SkipStop   # skip if already built since your last edit
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode Detach
```

After each relaunch, read **fresh** `last-run.json` before attach. Do not end the turn at "build succeeded" while an old instance is still running.

## Phase 0 — Prerequisites

```powershell
winget install Microsoft.winappcli --source winget
# or: pwsh -File scripts/windows/Install-WinAppCli.ps1
# upgrade later: pwsh -File scripts/windows/Install-WinAppCli.ps1 -Upgrade
winapp --version
```

Developer Mode is required for `winapp run` registration (`0x800704EC` if disabled). See `references/troubleshooting.md`.

## Phase 1 — Orchestrated verification

```powershell
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -InstallWinAppCli
```

Stops `ChurchPresenter` → Core + App `dotnet test` → packaged `dotnet build` → `winapp run --detach --json` → `.agent-logs/last-run.json`.

| Flag | Use |
|------|-----|
| `-SkipTests` | Iteration when tests already passed this session |
| `-SkipBuild` | Relaunch only after a successful packaged build of the latest edits |
| `-SkipLaunch` | Build/test only — **not** for completing substantive app or UI edits |
| `-CleanAppData` | `winapp run --clean` — reset package LocalState |
| `-InstallWinAppCli` | Install CLI when missing |
| `-Fast` | **Skip unit tests + fast build** (`--no-restore`, `/m:<cpus>`, docs skipped) + relaunch — default loop for small changes |
| `-SmokeTest` | After relaunch, run `Invoke-UISmokeTest.ps1` (scripted CLI round-trip → `.agent-logs/ui-smoke-last.json`). Best-effort: never hard-fail on editor state |
| `-AutoDiagnose` | On launch failure, re-run `DebugOutput` capture and grep crash markers into auto-diagnose step in `.agent-logs/e2e-summary.json` |

Example fast loop:

```powershell
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -Fast -SmokeTest -AutoDiagnose
```

Rule-to-script map: the `Verification process` section of `REPO_MAP.md`.

## Phase 2 — Drive the UI (only when the task needs it)

**Forbidden launch paths:**

- `dotnet run --project apps/windows/ChurchPresenter/...` (agent path; use scripts)
- MCP `launch_app` on `ChurchPresenter.exe`
- Visual Studio F5 / "Debug Installed App Package" as the agent path
- Running the raw `.exe` from `bin/...` without `winapp run`

**Attach (MCP):**

1. Relaunch (`Run-PackagedApp.ps1 -Mode Detach` or orchestrator without `-SkipLaunch`)
2. Read `.agent-logs/last-run.json` → `mcpAttachArgs.pid`
3. `attach_to_pid` with `{"pid": <number>}` on server `project-0-church-presenter-winapp`
4. `get_snapshot` (`maxDepth` 3–4). If `wait_for_input_idle` returns NotImplemented, skip it
5. Scenarios: `references/churchpresenter-ui-flows.md`

**Official CLI equivalent:**

```powershell
pwsh -File scripts/windows/Invoke-WinAppUi.ps1 inspect --interactive
pwsh -File scripts/windows/Invoke-WinAppUi.ps1 invoke ShowSelectorItem
pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1
```

`invoke` tries Invoke → Toggle → **SelectionItem** → ExpandCollapse — use it for `SelectorBar` tabs, same as MCP `invoke_element`.

**Screenshots:** do **not** use WinApp MCP `take_screenshot` / `take_screenshot_optimized` as the primary still. Those FlaUI/GDI captures often come back black, empty, or the wrong HWND (Cursor instead of Church Presenter). Official `winapp ui screenshot` uses **Windows.Graphics.Capture** (DWM-composited window, works while occluded). After the script prints a `path`, **Read that PNG**. Use `-CaptureScreen` only for flyouts/`ContentDialog` overlays (BitBlt of the screen; needs an unlocked desktop; can include occluding windows). Do **not** switch the whole session to Windows-MCP or Cursor Agent CLI computer-use — those are desktop DXGI/click tools and drop WinUI AutomationIds. Cursor CLI `--computer-use` is not a Windows desktop-session feature.

## Phase 3 — Debug-output capture (use this by default when hunting errors)

`--debug-output` attaches **winapp as the process debugger** ([official limitation](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging#scenario-e-capture-debug-output-and-crash-diagnostics)): you cannot also attach Visual Studio, VS Code, or WinDbg. **MCP and `winapp ui` are not debuggers** and may still attach.

`--detach` **cannot** be combined with `--debug-output`. The script streams the log, writes `last-run.json` when it sees the PID, and keeps recording until the app exits.

```powershell
pwsh -File scripts/windows/Stop-ChurchPresenter.ps1
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput
```

For a crash, especially native fail-fast `RoFailFast 0xC000027B` (exit `3221226107`) that bypasses managed handlers, **always** add `-Symbols` so winapp downloads PDBs and runs WinUI stowed-exception triage:

```powershell
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput -Symbols
```

First symbol download can take minutes. Dumps land under `%LocalAppData%\Temp\winapp-dumps\`.

## Phase 4 — Cleanup (optional)

```powershell
pwsh -File scripts/windows/Stop-ChurchPresenter.ps1
pwsh -File scripts/windows/Unregister-PackagedApp.ps1
```

Conflicting identity (`0x80073CFB`): `Unregister-PackagedApp.ps1 -Force`.

## Script reference

| Script | Purpose |
|--------|---------|
| `Invoke-AgentE2EVerification.ps1` | Tests + packaged build + `winapp run --detach --json`; `-Fast/-SmokeTest/-AutoDiagnose` |
| `Build-PackagedApp.ps1` | `dotnet build` x64 Debug; `-Fast/-NoRestore/-Parallel/-SkipDocumentation` |
| `Run-PackagedApp.ps1` | Folder-mode `winapp run` with built `AppxManifest.xml`. Modes: Detach, DebugOutput, Foreground, NoLaunch. Window check by default (`-WindowTimeoutSeconds`, `-NoWindowCheck`); `-CaptureSeconds` bounded DebugOutput capture |
| `Invoke-UISmokeTest.ps1` | Scripted UI smoke (`winapp ui`): resolve PID, connect, shell AutomationIds, Settings→Show round-trip, media toggle, deep-editor (best-effort), screenshot, alive → `.agent-logs/ui-smoke-last.json` |
| `Get-DebugDiagnostics.ps1` | List/list-tail debug-output logs + dump files; grep crash markers (`-Grep` regex, default pattern); `-Json` |
| `Invoke-WinAppUi.ps1` | Official `winapp ui` targeting last-run PID |
| `Capture-ChurchPresenterScreenshot.ps1` | Official `winapp ui screenshot` (WGC) → `.agent-logs/ui-*.png` |
| `Stop-ChurchPresenter.ps1` | Close app before build |
| `Install-WinAppCli.ps1` | `winget install Microsoft.winappcli` (`-Upgrade` to update) |
| `Unregister-PackagedApp.ps1` | `winapp unregister --manifest Package.appxmanifest` |

## MCP / `winapp ui` patterns

Prefer **`AutomationId`** over visible name. Ground truth: UIA tree + `Capture-ChurchPresenterScreenshot.ps1` PNG + `.xaml`. The user may be using the same app — re-snapshot after surprises.

WinUI: `SelectorBar` tabs need **invoke/SelectionItem**, not a plain click. `ContentDialog` buttons often live in a popup layer. WinUI 3 `RichEditBox` cannot be written with UIA `set-value` — use key input (`winapp ui send-keys --via send-input` when the CLI has it, else MCP `type_text` / `press_key`).

## Stable AutomationIds (shell)

`ShowSelectorItem`, `EditorSelectorItem`, `SettingsSelectorItem`, `MediaPanelToggleButton`, `AudienceTitleToggle`, `StageTitleToggle`

Add `AutomationProperties.AutomationId` in XAML for any new agent-tested control.

## Before claiming done — edge-case checklist

Run the applicable ones for the change (they map to the completion bar in `.cursor/rules/windows-build-verification.mdc`):

- [ ] Empty / freshly created presentation — Editor/Reflow tabs are **disabled** until a presentation is open; smoke/editor checks are **best-effort**, never a hard fail
- [ ] Round-trip returns asserted, not assumed: Settings → Show, Media panel toggle, Editor → Show (return confirmed via `MediaPanelToggleButton` presence or Show surface)
- [ ] `ContentDialog` / flyout popup layers — buttons may sit outside the main-window UIA tree (use `-CaptureScreen` stills, `press_key RETURN/ESCAPE`)
- [ ] Window actually observed — `windowOk` / `mainWindowTitle` in `last-run.json` (`Wait-ChurchPresenterMainWindow`); `NoWindowCheck` only for deliberate headless runs
- [ ] Fresh PID after any relaunch — never attach MCP / `winapp ui` to a PID from before the last launch
- [ ] Stale UIA tree — `invalidate_cache` / re-`list-windows` after navigation-style actions
- [ ] Multi-instance / PID ambiguity — prefer `-TargetPid` (smoke) / `attach_to_pid` over app-name attach
- [ ] DPI / display differences when visuals or geometry matter (capture at the app's actual DPI)

## Exit criteria

Work is **not complete** until:

1. Relevant tests pass (unless explicitly skipped with reason — `-Fast` implies a documented reason)
2. Packaged **build** succeeds after the final code edit
3. App **relaunched** via `winapp run` on that build (unless docs-only or pure Core with no host impact)
4. **Substantive changes:** `-SmokeTest` ran green (or documented why skipped) — read `.agent-logs/ui-smoke-last.json`
5. **On failure:** `-AutoDiagnose` or DebugOutput capture (`.agent-logs/`) + `Get-DebugDiagnostics.ps1 -Grep` used; findings documented
6. For **functional** or **crash** tasks: behavior confirmed (MCP and/or `winapp ui` and/or `DebugOutput` logs)
7. Failures documented with `DebugOutput` logs and/or screenshots when UI automation or crash debugging was used

If you made another code edit after relaunching, run the loop again before claiming done. OpenCode enforcement: `.opencode/rules/windows-build-verification.md`.
