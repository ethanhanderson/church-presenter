# Spec-first (OpenCode)

ChurchPresenter agents implement against **`spec/`**, not against informal docs or current-code history. This rule is the OpenCode-local enforcement of the centralized `spec-refresh` skill; it is loaded because OpenCode does not auto-load Cursor `.mdc` rules.

## Required before editing app code

When a change touches `apps/**`, `tests/**`, `mcp/**`, or any product behavior:

1. Load the skill: read `.agents/skills/spec-refresh/SKILL.md` (shared with Cursor via `.agents/skills/`).
2. Read `spec/README.md` and the `spec/spec-*.md` files that bind the change.
3. If behavior is missing or conflicts with the specs, amend the governing `spec-*.md` files **first**, in the same change, as target-state text stating what to build and how it must behave.
4. Only then write the code against the amended specs.

## Order contract

- Spec edits land **ahead of** code edits in the same change — never distilled later from a diff.
- If the specs already match the intent, make no spec edits and say the specs are aligned.
- Error message strings, tests, and build/verification contracts may also be spec-bound; keep `spec/spec-process-*.md` current when the verification path changes.

## Non-negotiables

- Treat `spec/` as the only product specification. Do not add a parallel spec or reference tree.
- Native formats only; one-way import of text, `.pptx`, and ProPresenter files.
- No SongSelect, CCLI auto-reporting, Planning Center, MultiTracks, ProContent, Resi, seats, or activation.
- Live layer payloads freeze at take-live. Document edits do not replace program output.
- If a required behavior is unclear from specs, ask the user instead of inventing it.