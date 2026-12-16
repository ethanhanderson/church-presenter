# ChurchPresenter skeleton

This project has no prose spec. The code skeleton is the source of truth:

- `REPO_MAP.md`: product intent, capability → folder → file → public symbols, data flow, and the test map.
- `INVARIANTS.md`: cross-module rules, each with its participants and its check.
- `CAVEATS.md`: gaps between code and target, target type shapes, and open owner decisions.
- `schemas/`: JSON Schema for the content-root and package file formats.
- `Requires:` / `Ensures:` lines in doc comments: the contract of one member.

Do not create a `spec/`, `docs/`, design, plan, or ADR file. Put intent in code and in the records above.

## Before you change code

1. Find the capability and its files in `REPO_MAP.md`.
2. Read the contracts on the members you change, and the invariants they cite (`See I12.`).
3. Read the caveats they cite (`Gap: C105.`). A `Gap` line means the code does not meet that contract yet. The contract is the target.

## While you change code

- If the change adds or reshapes a module, public type, file format, or data flow: change the types, signatures, contracts, and records first, in the same change. A file format change also updates `schemas/` and the schema tests in `tests/ChurchPresenter.App.Tests/Schemas/`.
- When you close a gap: remove the test `Skip`, remove the `Gap:` line, and delete the caveat in the same change.
- Do not remove the `Skip` from the C200 test before the objectRef cycle fix. The recursion stops the test host.
- A stub throws `NotImplementedException` and is not in DI. When you implement a stub, register it in `apps/windows/ChurchPresenter/Hosting/`.
- Test names carry old requirement ids (`LIB-060`, `OBJ-016`, `MED-050`). They are labels only. No spec exists to look them up in.

## Rules that agents break most often

- Live layer payloads freeze at take-live. Document, content, theme, and media edits never replace program output (I10, I9, I73).
- The host expresses intent only through `ICueDispatcher`. Views, view models, and controls never touch `CuePipelineRuntime` or `LayerRouter` (I9, I11, I3).
- `ChurchPresenter.Application` never references `Microsoft.UI` (I2). Project direction is Core ← Application ← host (I131).
- No SongSelect, CCLI reporting, Planning Center, MultiTracks, ProContent, Resi, Syphon, licensing, seats, or activation (I8).
- The daily store is unpacked JSON folders (`Presentations/{title}/manifest.json`, `slides.json`, `arrangement.json`). You may edit content-root JSON directly; the running app watches it. ZIP packages are for export and import only. Import of text, `.pptx`, and ProPresenter files is one-way (I90).

## Verifiers

`tests/ChurchPresenter.App.Tests/Structure/` fails the build on new violations of I2, I3, I4, I8, I9, I130 (XML hardening), I131, and I132 (cyclomatic complexity 10 or less). Area verifiers live next to their area tests. Old violations are in explicit baselines.

- Do not add an entry to a baseline to make a test pass. Fix the code.
- The complexity baseline (`Structure/complexity-baseline.txt`) may only shrink. Regenerate it with `CP_WRITE_COMPLEXITY_BASELINE=1` only after a change lowers a baselined value.

## Tests and build

1. Run the tests that `REPO_MAP.md` maps to the files you changed.
2. Before you finish, run `dotnet test tests/ChurchPresenter.App.Tests -p:Platform=x64` and `dotnet test tests/ChurchPresenter.Core.Tests -p:Platform=x64`.
3. For host changes, build with `dotnet build apps/windows/ChurchPresenter/ChurchPresenter.csproj -c Debug -p:Platform=x64`. Then follow `.opencode/rules/windows-build-verification.md`.

Use the `churchpresenter-glossary` skill for product terms.

## General skeleton guardrails

- Do not write a function body before the skeleton type-checks. For a new system or a large change, get the owner's approval of the skeleton before you write bodies.
- Do not add a structural rule (pattern, layer, database, framework) without a stated reason. Provide it as code and back it with a test or verifier, not as prose only.
- Do not mock the unit under test, or the file system in a content-store test. Use a temp content root.
- Do not change a test to make it pass unless the test is wrong. If you change one, say so.
- If the skeleton is wrong, stop and propose the skeleton change. Do not work around it.
- Keep each function at cyclomatic complexity 10 or less.
