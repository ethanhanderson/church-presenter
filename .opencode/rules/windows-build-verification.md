# Windows build & verification (OpenCode)

ChurchPresenter agents verify the packaged WinUI app **only** through `scripts/windows/` + the Microsoft winapp CLI. This rule is the OpenCode-local mirror of `.cursor/rules/windows-build-verification.mdc`; OpenCode does not auto-load Cursor `.mdc` files. Skill: `.agents/skills/winapp-mcp-winui/SKILL.md`.

## Non-negotiable launch path

Do **not** use Visual Studio F5 / "Debug Installed Package", MCP `launch_app` on `ChurchPresenter.exe`, or a raw `bin/.../ChurchPresenter.exe`. Prefer the scripts over `dotnet run`: scripts stop the running app first (AppX unlock), write `.agent-logs/last-run.json`, and `--detach` for MCP / `winapp ui`.

## When packaged build + relaunch apply

Apply when **any**: big refactor under `apps/windows/**` (output engine, pipeline, routing, packaging, startup, shell navigation); new feature or behavior change needing compile/runtime verification; user asks to test/verify/run; substantive WinUI/host change about to be marked complete. Skip for comment/docs-only or isolated Core/Application edits with no WinUI impact (unit tests may suffice).

## Fast loop (small changes)

```powershell
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -Fast              # skip tests + fast build + relaunch
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -Fast -SmokeTest   # + scripted UI smoke (winapp ui)
pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1 -SkipTests -SkipBuild  # relaunch only
```

- `-Fast` = skip unit tests + fast build (`--no-restore`, `/m:<cpus>`, docs skipped) + relaunch. Small changes normally use this.
- `-SmokeTest` = after relaunch, run `Invoke-UISmokeTest.ps1` (CLI-only scripted shell round-trip → `.agent-logs/ui-smoke-last.json`). Best-effort checks only never hard-fail on editor state.
- `-AutoDiagnose` = on launch failure, re-run DebugOutput capture and grep crash markers into `.agent-logs/e2e-summary.json` auto-diagnose step.
- Full flag table and rationale: skill Phase 1. Rule-to-script map: the `Verification process` section of `REPO_MAP.md`.

## Drive the app to prove a change works

Unit tests guard logic, data, file formats, and invariants. They do not prove that a feature works in the app. After a behavior change, **drive the running app and confirm the change works** before you say it is done. Do not add a unit test only to stand in for that check. Visual-only changes: relaunch, open the view, capture a screenshot, and read it; the user still reviews design.

| Purpose | Tool |
|---------|------|
| Repeatable scripted smoke after every substantive change | `Invoke-UISmokeTest.ps1` (winapp ui CLI, per-check JSON) |
| Drive the changed feature (behavior, crash repro, multi-step flows) | `Invoke-WinAppUi.ps1` (first-party `winapp ui`), WinApp MCP (`winapp` server in `opencode.json`, `attach_to_pid` from `last-run.json`), or the agent's own computer-use tool |
| Visual stills | `Capture-ChurchPresenterScreenshot.ps1` (official WGC) → **Read** the PNG, or a computer-use screenshot |

MCP is a UIA client, not a debugger. For crashes use `Run-PackagedApp.ps1 -Mode DebugOutput` (`-Symbols` for `0xC000027B`), then `Get-DebugDiagnostics.ps1 -Grep`.

## Completion bar — before claiming done

1. Packaged **build** succeeds after the final code edit.
2. App **relaunched** via `winapp run` on that build (unless docs-only or pure Core with no host impact).
3. `-SmokeTest` ran green (or documented why skipped); read `.agent-logs/ui-smoke-last.json`.
4. Edge cases checked for the change (see checklist in skill: empty/new presentation, disabled tabs, dialog/flyout popup layers, round-trip returns, window observed via `windowOk`, multi-instance PID, DPI/display, stale-tree re-snapshot).
5. On failure: `-AutoDiagnose` or manual DebugOutput capture used; findings written to `.agent-logs/`.
6. Every behavior change was confirmed by driving the app; the report says which steps ran and what you saw.
7. If another code edit happened after relaunch, run the loop again.

Rules are per-tool; Cursor-side rule file (`.mdc`, frontmatter) stays the source: `.cursor/rules/windows-build-verification.mdc`.