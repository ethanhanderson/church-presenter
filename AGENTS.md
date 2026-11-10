# AGENTS

ChurchPresenter is a WinUI 3 / .NET 10 live presentation app. Coding agents implement against **`spec/`**, not against informal docs or current-code history.

## Read first

1. [`spec/README.md`](spec/README.md) — index, locked product decisions, reading order
2. [`spec/spec-architecture-product-model.md`](spec/spec-architecture-product-model.md) — six models; host expresses intent, runtime owns live truth
3. The design + schema specs for the feature you are changing
4. [`spec/spec-process-verification.md`](spec/spec-process-verification.md) — how to prove the change

## Implement spec-first

Before writing app code for a feature, identify the `spec/spec-*.md` files that bind the change. If the behavior is missing or conflicts with existing specs, amend the spec in the same change as the code — as target-state text stating what to build and how it must behave — **ahead of** the code edits, never distilled later from a diff. Load the centralized `spec-refresh` skill (`.agents/skills/spec-refresh/SKILL.md`) and apply the per-tool spec-first rule: `.cursor/rules/spec-first.mdc` (Cursor) or `.opencode/rules/spec-first.md` (OpenCode).

## Non-negotiables

- Daily presentation store is unpacked JSON folders (`Presentations/{title}/manifest.json`, `slides.json`, `arrangement.json`). Agents edit content-root JSON directly; the running app watches the content root and refreshes Show/Editor/settings without replacing live program output. ZIP packages (`.cpres`, `.cplibrary`, `.cpplaylist`, `.cpsupport`) are for export/import only. Import of text, `.pptx`, and ProPresenter files is one-way.
- No SongSelect, CCLI auto-reporting, Planning Center, MultiTracks, ProContent, Resi, seats, or activation.
- `ChurchPresenter.Application` must not reference `Microsoft.UI.*`.
- Live layer payloads freeze at take-live. Document edits do not replace program output.
- Packaged verification via `scripts/windows/` + Microsoft winapp CLI (`winapp run`). Do not use Visual Studio F5, MCP `launch_app`, or a raw `ChurchPresenter.exe` as the agent path. Prefer the scripts over `dotnet run` so the running app is stopped first and `.agent-logs/last-run.json` is written. Substantive changes: `Invoke-AgentE2EVerification.ps1 -Fast -SmokeTest` (scripted `winapp ui` round-trip → `.agent-logs/ui-smoke-last.json`). On failure: `-AutoDiagnose` for `DebugOutput` capture + crash-marker grep into `.agent-logs/e2e-summary.json`. Visual stills: `Capture-ChurchPresenterScreenshot.ps1` (official WGC), then Read the PNG — not WinApp MCP `take_screenshot*`, not Windows-MCP.

## OpenCode V2 / WSL

- Run the OpenCode service in WSL. Windows .NET, WinApp MCP, and packaged verification run on Windows via interop. Setup and checks: [`.opencode/README.md`](.opencode/README.md).
- A service may have a minimal Linux `PATH`. Use `/mnt/c/Windows/System32/cmd.exe` for Windows commands and `/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe` for scripts; convert absolute paths using `wslpath -w`. Do not invoke the Windows npm shell shims as Linux programs.
- Rules are per-tool; OpenCode does not auto-load Cursor rule files. Read applicable rules explicitly: `.opencode/rules/*.md` for OpenCode (`spec-first.md`, `windows-build-verification.md`), and the Cursor topic rules under `.cursor/rules/` (`windows-build-verification.mdc`, `native-app-plain-language.mdc`, `microsoft-learn-docs.mdc`) when their topic applies.
- There are no after-chat hooks on either platform. Spec freshness is a before-code obligation (spec-first rule), and Windows app-organization upkeep runs as part of the work via `.agents/skills/windows-app-organization-maintenance/SKILL.md` — not as post-chat suggestions.

## Glossary

Shared terms: `.agents/skills/churchpresenter-glossary/glossary.md`.
