---
name: spec-refresh
description: Amend ChurchPresenter `spec/` files before writing app code so specs capture durable contracts first. Use at the start of feature work that changes product behavior, runtime contracts, schemas, or WinUI host guidance, or when a user asks to amend spec/ for a planned change.
---

# Spec Refresh (spec-first)

Use this skill when `spec/` must capture durable design decisions, runtime contracts, schemas, or WinUI host guidance. The single entry path is **before code**: amend the governing `spec-*.md` files as target-state text for the change, then implement the code against them (per `AGENTS.md`, "Implement spec-first"). There is no post-change reconciliation hook; if a durable contract shifted, update the spec in the same change **ahead of** the code edit, not after the work is done.

## Workflow

1. Read [`spec/README.md`](../../../spec/README.md) — index, locked product decisions, reading order.
2. Read the spec files that bind the change: architecture, schema, design, and process specs for the feature area.
3. Draft the amendment(s) **before** writing app code, as target-state text stating what to build and how it must behave.
4. Land the spec edits in the same change as the code, ahead of the code edits.
5. If the behavior is missing from or conflicts with existing specs, amend the spec. If specs already match the intent, make no spec edits and report that they are aligned.

## Where contracts belong

- Product, runtime, output, rendering, content, editor, and WinUI host contracts → `spec/spec-architecture-*.md`.
- File formats → `spec/spec-schema-*.md`.
- Operator features → `spec/spec-design-*.md`.
- Build order and verification → `spec/spec-process-*.md`.
- Keep specs target-state and agent-facing. Do not write a session log, changelog, research bibliography, or "what we built" narrative.

## Product alignment

Preserve these invariants:

- Native hosts express intent; `ChurchPresenter.Application` owns production truth.
- No partner APIs (SongSelect, CCLI reporting, Planning Center, MultiTracks, ProContent, Resi), no licensing, no macOS host, no ProPresenter export.
- Live payloads freeze at take-live.
- If a required behavior is unclear from specs, ask the user instead of inventing it.

## Platform documentation sources

- Use Microsoft Learn MCP tools as needed for Windows, WinUI, Windows App SDK, .NET, or C# implementation details.
- Spec edits precede code edits in the same change; no WinUI build is required for spec-only edits.

## Validation

Before implementing code:

- The governing `spec-*.md` files reflect the intended behavior as target-state text.
- Edits are limited to relevant `spec/**` files (and `AGENTS.md` only if the agent entry point must change).
- The final response states which specs were amended, or that the specs were already aligned.