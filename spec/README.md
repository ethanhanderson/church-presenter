---
title: ChurchPresenter Agent Specification Index
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-16
owner: ChurchPresenter
tags: [index, architecture, design, schema, process]
---

# ChurchPresenter specifications

This folder is the **only product specification** for ChurchPresenter. Specs are written for coding agents. They define what to build, how it must behave, and where it belongs in the WinUI 3 / .NET 10 solution. They are not a changelog, research log, or human marketing site.

If a behavior is not in these files, it is not required. If a requirement here conflicts with existing code, **the spec wins**; change the code (or propose a spec amendment). Do not reintroduce licensing, macOS hosts, or ProPresenter export.

## Locked product decisions

| Decision | Rule |
|---|---|
| Platform | WinUI 3 + Windows App SDK + .NET 10 only. No macOS host. |
| Formats | Daily store: JSON folders under the content root (`Presentations/{title}/`, libraries, playlists, themes, `Configurations/`). Portable packages: `.cpres`, `.cplibrary`, `.cpplaylist`, `.cpsupport` (ZIP) for export/import. |
| Import | One-way convenience: text/lyrics, `.pptx`, ProPresenter files. Never write ProPresenter formats. |

| Bibles | Local installed translation files only. No store. |
| Licensing | None. Every install is fully capable. |
| Live edit | Layer payloads freeze at take-live. Source edits do not replace program output. |
| Layers (visual, bottom → top) | LiveVideo, Media, Slide, Announcements, Props, Messages, Mask. Audio is non-visual. |
| Network Link | Stable ids, not index maps. |
| Transports | System display, placeholder, NDI, SDI (Blackmagic), capture, RTMP. No Syphon. |

## How to use these files

1. Read this index, then [Product model](spec-architecture-product-model.md).
2. For a feature, read the matching **design** spec and every **architecture** spec it links.
3. For persistence, read the matching **schema** spec. In-memory types: [Domain models](spec-schema-domain-models.md).
4. Implement in phase order from [Implementation roadmap](spec-process-implementation-roadmap.md) unless the user names a different slice.
5. Verify with [Verification](spec-process-verification.md): xUnit in `tests/`, packaged WinUI via `scripts/windows/` + Microsoft `winapp run`. Agents do not use F5, MCP `launch_app`, or a raw exe.
6. Keep requirement IDs in tests (`REQ-…`, `AUTH-…`, `MED-…`, and so on) when adding coverage.

**Core rule:** the WinUI host expresses intent. `ChurchPresenter.Application` owns live production truth. `ChurchPresenter.Core` owns portable `.cpres` I/O. Application must not reference `Microsoft.UI.*`.

## Reading order (new agents)

1. This file
2. `spec-architecture-product-model.md`
3. `spec-architecture-runtime.md`
4. `spec-architecture-output.md`
5. `spec-architecture-rendering.md`
6. `spec-architecture-slide-objects.md`
7. `spec-architecture-content.md`
8. `spec-architecture-winui-host.md`
9. `spec-schema-domain-models.md`
10. Design specs for the current feature
11. Schema specs for any file format touched
12. `spec-process-implementation-roadmap.md` + `spec-process-verification.md`

When implementing canvas selection chrome or transform math, also read `spec-architecture-editor-selection.md` (after [Editor](spec-architecture-editor.md)).

## Architecture

| Spec | What it binds |
|---|---|
| [Product model](spec-architecture-product-model.md) | Six models, four layers, selection ≠ live, Looks ≠ themes |
| [Runtime](spec-architecture-runtime.md) | `LiveCommand` path, freeze, transport lanes, `ICueDispatcher` |
| [Output](spec-architecture-output.md) | Screens, endpoints, Looks, layers, capture, stable windows |
| [Rendering](spec-architecture-rendering.md) | Scene compiler, destination-pixel `RenderProfile`, last-mile budget, compositor, preview identity |
| [Slide objects](spec-architecture-slide-objects.md) | Document object vs scene node vs host visual; paint stack; `ScenePaintClass`; live fills; caches |
| [Content](spec-architecture-content.md) | Libraries, playlists, change bus, packages, portable vs machine-local |
| [WinUI host](spec-architecture-winui-host.md) | Three-project boundary, adapters, Show/Editor lifecycle |
| [File access](spec-architecture-file-access.md) | Stamps, cache tiers, missing media, untrusted ZIP |
| [Editor](spec-architecture-editor.md) | Canvas, inspector, autosave, Reflow, Quick Edit |
| [Editor selection](spec-architecture-editor-selection.md) | OBB chrome, four corner handles, outline-side resize, corner-proximity rotate, vector resize preview, artboard-clip overlay refresh, hover |

## Schema

| Spec | Format / contract |
|---|---|
| [cpres v1](spec-schema-cpres-v1.md) | Presentation ZIP document/bundle |
| [cplibrary v1](spec-schema-cplibrary-v1.md) | Library package |
| [cpplaylist v1](spec-schema-cpplaylist-v1.md) | Playlist package |
| [cpsupport v1](spec-schema-cpsupport-v1.md) | Portable configuration package |
| [Domain models](spec-schema-domain-models.md) | Enums and records in `ChurchPresenter.Application` |

## Design (operator features)

| Spec | Feature family |
|---|---|
| [Authoring](spec-design-authoring.md) | Slides, editor, themes, arrangements, actions, destinations |
| [Libraries and playlists](spec-design-libraries-playlists.md) | Ownership, occurrences, local search, Bibles |
| [Media and audio](spec-design-media-audio.md) | Assets vs cues, bins, inputs, transport, markers |
| [Import](spec-design-import.md) | One-way text / `.pptx` / ProPresenter → native |
| [Outputs and broadcast](spec-design-outputs-broadcast.md) | Looks, NDI/SDI, capture/RTMP, alpha, screen types |
| [Stage and operator](spec-design-stage-operator.md) | Stage layouts, Show Controls, clears, timers, messages |
| [Automation and control](spec-design-automation-control.md) | Macros, devices, API, Control, Remote, Network Link |
| [Administration](spec-design-administration.md) | Portability, diagnostics, recovery, localization |

## Process

| Spec | What it binds |
|---|---|
| [Implementation roadmap](spec-process-implementation-roadmap.md) | Thirteen Planned phases, Sunday-ready slices |
| [Verification](spec-process-verification.md) | Tests, winapp CLI, performance budgets |

## Solution map

```text
apps/windows/ChurchPresenter/                 WinUI host
apps/windows/ChurchPresenter.Application/     Runtime (no Microsoft.UI.*)
apps/windows/ChurchPresenter.Core/            Portable .cpres I/O
tests/ChurchPresenter.App.Tests/
tests/ChurchPresenter.Core.Tests/
tests/ChurchPresenter.Rendering.Benchmarks/
```

Solution file: `apps/windows/ChurchPresenter/ChurchPresenter.slnx`.

## Amending specs

When a durable contract changes, update the relevant `spec-*.md` in the same change as the code. Do not add licensing without an explicit product decision that supersedes this index.

Operator chrome and gesture contracts (live-slide ring color: **orange** when audience output is off and **green** when it is on, Easy View, Looks matrix, header timers, capture codecs, and similar) were reconciled against official Renewed Vision ProPresenter how-to videos and knowledge-base articles. Those videos are evidence for this folder, not a second spec tree.
