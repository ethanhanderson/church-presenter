---
title: ChurchPresenter Implementation Roadmap
version: 1.0
date_created: 2026-08-30
last_updated: 2026-08-30
owner: ChurchPresenter
tags:
  - process
  - roadmap
  - winui
---

# Introduction

This process specification sequences **target-state** ChurchPresenter work into atomic, agent-executable phases on Windows (WinUI 3 / .NET). **Status: Planned.** No task in this document is completed. Phases are ordered so a church can go live incrementally **without licensing**, **without macOS**, and **without Syphon**. Each phase has a GOAL, TASK table, measurable completion, tests to add, and governing specs.

## 1. Purpose & Scope

**Purpose.** Tell coding agents what to build next, what “done” means, and which specs they must not violate.

**Audience.** Implementation agents working in `apps/windows/**`, `ChurchPresenter.Application`, `ChurchPresenter.Core`, and `tests/**`.

**In scope.** Thirteen dependency-ordered phases from command bus through diagnostics polish. Incremental Sunday-ready slices after phases 3, 6, 7, and 12.

**Out of scope.** External service integrations, seats/activation, macOS hosts, sACN, rewriting history of the current tree. This file does not mark existing code as done.

**Assumptions.** Verification follows [spec-process-verification.md](spec-process-verification.md). Architecture contracts live in `spec-architecture-*.md`.

## 2. Definitions

| Term | Definition |
|------|------------|
| **Phase** | Ordered unit of work with one GOAL. Later phases may assume earlier GOALs. |
| **TASK** | Atomic agent job. Status in this spec is always **Planned**. |
| **Sunday slice** | Subset of the product a church could run a service with, using only local files and local displays. |
| **Governing spec** | Design/architecture/schema spec the phase must satisfy. |
| **Measurable completion** | Observable tests + packaged behavior, not “code exists.” |

## 3. Requirements, Constraints & Guidelines (Phases 1–6)

- **CON-IRD-001**: Do not mark TASK rows completed in this file as part of implementation PRs; the roadmap stays Planned until a human revision.
- **CON-IRD-002**: Do not insert licensing, macOS, or Syphon phases.
- **CON-IRD-003**: Do not implement macOS or Syphon in any phase.
- **GUD-IRD-001**: Prefer vertical slices that leave the Show page operable.
- **PAT-IRD-001**: Each phase adds tests listed under “Tests to add” before claiming the GOAL.

### Phase 1 — Project boundaries, command bus, live snapshot, frozen payloads

**GOAL.** Native host expresses intent; Application owns live truth. `LiveCommand` bus + executor; immutable `LiveSessionSnapshot`; take-live **freezes** prepared cues; `ContentInvalidated` does not mutate live slots.

| ID | TASK | Status |
|----|------|--------|
| P01-T01 | Enforce project boundaries: Core portable, Application runtime (no `Microsoft.UI.*`), WinUI host adapters only | Planned |
| P01-T02 | Implement `LiveCommand` envelope, `Channel` bus, single executor, `ICueDispatcher` | Planned |
| P01-T03 | `LiveSessionSnapshot` with layer slots, selection vs live, correlation ids | Planned |
| P01-T04 | Source cue vs frozen live payload; forbid silent replace on document save | Planned |
| P01-T05 | Command log with source metadata | Planned |

**Measurable completion.** Unit tests: dispatcher is the only WinUI entry; save-while-live keeps old payload; selection ≠ live. No view code-behind calls the pipeline runtime.

**Tests to add.** `LiveCommandBus` serialization; frozen payload; source-newer-than-live flag.

**Governs / governed by.** [spec-architecture-runtime.md](spec-architecture-runtime.md), [spec-design-automation-control.md](spec-design-automation-control.md), [spec-architecture-product-model.md](spec-architecture-product-model.md).

### Phase 2 — `.cpres` round-trip, libraries, playlists, headers/placeholders

**GOAL.** Libraries own presentations; playlists reference occurrences; headers and placeholders exist; native packages round-trip.

| ID | TASK | Status |
|----|------|--------|
| P02-T01 | `.cpres` document/bundle round-trip per schema | Planned |
| P02-T02 | Multi-library catalog; copy/move; delete presentation vs remove occurrence | Planned |
| P02-T03 | Playlists: presentation, media item, header, placeholder; arrangement/destination overrides | Planned |
| P02-T04 | Show sidebar: independent library vs playlist selection | Planned |
| P02-T05 | `.cplibrary` / `.cpplaylist` export-import preview | Planned |

**Measurable completion.** Create library → presentation → playlist with header + placeholder + occurrence; export/import on a clean content root; ids stable, paths remapped.

**Tests to add.** Core Cpres tests; `CollectionPackageService` preview classifications; sidebar selection isolation (App tests).

**Governs.** [spec-design-libraries-playlists.md](spec-design-libraries-playlists.md), [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md), [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md), [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md), [spec-architecture-content.md](spec-architecture-content.md).

### Phase 3 — Scene compiler, slide-layer output window, screen fallback, Looks

**GOAL.** A volunteer can run **lyrics + media routing** to local screens. Canonical compositor; black fallback; Look matrix for Slide+Media (other layers may be empty slots).

| ID | TASK | Status |
|----|------|--------|
| P03-T01 | Scene compiler → host-neutral scene; `SlideSceneFitter` + raster at `RenderSize` | Planned |
| P03-T02 | `ProgramRenderService` one compositor per screen; `OutputHosts` mirrors | Planned |
| P03-T03 | `DisplayAreaWatcher` bindings; placeholder endpoints; max 8 unique outputs | Planned |
| P03-T04 | Screen fallback black; never show desktop on opaque local displays | Planned |
| P03-T05 | Looks: Slide/Media (and empty columns for remaining layers); Make Live; theme variant cell | Planned |
| P03-T06 | Identify screens | Planned |

**Measurable completion.** Two audience windows: Main Slide+Media, Stream Slide+variant; clear all content → black; Identify labels; warm take-live budget tests green.

**Tests to add.** Z-order/fallback/Look matrix unit tests; packaged dual-output if hardware allows (otherwise two windows). Benchmarks: compose/apply.

**Governs.** [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md), [spec-architecture-output.md](spec-architecture-output.md), [spec-architecture-rendering.md](spec-architecture-rendering.md), [spec-architecture-slide-objects.md](spec-architecture-slide-objects.md), [spec-architecture-winui-host.md](spec-architecture-winui-host.md).

**Sunday slice A (after Phase 3).** Local library + playlist + slides on HDMI, optional second Look for a windowed “stream” display. No NDI required.

### Phase 4 — Editor, canvas, autosave, Reflow, Quick Edit

**GOAL.** Authoring does not require a second product. Saves freeze live output until retake.

| ID | TASK | Status |
|----|------|--------|
| P04-T01 | Editor canvas + inspector; scene objects; autosave debounce + flush on navigate | Planned |
| P04-T02 | Reflow text-first; preserve slide ids | Planned |
| P04-T03 | Quick Edit through document services | Planned |
| P04-T04 | Groups/arrangements; destination Slide/Announcements/StageOnly on documents | Planned |

**Measurable completion.** Edit live slide → audience unchanged until take; Reflow split/combine round-trips `.cpres`.

**Tests to add.** Autosave/document service tests; live-freeze regression; Reflow id stability.

**Governs.** [spec-design-authoring.md](spec-design-authoring.md), [spec-architecture-editor.md](spec-architecture-editor.md), [spec-architecture-slide-objects.md](spec-architecture-slide-objects.md).

### Phase 5 — Media/audio assets and cues, Media Bin, transport lane, gapless loop, missing media

**GOAL.** Bin cues, transport, gapless loop, missing-media diagnostics — still local-first.

| ID | TASK | Status |
|----|------|--------|
| P05-T01 | Asset vs cue identity; Media Bin / Audio Bin as cue libraries | Planned |
| P05-T02 | Transport lane presentation/media vs audio; commands via bus | Planned |
| P05-T03 | Gapless loop (`MediaPlaybackList`); first-frame gate; `loopGapMs` | Planned |
| P05-T04 | Missing media cards + relink; thumbnails progressive | Planned |

**Measurable completion.** Looping walk-in video has no seek-to-zero glitch; missing file shows in Diagnostics; warm take-live ~50 ms.

**Tests to add.** `MediaTakeLiveLatencyTests`; loop gap; missing-media query.

**Governs.** [spec-design-media-audio.md](spec-design-media-audio.md), [spec-architecture-file-access.md](spec-architecture-file-access.md).

### Phase 6 — Announcements, props, messages, masks, clear groups, Show Controls

**GOAL.** Overlays and recovery without leaving Show.

| ID | TASK | Status |
|----|------|--------|
| P06-T01 | Announcement destination + lane transport + Look routing | Planned |
| P06-T02 | Props show/hide/toggle; Messages tokens/theme/dismiss | Planned |
| P06-T03 | Masks as constraints | Planned |
| P06-T04 | Per-layer clears + named groups; Clear All configurable; clear ≠ deselect | Planned |
| P06-T05 | Clear Presentation Media excludes editor-embedded media | Planned |
| P06-T06 | Show Controls six feature ids; user-reorderable | Planned |

**Measurable completion.** Lobby announcements while Main lyrics run; Clear Media keeps logo on canvas; Show Controls reorder survives restart.

**Tests to add.** Clear membership; Presentation Media exclusion; message dismiss; feature-id vs order.

**Governs.** [spec-design-stage-operator.md](spec-design-stage-operator.md), [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md).

**Sunday slice B (after Phase 6).** Full house+lobby overlays + clears. Still local displays only.

## 4. Interfaces & Data Contracts (Phases 7–10)

These phases are interface-heavy: stage providers, broadcast endpoints, and control contracts. Agents implement Application contracts first, hosts second.

### Phase 7 — Stage layouts, timers, stage messages, current/next providers

**GOAL.** Confidence monitors from arrangement data, not pixel scrape.

| ID | TASK | Status |
|----|------|--------|
| P07-T01 | Stage layout scene graph + editor; assignment live state | Planned |
| P07-T02 | Providers: current/next, notes, clocks, timers, video countdown, markers, preview, capture, labels, local chords, shapes, stage message | Planned |
| P07-T03 | Timer kinds + overrun + unlimited count; one timer service | Planned |
| P07-T04 | StageOnly vs StageAndAudience on takes | Planned |

**Measurable completion.** Band layout shows next verse while stream Look is lower-third; StageOnly next does not change house.

**Tests to add.** Provider fixtures; StageOnly isolation; timer overrun.

**Governs.** [spec-design-stage-operator.md](spec-design-stage-operator.md), [spec-design-automation-control.md](spec-design-automation-control.md).

**Sunday slice C.** House HDMI + stage HDMI + timers. No network.

### Phase 8 — Live video inputs, NDI in/out, SDI adapter, capture/RTMP

**GOAL.** Broadcast without vendor streaming products.

| ID | TASK | Status |
|----|------|--------|
| P08-T01 | LiveVideo layer from local capture devices | Planned |
| P08-T02 | NDI v6 same-subnet discovery send/receive; health | Planned |
| P08-T03 | Blackmagic SDI capability discovery; optional key/fill; alpha straight/premultiplied | Planned |
| P08-T04 | HDMI/DP alpha as **optional** capability | Planned |
| P08-T05 | Capture one screen to disk or RTMP; green/yellow/red | Planned |

**Measurable completion.** NDI send visible in Studio Monitor on same subnet; no network → Unhealthy, local HDMI continues; capture health colors; no external-stream types.

**Tests to add.** Alpha metadata; capture state machine; capacity 8; fake NDI adapter. Hardware traits optional.

**Governs.** [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md).

**Contracts.** `OutputEndpoint.kind`, `IScreenFramePublisher`, `StartCapture`/`StopCapture` `LiveCommand`s. No Syphon enum.

### Phase 9 — Macros, slide actions, markers, keyboard, MIDI/DMX/Stream Deck adapters

**GOAL.** All those sources hit the same executor.

| ID | TASK | Status |
|----|------|--------|
| P09-T01 | Action Palette + macros + collections + color/icon | Planned |
| P09-T02 | Slide actions expand to `ActionBatch` | Planned |
| P09-T03 | Playback markers on AV file cues | Planned |
| P09-T04 | Keyboard → `LiveCommand` | Planned |
| P09-T05 | Stream Deck adapter | Planned |
| P09-T06 | MIDI note+intensity **local** index maps | Planned |
| P09-T07 | DMX/Art-Net maps; **not** sACN | Planned |

**Measurable completion.** Same macro id from UI and HTTP (phase 10) later; MIDI map does not become Network Link addressing.

**Tests to add.** Macro expansion; marker crossing; StageOnly on slide action; index map local-only.

**Governs.** [spec-design-automation-control.md](spec-design-automation-control.md).

### Phase 10 — HTTP/TCP API, browser Control, Remote query/command contracts

**GOAL.** Server complete enough to build mobile later; Control usable on localhost.

| ID | TASK | Status |
|----|------|--------|
| P10-T01 | HTTP JSON routes + OpenAPI table | Planned |
| P10-T02 | TCP JSON lines + CRLF; optional chunked | Planned |
| P10-T03 | Default bind localhost; LAN bind setting | Planned |
| P10-T04 | Browser Control: Looks, macros, audio, capture, screens, playlists, timers, messages, 3 transport lanes, stage, props, instance identity | Planned |
| P10-T05 | Remote contracts: slides, timers, macros, props, messages, audio, libraries/playlists, stage, notes, custom views (client), Follow Presentation, clears, Looks | Planned |

**Measurable completion.** TCP `GET /v1/instance`; Control starts capture; LAN bind off rejects LAN IP; authorization may be absent.

**Tests to add.** TCP parser; localhost vs LAN; Control route coverage list; Remote contract fixture (no mobile app required).

**Governs.** [spec-design-automation-control.md](spec-design-automation-control.md), [spec-design-administration.md](spec-design-administration.md).

## 5. Acceptance Criteria

- **AC-IRD-001**: Given only Phases 1–3 complete, When a church has one PC and one HDMI, Then they can take playlist slides live with black fallback and a Look.
- **AC-IRD-002**: Given Phases 1–6, When they add a lobby screen, Then announcements can run without an external CMS.
- **AC-IRD-003**: Given Phases 1–7, When a stage display is added, Then current/next comes from the arrangement.
- **AC-IRD-004**: Given this roadmap, When an agent implements Phase 8, Then no Syphon/macOS tasks appear.
- **AC-IRD-005**: Given Phase 11, When Network Link runs, Then payloads use stable ids, not Show Controls index.
- **AC-IRD-006**: No TASK in this file is marked completed.

## 6. Test Automation Strategy

- Each phase’s “Tests to add” land in `tests/ChurchPresenter.Core.Tests` or `tests/ChurchPresenter.App.Tests` with `[Trait("Phase","Pnn")]` and spec-id traits (`OUT`, `STG`, `AUT`, `ADM`).
- Benchmarks when rendering/media: `ChurchPresenter.Rendering.Benchmarks`.
- Packaged verification after WinUI host changes: [spec-process-verification.md](spec-process-verification.md).
- Do not skip tests to “finish” a phase GOAL.

## 7. Rationale & Context

Offline go-live means the first Sunday cannot wait on NDI, APIs, or Bibles. Phase 3 is the first honest house system. Overlays (6) and stage (7) are how a single operator survives. Broadcast (8) and Control (10) expand the same command bus rather than forking. Packages/Network Link (11) are how a second PC joins without a cloud. Bibles/themes (12) are local files. Edge blend (13) is last because most churches never need it, but the **model** is already in Phase 3 Looks/screens.

Keeping every TASK **Planned** avoids agents treating this file as a progress board.

## 8. Dependencies & External Integrations

- **EXT-IRD-001**: Windows App SDK, WinUI 3, .NET (all phases).
- **EXT-IRD-002**: NDI SDK v6 (Phase 8).
- **EXT-IRD-003**: Blackmagic Desktop Video (Phase 8, optional hardware).
- **EXT-IRD-004**: Stream Deck / MIDI / Art-Net (Phase 9, optional).
- **INF-IRD-001**: MSIX packaged identity for output windows (Phase 3+).
- **DAT-IRD-001**: Native schemas from Phase 2 onward.
- **PLT-IRD-001**: Windows only.
- **COM-IRD-001**: None. No licensing phase.

No external-service rows.

## 9. Examples & Edge Cases (Phases 11–13)

### Phase 11 — Network Link stable-id, packages, import (text/pptx/ProPresenter)

**GOAL.** Move shows between PCs; optional second instance; convenience importers — still local-first.

| ID | TASK | Status |
|----|------|--------|
| P11-T01 | Network Link: instance identity, health, no master, conflict diagnostic, **stable ids** | Planned |
| P11-T02 | `.cpsupport` export/import + reconciliation | Planned |
| P11-T03 | Folder repository dry-run sync (filesystem only) | Planned |
| P11-T04 | One-way import: text, pptx, ProPresenter as convenience (`spec-design-import.md`) | Planned |

**Measurable completion.** USB `.cplibrary`+`.cpsupport` on PC-B; remap HDMI; Network Link fires `mac_walkin` by id after Show Controls reorder on PC-A.

**Tests to add.** Support package zip membership; Link rejects index addressing; import is one-way (native write is `.cpres`).

**Governs.** [spec-design-administration.md](spec-design-administration.md), [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md), [spec-design-import.md](spec-design-import.md), [spec-design-automation-control.md](spec-design-automation-control.md).

### Phase 12 — Bibles from local files, themes library, dynamic text, copyright display fields

**GOAL.** Scripture and themed lyrics from local installed Bibles.

| ID | TASK | Status |
|----|------|--------|
| P12-T01 | Generate slides from local USFM/OSIS (or church-provided files) | Planned |
| P12-T02 | Theme library; Look variant themes | Planned |
| P12-T03 | Dynamic text tokens (timers, clocks, local metadata) | Planned |
| P12-T04 | Copyright **display** from local fields + theme placement | Planned |

**Measurable completion.** John 1 from a local Bible file; footer copyright from presentation metadata; no reporting upload.

**Tests to add.** Bible generate ids; copyright token; theme vs Look distinction.

**Governs.** [spec-design-libraries-playlists.md](spec-design-libraries-playlists.md), [spec-design-authoring.md](spec-design-authoring.md), [spec-design-administration.md](spec-design-administration.md).

**Sunday slice D.** Local Bibles + themes + full overlays + stage + optional NDI if Phase 8 done.

### Phase 13 — Edge blend / grouped / mirror polish, alpha key, diagnostics/recovery

**GOAL.** Advanced mapping + operator recovery quality.

| ID | TASK | Status |
|----|------|--------|
| P13-T01 | Mirror already required in Phase 3; polish multi-endpoint stability | Planned |
| P13-T02 | Grouped video-wall renderer from Phase 3 schema | Planned |
| P13-T03 | Edge blend renderer + calibration UI | Planned |
| P13-T04 | Alpha key paths (SDI/NDI/optional HDMI) completeness | Planned |
| P13-T05 | Diagnostics UI + recovery commands + Offline Sunday matrix | Planned |

**Measurable completion.** Diagnostics shows selected vs live, Look, stage layout, endpoints, missing media, players, timers, capture, command log. Offline: unplug network, local show continues.

**Tests to add.** Diagnostics projection; recovery restore prior payload; Offline feature matrix.

**Governs.** [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md), [spec-design-administration.md](spec-design-administration.md).

### Incremental go-live example

```text
Week 0: Phases 1–3  → sanctuary projector
Week 1: Phases 4–5  → build next week in-app; walk-in video
Week 2: Phase 6     → nursery message + lobby loop
Week 3: Phase 7     → confidence monitor
Later:  8–13        → stream NDI, Control tablet, second PC, Bibles, blend
```

**Edge case.** Do not block Phase 3 on NDI. Do not block Phase 6 on Control. Do not add a “licensing” phase between 1 and 3.

**Edge case.** Import (P11-T04) must not become the write format.

**Edge case.** If Grouped renderer slips, schema and Look columns still exist (Phase 3); Phase 13 completes pixels.

## 10. Validation Criteria

1. Thirteen phases exist in order 1→13 with GOAL + TASK tables + tests + governing specs.
2. All TASK status values are Planned.
3. macOS/Syphon/licensing work is absent.
4. Sunday slices A–D are achievable without WAN.
5. Network Link is after APIs and uses stable ids.
6. Agents verify per [spec-process-verification.md](spec-process-verification.md).

## 11. Related Specifications / Further Reading

- [spec-process-verification.md](spec-process-verification.md)
- [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)
- [spec-design-stage-operator.md](spec-design-stage-operator.md)
- [spec-design-automation-control.md](spec-design-automation-control.md)
- [spec-design-administration.md](spec-design-administration.md)
- [spec-design-authoring.md](spec-design-authoring.md)
- [spec-design-libraries-playlists.md](spec-design-libraries-playlists.md)
- [spec-architecture-runtime.md](spec-architecture-runtime.md)
- [spec-architecture-product-model.md](spec-architecture-product-model.md)
