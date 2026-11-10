---
title: ChurchPresenter Verification Process
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-17
owner: ChurchPresenter
tags:
  - process
  - verification
  - winui
---

# Introduction

This process specification defines how agents verify ChurchPresenter on Windows. Unit tests live in `tests/ChurchPresenter.Core.Tests` and `tests/ChurchPresenter.App.Tests`. Rendering budgets use `tests/ChurchPresenter.Rendering.Benchmarks`. Packaged UI uses `scripts/windows/Invoke-AgentE2EVerification.ps1` and related scripts wrapping the **Microsoft winapp CLI** (`winapp run` folder mode), with fast-build flags for iteration and a scripted `winapp ui` smoke test (`Invoke-UISmokeTest.ps1`) for functional verification. Optional UI driving uses official **`winapp ui`** (`Invoke-WinAppUi.ps1`) or third-party **WinApp MCP** attach via `.agent-logs/last-run.json`. Visual stills use **`Capture-ChurchPresenterScreenshot.ps1`** (`winapp ui screenshot`, Windows Graphics Capture), not MCP `take_screenshot*` and not desktop computer-use. Visual Studio F5, MCP `launch_app`, and a raw `ChurchPresenter.exe` are **forbidden** as the agent path. Agents prefer the scripts over `dotnet run` even when `Microsoft.Windows.SDK.BuildTools.WinApp` makes `dotnet run` identity-aware.

## 1. Purpose & Scope

**Purpose.** One verification path so agents do not ship against an old MSIX, an unpackaged EXE, or a stale PID, and so agents can prove behavior in the running app before marking work complete.

**Audience.** Any agent changing Core, Application, or WinUI.

**In scope.** Test projects, traits, spec-id reference-area tests, coverage expectations for runtime (commands, router, packages, scene compiler), performance budgets (warm take-live ~50 ms, first-frame gate, `loopGapMs`), packaged build/launch/stop, `winapp ui` / WinApp MCP attach rules, debug-output logs.

**Out of scope.** macOS verification. Third-party service contract tests. Using WinApp MCP or `winapp ui` for routine visual/layout work unless the user asks or the task is functional/crash-driven.

**Assumptions.** `winget install Microsoft.winappcli --source winget` when CLI is missing (public preview; confirm `winapp --version`). Packaged identity via `winapp run` AUMID activation is required for output windows and display APIs.

## 2. Definitions

| Term | Definition |
|------|------------|
| **Core tests** | `tests/ChurchPresenter.Core.Tests/ChurchPresenter.Core.Tests.csproj` — portable documents, schemas, pure logic. |
| **App tests** | `tests/ChurchPresenter.App.Tests/ChurchPresenter.App.Tests.csproj` — Application runtime, commands, packages, projections. No packaged WinUI required. |
| **Benchmarks** | `tests/ChurchPresenter.Rendering.Benchmarks` — compose/raster/apply budgets. |
| **Packaged app** | Loose-layout / MSIX identity of `ChurchPresenter` via `winapp run` (AUMID activation). |
| **Orchestrator** | `scripts/windows/Invoke-AgentE2EVerification.ps1`. |
| **last-run.json** | `.agent-logs/last-run.json` with `mcpAttachArgs.pid` after Detach or once DebugOutput prints the PID; also `windowOk`, `mainWindowTitle`, and `sourceExeHash` for a Detach launch. |
| **Fast build** | `Build-PackagedApp.ps1 -Fast` (or `-NoRestore -Parallel -SkipDocumentation` individually): `--no-restore` with automatic restore retry, MSBuild `/m:4` parallel nodes, and Debug XML-doc generation disabled. Debug builds skip XML docs by default. |
| **UI smoke test** | `scripts/windows/Invoke-UISmokeTest.ps1` — official `winapp ui` only (no MCP dependency): asserts shell AutomationIds (`ShowSelectorItem`, `EditorSelectorItem`, `SettingsSelectorItem`, `MediaPanelToggleButton`, `AudienceTitleToggle`, `StageTitleToggle`), Settings→Show round-trip, media-panel toggle, final screenshot. Per-check pass/fail JSON to `.agent-logs/ui-smoke-last.json`. |
| **Auto-diagnose** | On packaged-launch failure or main-window timeout, automatically re-run `Run-PackagedApp.ps1 -Mode DebugOutput -CaptureSeconds` and record the log path plus crash-marker grep results so the agent has one place to read. |
| **winapp ui** | Official Microsoft UIA CLI. Wrapper: `scripts/windows/Invoke-WinAppUi.ps1`. |
| **WinApp MCP** | Third-party Cursor UIA tools (`npx winapp-mcp`, server `project-0-church-presenter-winapp`). Attach with `attach_to_pid`, never `launch_app` on `ChurchPresenter.exe`. |
| **Reference-area test** | Test named or trait-tagged with a spec id (`OUT`, `STG`, `AUT`, `ADM`, `REQ-*`) asserting a requirement. |
| **Warm take-live** | Command enqueue → first composed frame on an already-prepared cue/binding; target **~50 ms**. |
| **First-frame gate** | Do not reveal a video slot until the platform reports the item is open/ready. |
| **loopGapMs** | Measured gap at media loop wrap; must be indistinguishable from a normal frame interval (no seek-to-zero). |

## 3. Requirements, Constraints & Guidelines

### Unit and application tests

- **REQ-VER-001**: After Core changes, run `dotnet test tests/ChurchPresenter.Core.Tests/ChurchPresenter.Core.Tests.csproj`.
- **REQ-VER-002**: After Application changes, run `dotnet test tests/ChurchPresenter.App.Tests/ChurchPresenter.App.Tests.csproj`. Core+App may run while the packaged app is open.
- **REQ-VER-003**: Framework: xUnit `[Fact]`/`[Theory]`, FluentAssertions, Moq. AAA. Names: `Method_Scenario_Expected`.
- **REQ-VER-004**: Passing Core+App tests **does not** replace packaged rebuild+relaunch for WinUI/host changes.

### Coverage — runtime (commands, router, packages, scene compiler)

- **REQ-VER-010**: **Commands.** Every `LiveCommand` kind has at least one App test: enqueue → snapshot assertion + non-empty `source` + `correlationId`. Include StageOnly isolation where applicable.
- **REQ-VER-011**: **Router.** LayerRouter tests: slot isolation (slide take does not clear media); Look reroute does not mutate payloads; clear keeps selection; Presentation Media vs embedded media; z-order LiveVideo→Media→Slide→Announcements→Props→Messages→Mask.
- **REQ-VER-012**: **Packages.** Round-trip tests for `.cpres`, `.cplibrary`, `.cpplaylist`, `.cpsupport`: manifest, no `MachineState` in support ZIPs, preview classifications, remapped ids. Daily presentation folders round-trip the same JSON graph as ZIP packages; export folder → `.cpres` → import folder preserves `presentationId`, slides, and arrangement.
- **REQ-VER-012a**: **Content watcher.** Tests SHALL prove external `slides.json` edits publish `PresentationUpdated`, Show/Editor source caches reload, in-app saves suppress duplicate watcher reloads, dirty Editor keeps in-memory edits, and live layer slots are not auto-replaced by watcher events.
- **REQ-VER-012b**: **Async UI safety.** Fire-and-forget thumbnail warm/refresh/reload tasks MUST observe exceptions so they cannot surface as unobserved `TaskScheduler` faults. Recoverable background errors MUST NOT mutate Show status while another shell page is active or while Show deck controls are tearing down during navigation.
- **REQ-VER-013**: **Scene compiler.** Compile stable node ids; theme tokens; Look variant; background-color-above-media diagnostic; compiler does not write live slots. Compile SHALL emit `ScenePaintClass`, object/text shadows, strokes, and live-fill classification per [spec-architecture-slide-objects.md](spec-architecture-slide-objects.md). Tests SHALL prove video fills are not compiled as still-only program output.

### Spec-id reference-area tests

- **REQ-VER-020**: Tests that lock a design requirement use `[Trait("Spec","spec-design-outputs-broadcast")]` (or STG/AUT/ADM/authoring/libraries) **or** a prefix in the method name (`Out_`, `Stg_`, `Aut_`, `Adm_`).
- **REQ-VER-021**: Roadmap phases may add `[Trait("Phase","P03")]`.
- **REQ-VER-022**: Hardware NDI/SDI/MIDI tests use `[Trait("Category","Hardware")]` and must not fail default CI.

### Performance budgets

- **REQ-VER-030**: Warm take-live **~50 ms** from command enqueue to first composed/applied frame for a pre-warmed cue (`MediaTakeLiveLatencyTests` pattern). Fail the test if the warm path cold-opens the decoder.
- **REQ-VER-031**: Cold take: first-frame **gate** — prior payload or fallback remains until ready; no decoder garbage frame.
- **REQ-VER-032**: `loopGapMs` recorded in pipeline timing; tests or benches assert gapless list usage, not `PlaybackPosition = 0` loop.
- **REQ-VER-033**: Timing fields: `prepareTimeMs`, `routeTimeMs`, `composeTimeMs`, `applyTimeMs`, `mediaReadyTimeMs`, `loopGapMs`.
- **REQ-VER-034**: Benchmarks in `ChurchPresenter.Rendering.Benchmarks` for compiler/raster regressions on a fixed slide fixture. `LastMileRasterBenchmarks` SHALL cover compile, presentation-fit, uniform fit, destination vs 2× BGRA working set, paint-run planning, and profile cache keys. `InteractivePaintPreviewBenchmarks` SHALL cover inspector color-flyout CPU: hex format, in-place fill-color mutation, Editor-intent recompile, paint-run planning, and coalescing many ColorChanged samples into one compile+plan per display frame (REQ-SEL-042). Those benches MUST run headless (BenchmarkDotNet, no packaged app, no UIA).
- **REQ-VER-037**: Interactive fill-color preview CPU for a **1-shape** 1920×1080 slide SHALL stay under **1 ms** mean per coalesced display frame (mutate live fill + Editor compile + paint-run plan) on a development desktop, including a 240-sample burst coalesced to 60 frames. Fail a regression that compiles once per ColorChanged sample instead of once per vsync.
- **REQ-VER-035**: Last-mile CPU for a 12-layer lyric fixture (compile + fit + paint-run plan) SHALL stay under **1 ms** on a development desktop. Measured class on .NET 10: compile ~8.5 µs, fit ~0.8 µs, plan ~1.1 µs. Fail a regression that returns full-frame 2× SSAA for AudienceOutput/StagePreview/Preview.
- **REQ-VER-036**: Take-live SHALL resolve the composed frame set **exactly once per command**. `FrameComposer.Compose` is the single canonical resolution; the render engine SHALL NOT independently resolve or persist frames during `Apply`. A counting-resolver regression test SHALL assert exactly one `IRenderFrameResolver.Resolve` per dispatcher take-live (one canonical composed frame set per screen), and the app SHALL NOT retain a write-only frame store with no readers.

### Packaged UI verification

- **REQ-VER-040**: Substantive `apps/windows/**` (or host-affecting Application) changes: **stop → rebuild (if needed) → relaunch** via the orchestrator. Do not leave a pre-change instance running.
- **REQ-VER-041**: Orchestrator: `pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1`. Flags: `-SkipTests` while iterating UI; `-SkipBuild` only if a packaged build already succeeded **after** the latest edits; `-InstallWinAppCli` when needed.
- **REQ-VER-042**: Equivalents: `Stop-ChurchPresenter.ps1` → `Build-PackagedApp.ps1` → `Run-PackagedApp.ps1 -Mode Detach` or `-Mode DebugOutput`. Prefer DebugOutput when hunting errors. Crash/native fail-fast: `-Symbols`.
- **REQ-VER-043**: UI automation: read `.agent-logs/last-run.json` → `attach_to_pid` (WinApp MCP) **or** `Invoke-WinAppUi.ps1` (`winapp ui -a <pid>`). Use for crash repro, functional flows, or when the user asks — not automatic for spacing/color tweaks.
- **REQ-VER-044**: Build gate: `dotnet build apps/windows/ChurchPresenter/ChurchPresenter.csproj -c Debug -p:Platform=x64`. Stop the app first if AppX is locked.
- **REQ-VER-045**: Visual evidence: `Capture-ChurchPresenterScreenshot.ps1` (`winapp ui screenshot`, Windows Graphics Capture). Then Read the PNG. Do not use WinApp MCP `take_screenshot*` as the primary still. Do not replace UIA control with Windows-MCP or Cursor Agent CLI computer-use.
- **REQ-VER-046**: **Fast build.** Iteration builds SHALL support `-Fast` (restore skip with automatic retry, `/m:4` parallel nodes, no Debug XML docs). Debug-container builds SHALL omit `GenerateDocumentationFile` output that nothing reads; `Build-PackagedApp.ps1 -Documentation` re-enables it. Restore SHALL never be skipped silently: any `--no-restore` build that fails re-runs once with restore, and parallel failure re-runs once without `/m`.
- **REQ-VER-047**: **Launch readiness.** After `winapp run --detach --json`, the launcher SHALL wait for the main window (`MainWindowHandle != 0`, default 15 s) and record `windowOk`, `mainWindowTitle`, and `sourceExeHash` (SHA-256 of the built exe) in `last-run.json`. A process that is alive but never shows a window is a startup failure, not a launch.
- **REQ-VER-052**: **Operator window monitor.** Before stopping ChurchPresenter, the stop script SHALL record the monitor that contains the operator window (title `Church Presenter`, not a `Presentation Output` window) in `.agent-logs/window-placement.json`: monitor device name, virtual-screen bounds, and whether the window was maximized. After a Detach or DebugOutput launch shows that window, the launcher SHALL move it back onto the same monitor and, when it was maximized, maximize it there. Match the saved monitor by device name, then by bounds, then by nearest center. If no placement was recorded, or that monitor is gone and no nearest display exists, leave the window where Windows opened it. Do not overwrite a saved placement when the operator window cannot be read. Output windows are not the placement source.
- **REQ-VER-048**: **Auto-diagnose.** The orchestrator flag `-AutoDiagnose` SHALL, on launch failure or window timeout, re-run `Run-PackagedApp.ps1 -Mode DebugOutput -CaptureSeconds`, grep the log for crash markers, and surface the log path and markers in the summary instead of failing with no evidence. `-CaptureSeconds` bounds a DebugOutput capture so agents can get a crash log without waiting for app exit.
- **REQ-VER-049**: **UI smoke test.** `Invoke-UISmokeTest.ps1` SHALL drive the packaged app with official `winapp ui` only: verify UIA connection, main window, shell AutomationId presence, Settings→Show invoke round-trip, media-panel toggle, and a final screenshot; write per-check JSON to `.agent-logs/ui-smoke-last.json`; exit non-zero on any failed check. The orchestrator `-SmokeTest` flag runs it after a successful relaunch. The smoke test is gated (not automatic): agents run it for functional/behavioral tasks, not routine visual tweaks. WinApp MCP remains the complementary tool for deep interactive flows the CLI cannot express cleanly (tree snapshots, typing, dialog internals); CLI-first for repeatable checks, MCP for depth.
- **REQ-VER-050**: **Edge-case checklist.** Before marking functional work complete, the agent SHALL walk the per-area edge-case checklist in `.agents/skills/winapp-mcp-winui/SKILL.md` (dialogs: ESC/ENTER/close-button and focus restore; navigation round-trips; empty states; virtualized lists; persistence across relaunch; crash/quick-cancel paths) and record what was or was not checked in the final summary.
- **REQ-VER-051**: **Rule parity.** OpenCode SHALL mirror the packaged-verification rule at `.opencode/rules/windows-build-verification.md` (OpenCode does not auto-load Cursor `.mdc` rules); both tools bind the same completion bar.

### Forbidden

- **CON-VER-001**: Do not use Visual Studio **F5** / Debug Installed Package as the agent verification path.
- **CON-VER-002**: Do not use `dotnet run` on the WinUI project as the **agent** verification path (no stop/AppX unlock, no `last-run.json`, no `--detach`). Official `dotnet run` via `Microsoft.Windows.SDK.BuildTools.WinApp` is identity-aware but is not the agent contract.
- **CON-VER-003**: Do not MCP `launch_app` on `ChurchPresenter.exe` or start the raw exe. Loose-layout identity is AUMID activation, not the file path.
- **CON-VER-004**: Do not attach MCP to a stale PID. Do not kill `devenv` to unlock AppX; stop ChurchPresenter only.
- **GUD-VER-001**: Relaunch ≠ UI automation. Relaunch by default; attach MCP or `winapp ui` only when the task needs driving the UI.
- **GUD-VER-002**: Keep WinUI trees for investigation/control. Screenshots are evidence, not the driver. Official WGC window capture beats FlaUI GDI and desktop DXGI grabs.
- **PAT-VER-001**: Tests for truth; packaged `winapp run` for host; `winapp ui` / MCP for UIA; `winapp ui screenshot` for stills; `--debug-output` for fail-fast.

## 4. Interfaces & Data Contracts

### OpenCode V2 in WSL

The OpenCode V2 service runs in WSL; Windows build tools, packaged activation, and UI automation run on Windows. Keep the shared checkout on a Windows-mounted drive when using the Windows scripts. Invoke Windows PowerShell with `powershell.exe` (or Windows `pwsh.exe`) and convert absolute WSL paths with `wslpath -w`. Do not resolve Windows npm shell shims as Linux executables: the project WinApp MCP command uses `cmd.exe /d /c npx -y winapp-mcp`. Microsoft Learn connects directly over HTTPS from WSL.

Neither platform runs after-chat hooks; the Cursor `hooks.json` app-organization entries and the OpenCode plugin bridge were removed. Spec freshness is a **before-code** obligation enforced by the centralized `spec-refresh` skill (`.agents/skills/spec-refresh/SKILL.md`) and the per-tool spec-first rules (`.cursor/rules/spec-first.mdc` for Cursor, `.opencode/rules/spec-first.md` for OpenCode). Agents amend the governing `spec-*.md` files as target-state text **ahead of** code edits in the same change; packaged verification still applies once code lands.

### Commands (copy-paste)

```powershell
dotnet test tests/ChurchPresenter.Core.Tests/ChurchPresenter.Core.Tests.csproj --nologo
dotnet test tests/ChurchPresenter.App.Tests/ChurchPresenter.App.Tests.csproj --nologo

pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -SkipTests
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -SkipTests -SkipBuild
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -InstallWinAppCli
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -Fast                    # quick loop: skip tests, fast build, relaunch
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -SkipTests -SmokeTest     # functional task: relaunch + scripted UI smoke
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -SkipTests -AutoDiagnose  # launch failure -> auto DebugOutput capture
pwsh -File scripts/windows/Build-PackagedApp.ps1 -Fast
pwsh -File scripts/windows/Invoke-UISmokeTest.ps1
pwsh -File scripts/windows/Get-DebugDiagnostics.ps1

pwsh -File scripts/windows/Stop-ChurchPresenter.ps1
pwsh -File scripts/windows/Build-PackagedApp.ps1 -SkipStop
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput
pwsh -File scripts/windows/Run-PackagedApp.ps1 -Mode DebugOutput -Symbols
pwsh -File scripts/windows/Invoke-WinAppUi.ps1 inspect --interactive
pwsh -File scripts/windows/Capture-ChurchPresenterScreenshot.ps1
```

Install CLI: `winget install Microsoft.winappcli --source winget`. Official: [winapp CLI](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/), [debugging with package identity](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging), [`winapp ui`](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation).

### last-run.json (logical)

```json
{
  "mcpAttachArgs": { "pid": 12345 }
}
```

MCP: namespace `project-0-church-presenter-winapp`, tool `attach_to_pid`, argument `pid` from that file **after** this launch. Official CLI: `Invoke-WinAppUi.ps1` uses the same PID as `-a`.

### Orchestrator steps (contract)

Stop app → optional Core test → optional App test → optional packaged build (fast-build flags when iterating) → optional `winapp run` → window-ready check + exe hash → optional UI smoke test → write `.agent-logs/last-run.json`; on launch failure and `-AutoDiagnose`, re-run `-Mode DebugOutput -CaptureSeconds` and write the diagnosis (log path + crash markers) to the summary.

### Trait catalog

| Trait key | Example value |
|-----------|----------------|
| Spec | spec-design-outputs-broadcast |
| Phase | P05 |
| Category | Hardware |

### Pipeline timing DTO (tests may read)

`prepareTimeMs`, `routeTimeMs`, `composeTimeMs`, `applyTimeMs`, `mediaReadyTimeMs`, `loopGapMs`, cache tier.

## 5. Acceptance Criteria

- **AC-VER-001**: Given WinUI output-host edits, When the agent finishes, Then a packaged build from those edits has been launched with `winapp run` (unless docs-only).
- **AC-VER-002**: Given a functional Show flow to verify, When UI automation is used, Then attach used `last-run.json` PID from that launch (`attach_to_pid` or `winapp ui -a <pid>`), not `launch_app`.
- **AC-VER-003**: Given a new `LiveCommand` kind, When App tests run, Then a reference-area test covers enqueue → snapshot + source metadata.
- **AC-VER-004**: Given a pre-warmed video cue, When take-live is measured, Then elapsed < 50 ms and decoder cold-open count stays 1 across repeated takes.
- **AC-VER-005**: Given a looping media cue, When `loopGapMs` is observed, Then the implementation uses gapless playback constructs, not seek-to-zero as the loop mechanism.
- **AC-VER-006**: Given `.cpsupport` tests, When the zip is enumerated, Then `MachineState` is absent.
- **AC-VER-007**: Given default CI, When Hardware-trait tests exist, Then they are not required to pass without devices.
- **AC-VER-008**: Given a packaged launch that fails or never shows a window, When `-AutoDiagnose` is set, Then a DebugOutput capture is produced and the summary contains its log path plus crash-marker hits.
- **AC-VER-009**: Given a functional task, When `-SmokeTest` is used, Then `Invoke-UISmokeTest.ps1` reports per-check pass/fail JSON and the shell round-trip completes in the running packaged app.

## 6. Test Automation Strategy

- **Test levels**: Unit (Core, App), Benchmarks, Packaged E2E (agent), optional Hardware.
- **Frameworks**: xUnit, FluentAssertions, Moq; BenchmarkDotNet (or project-standard) for Rendering.Benchmarks.
- **Test data**: Temp content roots; in-memory snapshots; no production church data.
- **CI**: `dotnet test` Core + App on PR. Packaged launch is **agent** workflow; may be optional in CI unless a pipeline already packages.
- **Coverage**: Commands, router, packages, scene compiler as REQ-VER-010–013. Spec-id traits on design locks.
- **Performance**: REQ-VER-030–034. Do not “fix” a budget by skipping first-frame gate.

## 7. Rationale & Context

Loose-layout identity comes from `winapp run` AUMID activation, not from the exe sitting on disk. MCP `launch_app` and a raw `bin/.../ChurchPresenter.exe` skip that path, so output windows and Windows App Runtime APIs fail (`REGDB_E_CLASSNOTREG`). Visual Studio F5 is a valid human packaging-project workflow but a different deploy than the scripts, so agents must not use it. `dotnet run` on this WinUI project can invoke `winapp run` via `Microsoft.Windows.SDK.BuildTools.WinApp`; agents still use `scripts/windows/` so AppX locks are cleared and `last-run.json` exists for MCP/`winapp ui`.

Warm 50 ms is the production contract: volunteers click on the beat. First-frame gate prevents a flash of the wrong decoder buffer. `loopGapMs` is how walk-in videos embarrass a sanctuary.

Spec-id tests keep design files executable: if z-order or Clear-does-not-deselect regresses, CI should fail before Sunday.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-VER-001**: Microsoft winapp CLI (`Microsoft.winappcli`, public preview) — `winapp run`, `winapp unregister`, `winapp ui`.
- **EXT-VER-002**: Windows App SDK packaged app host.
- **EXT-VER-003**: WinApp MCP (`npx winapp-mcp`, Cursor server `project-0-church-presenter-winapp`) — third-party UIA client, attach-only.

### Third-Party Services

None.

### Infrastructure Dependencies

- **INF-VER-001**: Scripts under `scripts/windows/` (`Capture-ChurchPresenterScreenshot.ps1` for WGC stills).
- **INF-VER-002**: `.agent-logs/` for last-run, debug-output, dumps.

### Data Dependencies

- **DAT-VER-001**: Test fixtures in test projects; spec files under `spec/` for id tags.

### Technology Platform Dependencies

- **PLT-VER-001**: Windows x64 Debug packaged build. .NET SDK for `dotnet test`/`dotnet build`.

### Compliance Dependencies

None.

## 9. Examples & Edge Cases

**Iterate UI layout.** `Stop` → `Build-PackagedApp` (if compiled) → `Run -Mode Detach`. Skip MCP unless the user wants UIA proof.

**Crash 0xC000027B.** `Run-PackagedApp -Mode DebugOutput -Symbols`; read `.dmp` + debug-output log; MCP may attach to reproduce but is not a native debugger.

**AppX lock MSB3026.** Run `Stop-ChurchPresenter.ps1`. If only Visual Studio holds the lock after ChurchPresenter is closed, ask the user to stop debugging — do not kill `devenv`.

**Tests fail, UI still needs relaunch.** Fix tests first (`Invoke-AgentE2EVerification` throws on test failure). Pre-existing failures: `-SkipTests` only with the skill’s documented exception — do not hide new failures.

**Reference-area example.**

```csharp
[Fact]
[Trait("Spec", "spec-design-stage-operator")]
public void ClearSlide_DoesNotChangeSelection() { /* … */ }
```

**Benchmark vs unit.** Unit tests lock the 50 ms warm path with a fake adapter delay; benchmarks lock raster cost. Do not put GPU-timed tests in Core.

**Preview vs program.** Tests must not use operator preview pixel size as `RenderSize` truth.

**Offline Sunday.** App tests can fake `NetworkUnavailable` on NDI endpoints; packaged test unplugs nothing — document manual check in Diagnostics.

**Agent anti-patterns.** `launch_app` or raw exe. Attach a stale `last-run.json` PID. Claim “verified” from unit tests after changing `OutputHosts`. Use `dotnet run` instead of the scripts.

## 10. Validation Criteria

1. Core and App test commands are the unit path; Benchmarks exist for rendering budgets.
2. Orchestrator + Stop/Build/Run/winapp CLI are the UI path. Visual stills use `winapp ui screenshot` (WGC), not MCP `take_screenshot*` and not desktop computer-use.
3. MCP attach is PID from current `last-run.json`; `launch_app` forbidden.
4. F5, MCP `launch_app`, and raw exe forbidden for agents; scripts wrap `winapp run` rather than ad-hoc `dotnet run`.
5. Coverage expectations exist for commands, router, packages, scene compiler.
6. Spec-id / reference-area tests are required for locked design rules.
7. Warm take-live ~50 ms, first-frame gate, and `loopGapMs` are explicit.
8. Relaunch after substantive WinUI work is default completion.
9. Fast-build flags work and never skip restore silently; a Detach launch reports window readiness and an exe hash; relaunch returns the operator window to the monitor it occupied before stop; functional tasks can run the scripted UI smoke test; OpenCode and Cursor rules agree on the completion bar.

## 11. Related Specifications / Further Reading

- [spec-process-implementation-roadmap.md](spec-process-implementation-roadmap.md)
- [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)
- [spec-design-stage-operator.md](spec-design-stage-operator.md)
- [spec-design-automation-control.md](spec-design-automation-control.md)
- [spec-design-administration.md](spec-design-administration.md)
- [spec-architecture-runtime.md](spec-architecture-runtime.md)
- `.cursor/rules/windows-build-verification.mdc`
- `.agents/skills/winapp-mcp-winui/SKILL.md`
- [winapp CLI](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/)
- [Debugging with package identity](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/debugging)
- [`winapp ui`](https://learn.microsoft.com/windows/apps/dev-tools/winapp-cli/ui-automation)
