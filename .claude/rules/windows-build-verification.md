---
paths:
  - "apps/windows/**"
  - "scripts/windows/**"
---
# ChurchPresenter Packaged Verification (only agent workflow)

**Skill (read first):** `.agents/skills/winapp-mcp-winui/SKILL.md`  
**Official docs:** `.agents/skills/winapp-mcp-winui/references/official-guidance.md`  
**Scripts:** `scripts/windows/Invoke-AgentE2EVerification.ps1`

There is **no alternate** agent verification path for the packaged WinUI app. Do not use Visual Studio F5, MCP `launch_app` on `ChurchPresenter.exe`, or a raw unpackaged exe. Prefer the scripts over `dotnet run` even though `Microsoft.Windows.SDK.BuildTools.WinApp` makes `dotnet run` identity-aware.

## When this rule applies

**Packaged build and relaunch** when **any** of these is true:

1. **Big refactor** under `apps/windows/**` (output engine, pipeline, routing, packaging, startup, shell navigation)
2. **New feature** or behavior change that needs compile or runtime verification
3. **User asks** to test, verify, run, or check the app
4. **Substantive WinUI/host change** you are about to mark complete

**Skip** for comment-only, docs-only, or isolated Core/Application edits with no WinUI impact (unit tests may suffice).

## Drive the app to prove a change works

Unit tests guard logic, data, file formats, and invariants. They do not prove that a feature works in the app. After a behavior change, **drive the running app and confirm the change works** before you say it is done. Do not add a unit test only to stand in for that check.

| Change | Check in the running app |
|---------|------------------|
| Behavior: flows, commands, playback, routing, dialogs, settings | Drive the flow end to end and confirm the result (UI state, output window, files written) |
| Crash or fail-fast | Reproduce it, then confirm the fix with the same steps |
| Visual only: layout, styling, spacing | Relaunch, open the view, capture a screenshot, and read it. The user still reviews design |
| Docs, comments, or Core/Application code with no host effect | Unit tests are enough |

Tools to drive the app (any one is fine; use what your agent has):

- The first-party **`winapp ui`** CLI through `Invoke-WinAppUi.ps1` and `Invoke-UISmokeTest.ps1`.
- **WinApp MCP** (`winapp` server, `winapp-mcp`), configured in `.cursor/mcp.json` and `opencode.json`.
- The agent's own computer-use or desktop-control tool, when it has one.

Attach to the app that `winapp run` started (PID in `.agent-logs/last-run.json`). Launch only through the scripts below.

## Iteration loop (required while changing the app)

| Step | Required? | Notes |
|------|-----------|-------|
| Stop running app | Before **build** or **relaunch** | `Stop-ChurchPresenter.ps1` — unlocks `AppX` |
| Packaged rebuild | **When needed** | Skip only if a **successful** packaged build ran **after your latest edits** |
| Relaunch (`winapp run`) | **Default** after substantive `apps/windows/**` (or host-affecting Application/Core) edits | Includes UI/layout/styling. **Required** before you drive the app |
| Scripted UI smoke (`-SmokeTest`) | **After substantive changes** (see completion bar) | CLI-only `winapp ui` round-trip → `.agent-logs/ui-smoke-last.json`. Never hard-fails on editor-state |
| Drive the changed feature | **After every behavior change** | `winapp ui`, WinApp MCP, or computer use on the fresh `last-run.json` PID |

```powershell
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -Fast                # skip tests + fast build + relaunch (small changes)
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -Fast -SmokeTest     # + scripted UI smoke
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -SkipTests -SkipBuild # relaunch only
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -AutoDiagnose        # on launch failure: DebugOutput capture + crash-marker grep
```

`-Fast` = skip unit tests + fast build (`--no-restore`, `/m:<cpus>`, docs skipped) + relaunch — the default loop for small changes. `-SmokeTest` and `-AutoDiagnose` are separate gated flags. Rule-to-script map: the `Verification process` section of `REPO_MAP.md`.

## Required steps

### 1. Orchestrate

```powershell
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -InstallWinAppCli
```

Install once: `winget install Microsoft.winappcli --source winget` (public preview).

### 2. Drive the UI (when the task needs it)

Relaunch first, then `.agent-logs/last-run.json` → `mcpAttachArgs.pid` → `attach_to_pid`, **or** `pwsh -File scripts/windows/Invoke-WinAppUi.ps1 inspect --interactive`, **or** your computer-use tool on the window titled `Church Presenter`. Stills: `Capture-ChurchPresenterScreenshot.ps1` (official WGC), then Read the PNG; a computer-use screenshot is also fine. Flows: `.agents/skills/winapp-mcp-winui/references/churchpresenter-ui-flows.md`

### 3. Logs and crash stacks

`--debug-output` is a **real debugger** (cannot combine with `--detach`; cannot also attach Visual Studio). MCP and `winapp ui` are UIA clients and may attach.

```powershell
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput -Symbols   # 0xC000027B / native fail-fast
```

## Forbidden (agent path)

| Do not use | Why |
|------------|-----|
| `dotnet run` on `ChurchPresenter.csproj` | Officially identity-aware via WinApp NuGet, but skips stop/AppX unlock, `last-run.json`, and `--detach` |
| `launch_app(ChurchPresenter.exe)` | Starts the raw exe; loose-layout identity is AUMID activation |
| Raw `bin/.../ChurchPresenter.exe` | Same — identity is not on the file path |
| Visual Studio F5 / Debug Installed Package | Human VS workflow; different deploy; locks AppX |
| Kill VS/dotnet/msbuild for AppX locks | Stop `ChurchPresenter` only |

## Troubleshooting

`.agents/skills/winapp-mcp-winui/references/troubleshooting.md`

## Completion bar

Build passes and the app is **relaunched** via `winapp run` on that build. **Before claiming done:**

1. Packaged **build** succeeds after the final code edit (unless docs-only or pure Core with no host impact).
2. App **relaunched** on that build.
3. `-SmokeTest` ran **green** for substantive changes (or documented why skipped) — read `.agent-logs/ui-smoke-last.json`.
4. **Edge cases checked** for the change, as applicable:
   - Empty / freshly created presentation (Editor/Reflow tabs disabled until one is open — smoke must be best-effort, never a hard fail)
   - Round-trip returns (Settings → Show, Media panel toggle, Editor → Show) — asserted, not assumed
   - `ContentDialog`/flyout popup layers (buttons may sit outside the main-window tree)
   - Window was actually observed: `windowOk`/`mainWindowTitle` in `last-run.json`; `Wait-ChurchPresenterMainWindow`
   - Stale-tree re-snapshot (`invalidate_cache`) and fresh PID after any relaunch
   - Multi-instance/PID ambiguity, DPI/display differences when visuals matter
5. **On failure:** `-AutoDiagnose` or `Run-PackagedApp.ps1 -Mode DebugOutput` (add `-Symbols` for `0xC000027B`), findings written under `.agent-logs/`, then fixed and re-run.
6. Every behavior change was confirmed by driving the app (`winapp ui`, WinApp MCP, or computer use), and crash tasks also by DebugOutput logs. Say in the report which steps you ran and what you saw.

Do not make the user ask for a relaunch you should have run. If you made another code edit after relaunching, run the loop again.

Mirrors: `.cursor/rules/windows-build-verification.mdc` (Cursor) and `.opencode/rules/windows-build-verification.md` (OpenCode). Keep the three in step.
