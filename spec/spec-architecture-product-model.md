---
title: ChurchPresenter Product Model Architecture
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-01
owner: ChurchPresenter
tags: [architecture, app]
---

# Introduction

This specification defines the target-state product model for ChurchPresenter: a ProPresenter-class live presentation application for worship and production. It is the contract coding agents use to keep content, cues, show structure, live production, output, and control as independent, composable systems. Native WinUI 3 hosts express operator intent. `ChurchPresenter.Application` owns live production truth. Native formats `.cpres`, `.cplibrary`, `.cpplaylist`, and `.cpsupport` are the fully featured product formats.

## 1. Purpose & Scope

**Purpose.** Bind every feature to one of six models so agents do not conflate selection with program output, Looks with themes, assets with cues, or stage dashboards with audience routing.

**Audience.** Coding agents implementing `ChurchPresenter` (WinUI host), `ChurchPresenter.Application` (runtime; no `Microsoft.UI.*`), and `ChurchPresenter.Core` (portable I/O).

**In scope.**

- Six models: Content, Cue, Show, Live-state, Output, Control.
- Four layers: native host, application runtime, portable content, machine binding.
- Workflow families: Show, Editor, Reflow, Themes, Output Setup, Settings.
- Native document formats and one-way convenience import (text/lyrics, `.pptx`, ProPresenter files).
- Local installed Bible translation files.
- Network Link as stable-id replication of live and support state.

**Out of scope.**

- macOS (or any non-Windows) host.
- Licensing, seats, activation, or entitlement gates. Every install is fully capable.
- Export to ProPresenter formats.
- Syphon. Output transports are specified in [Output](spec-architecture-output.md).

**Assumptions.** Windows App SDK + WinUI 3 + .NET 10. Live payloads freeze at take-live. Visual z-order is LiveVideo → Media → Slide → Announcements → Props → Messages → Mask; Audio is non-visual and last in `OutputLayerStack.BottomToTop`.

## 2. Definitions

| Term | Definition |
|---|---|
| **Content model** | Durable church records: libraries, presentations, slides, groups, arrangements, themes, local-Bible-generated scripture, imported songs, media/audio assets, support files. |
| **Cue model** | Usage of content on a layer: media/audio/live-video cues, slide actions, markers, macros, timers, messages, props, announcements, masks, capture commands, device/API actions. |
| **Show model** | Service playlists, templates, headers, placeholders, presentation occurrences, arrangement choices, operator notes, Show-view projections. |
| **Live-state model** | Production truth: layer slots, timers, Look, stage layouts, capture, endpoints, transport lanes, command provenance. Owned exclusively by the runtime as `LiveSessionSnapshot`. |
| **Output model** | Logical screens, endpoints, mappings, Looks, stage layouts, masks, fallback, capture/stream consumers. |
| **Control model** | Every command source that may change live state or documents: operator UI, keyboard, slide actions, macros, markers, timeline, timecode, calendar, remotes, local API, devices, Network Link, capture. |
| **Native host** | `ChurchPresenter` WinUI 3 app: windows, menus, canvases, output windows, accessibility, packaging, OS integration. Expresses intent; does not own live truth. |
| **Application runtime** | `ChurchPresenter.Application`: command bus, cue pipeline, live snapshot, queries, diagnostics. No `Microsoft.UI.*`. |
| **Portable content** | Church-owned files and graphs that travel between machines: presentations, libraries, playlists, themes, Looks, logical screens, stage layouts, macros, messages, props, timers, labels. |
| **Machine binding** | Per-computer realization: display ids, endpoint bindings, device selections, NDI/SDI/system capability caches, credentials for local APIs, recents, caches, diagnostics snapshots. Never activation or seats. |
| **Selection** | Operator cursor and editing context (selected slide, playlist item, drawer card). Host-side. Not program output. |
| **Live** | Frozen `PreparedCue` currently occupying a layer slot in `LiveSessionSnapshot`. |
| **Look** | Audience routing matrix: rows = `OutputLayerKind`, columns = audience screens, cells = visibility plus optional per-screen theme/layout variants. Not a theme. |
| **Theme** | Slide/object visual template applied to presentation content. Independent of Looks. |
| **Stage layout** | Stage/confidence dashboard composition (current/next, notes, timers, clocks, audience preview). Not an audience Look. |
| **Asset** | Durable media/audio/input identity (`MediaAsset`, `AudioAsset`, live input record). |
| **Cue usage** | Playback and routing overrides for one use of an asset or slide (`MediaCue`, `AudioCue`, slide-attached actions). |
| **Library** | Owner of presentation documents. Deleting a library deletes owned presentations through graph-safe process. |
| **Occurrence** | Playlist reference to a library-owned presentation. Removing an occurrence is non-destructive. Duplicate occurrences are valid. |
| **Take-live** | Explicit command that copies the current source `PreparedCue` into a layer slot. |
| **Network Link** | Replication of live and support state by stable ids, not index maps. |

## 3. Requirements, Constraints & Guidelines

- **REQ-PRO-001**: ChurchPresenter shall model the product as six independent, composable systems: Content, Cue, Show, Live-state, Output, Control. A change in one model shall not silently rewrite another except through an explicit command or document mutation.
- **REQ-PRO-002**: The native host shall express operator intent as `LiveCommand` values or document mutations. The application runtime shall be the sole owner of live production truth (`LiveSessionSnapshot`).
- **REQ-PRO-003**: No host page, view model, or control shall independently decide what is live, how Looks route layers, what a clear group clears, whether media is missing, or which stage layout is active.
- **REQ-PRO-004**: The stack shall be four layers: native host (`ChurchPresenter`), application runtime (`ChurchPresenter.Application`), portable content/support (`ChurchPresenter.Core` plus support graphs), and machine binding (host adapters + local binding store).
- **REQ-PRO-005**: `ChurchPresenter.Application` shall not reference `Microsoft.UI.*`. WinUI types stay in the host project.
- **REQ-PRO-006**: Selection shall remain distinct from live. Selecting a slide, media card, or playlist item shall not take it live, change Looks, or clear layers.
- **REQ-PRO-007**: Looks shall be routing matrices, not themes. Activating a Look shall reroute existing live payloads across audience screens and shall not mutate presentations, duplicate documents, or change selection.
- **REQ-PRO-008**: Stage layouts shall compose stage screens from stage data providers. They shall not be interchangeable with audience Looks and shall not rewrite audience layer payloads.
- **REQ-PRO-009**: Asset identity shall be distinct from cue usage. The same `MediaAsset` may appear in many cues with different in/out, rate, loop, crop, volume, and layer targets.
- **REQ-PRO-010**: Libraries shall own presentations. Playlists shall reference presentations by occurrence. Removing an occurrence shall not delete the presentation. Deleting a library-owned presentation shall be destructive and graph-safe.
- **REQ-PRO-011**: All command sources listed in `LiveCommandSourceKind` shall converge on one runtime executor. Hosts shall not apply live mutations by writing layer slots, players, or Looks directly.
- **REQ-PRO-012**: Daily presentation storage SHALL be unpacked JSON folders under `Presentations/{Title}/` (`manifest.json`, `slides.json`, `arrangement.json`). Native package formats `.cpres`, `.cplibrary`, `.cpplaylist`, and `.cpsupport` remain fully featured portable interchange for export, import, USB, and email. Agents and operators MAY edit folder JSON directly; the running app watches the content root and refreshes source UI without auto-replacing live program output.
- **REQ-PRO-013**: Import of text/lyrics, `.pptx`, and ProPresenter files shall be one-way convenience into native formats (see [Import](spec-design-import.md)). There shall be no export to ProPresenter formats.
- **REQ-PRO-014**: Bible content shall come only from locally installed translation files. There shall be no cloud Bible marketplace.
- **REQ-PRO-015**: Visual layer z-order bottom→top shall be LiveVideo, Media, Slide, Announcements, Props, Messages, Mask. Audio is non-visual; `OutputLayerStack.BottomToTop` shall end with Audio for a stable diagnostic index.
- **REQ-PRO-016**: Live payloads shall freeze at take-live. Source document, theme, or asset edits shall not auto-replace program output. Only explicit take, clear, recover, or refresh commands shall mutate layer slots.
- **REQ-PRO-017**: Workflow families shall be Show, Editor, Reflow, Themes, Output Setup, and Settings. Each family may have distinct host pages but shall call the same runtime services.
- **REQ-PRO-018**: Media Bin and Audio Bin shall be cue systems (folders, playlists, trigger metadata), not raw file-system browsers.
- **REQ-PRO-019**: Network Link shall replicate by stable ids (screen, layer, cue, look, timer, message, prop, presentation, slide). It shall not use index maps as the replication key.
- **REQ-PRO-020**: Every install shall be fully capable. The product model shall not include license, seat, activation, or feature-flag entitlement objects.
- **CON-PRO-001**: Host platform is WinUI 3 + Windows App SDK + .NET 10 only. A macOS host is out of scope.
- **CON-PRO-002**: No required partner API clients, OAuth to vendors, or marketplace browsers. External integrations are not bound by this spec beyond the local-first decisions it states.
- **CON-PRO-003**: Syphon is out of scope. In-scope output transports are system displays, NDI, Blackmagic SDI, capture, and RTMP (see [Output](spec-architecture-output.md)).
- **CON-PRO-004**: Portable content and machine bindings shall remain separate in storage, sync, packages, settings, diagnostics, and recovery. Packages shall omit machine bindings unless the operator explicitly includes them.
- **GUD-PRO-001**: Host UI should keep four operator-visible concepts distinct: selected item, live layer state, composed frame per logical screen, and endpoint health.
- **GUD-PRO-002**: Read models should publish semantic changes only. Equivalent live snapshots should update in-place flags (for example clear-button `IsActive`) rather than recreating control collections.
- **GUD-PRO-003**: Thumbnails and posters are progressive adorners. Cards, playlist rows, and cue assignment must appear from identity/metadata first.
- **GUD-PRO-004**: Generated/imported content should store provenance sufficient to know origin (local Bible file, text import, `.pptx`, ProPresenter import, package) and whether local edits own the document. Provenance must not imply partner refresh APIs.
- **PAT-PRO-001**: Native intent → command or document mutation → application runtime → `LiveSessionSnapshot` → audience/stage frames and diagnostics → host adapters and endpoints.
- **PAT-PRO-002**: A slide is content. A slide click is a command. A media action is a cue. A Look is output routing. A stage layout is a dashboard composition. A remote tap is another command source.
- **PAT-PRO-003**: Cue preparation produces a source `PreparedCue`. Take-live copies that snapshot into the layer slot. Subsequent source edits produce new source cues without mutating the frozen live payload.
- **SEC-PRO-001**: Do not implement licensing, activation, or online entitlement checks.
- **SEC-PRO-002**: Local API, remote, device, and Network Link commands shall carry `LiveCommandSource` (kind, id, actor) and shall pass the same validation as operator commands. Unauthenticated network command surfaces shall be off by default.
- **SEC-PRO-003**: Machine-local credentials (NDI groups, RTMP destinations, local API tokens) stay in machine bindings and shall not be written into portable `.cpres` / `.cplibrary` / `.cpplaylist` / `.cpsupport` by default.

## 4. Interfaces & Data Contracts

### 4.1 Project boundaries

| Project | Owns | Must not own |
|---|---|---|
| `ChurchPresenter` | WinUI windows, pages, view models as adapters, output windows, Composition/Win2D hosts, packaging | Live snapshot mutation, Look math, cue preparation policy |
| `ChurchPresenter.Application` | `LiveCommand`, bus, `ActionBatch`, `CueRequest`, `PreparedCue`, `LayerRouter`, `LiveSessionSnapshot`, `FrameComposer`, queries, diagnostics | `Microsoft.UI.*`, windowing, XAML |
| `ChurchPresenter.Core` | Native format I/O, portable schemas, package read/write | Live routing, WinUI, endpoint window identity |

### 4.2 Six-model composition

```text
Content  --referenced-by--> Cue
Show     --references-----> Content (by occurrence)
Control  --emits----------> LiveCommand
Runtime  --applies--------> Live-state (LiveSessionSnapshot)
Live-state + Output + Look --> composed frames
HostAdapter --> Endpoint
```

A cue never stores a copy of an entire library. A Look never stores slide objects. A stage layout never stores audience layer payloads. A playlist occurrence never owns the presentation file.

### 4.3 Workflow family → models

| Family | Primary models | Typical commands |
|---|---|---|
| Show | Show, Cue, Live-state, Control | Take slide, trigger media/audio, clear, Look, timers, messages, props, macros |
| Editor | Content, Cue | Document mutations; optional take-live via Control |
| Reflow | Content | Text-first group/arrangement edits |
| Themes | Content | Theme library mutations; Look variants remain Output |
| Output Setup | Output, machine binding | Screen/endpoint/Look/stage/capture configuration |
| Settings | Portable support + machine binding | Workspace defaults, devices, local API, diagnostics |

### 4.4 Identity rules

| Identity | Stability | Notes |
|---|---|---|
| Presentation id | Stable across machines | Library-owned |
| Slide id | Stable inside presentation | Arrangement instance key may disambiguate repeats |
| Asset id | Stable | Path may change; relink updates binding, not id |
| Cue id | Stable | References asset id plus usage overrides |
| Playlist occurrence id | Stable | Distinct from presentation id |
| ScreenId / EndpointId | Stable logical ids | Native monitor id is machine binding |
| Look id, stage layout id, macro id | Stable | Portable support |

### 4.5 Content vs machine split (illustrative)

```json
{
  "portable": {
    "presentationId": "pres-choir-001",
    "lookId": "look-sanctuary",
    "screens": [{ "id": "screen-main", "kind": "Audience", "renderSize": "1920x1080" }]
  },
  "machine": {
    "mappings": [{ "screenId": "screen-main", "endpointIds": ["ep-display-2"] }],
    "endpoints": [{ "id": "ep-display-2", "kind": "SystemDisplay", "nativeId": "\\\\.\\DISPLAY2" }]
  }
}
```

## 5. Acceptance Criteria

- **AC-PRO-001**: Given a selected slide that is not live, When the operator selects a different slide, Then no `LiveCommand` of take-live or clear kind is dispatched and audience frames remain unchanged.
- **AC-PRO-002**: Given a live Slide layer payload, When the operator edits that slide in Editor, Then the document and source prepared-cue cache update and the live slot retains the frozen `PreparedCue` until take, clear, or refresh.
- **AC-PRO-003**: Given an active Look and live Media + Slide payloads, When the operator activates a different Look, Then layer payloads are unchanged, per-screen visibility/variants follow the new matrix, and no presentation document is mutated.
- **AC-PRO-004**: Given a stage layout assigned to a stage screen, When the operator changes the audience Look, Then the stage layout assignment is unchanged unless a command explicitly sets stage layout.
- **AC-PRO-005**: Given one `MediaAsset` used by two cues with different in/out points, When either cue is taken live, Then only that cue's usage is applied; the asset record is not overwritten.
- **AC-PRO-006**: Given a playlist with two occurrences of the same presentation, When the operator removes one occurrence, Then the library still owns the presentation and the other occurrence remains.
- **AC-PRO-007**: Given a keyboard shortcut, a Show click, and a Network Link take targeting the same slide id, When each fires, Then all three become `LiveCommand` values on the same bus and the executor applies them in arrival order against one snapshot.
- **AC-PRO-008**: Given a `.cpres` presentation with themes, actions, and media references, When it is the working document, Then Editor, Reflow, Show, and take-live use that native document — not a ProPresenter file as the system of record.
- **AC-PRO-009**: Given a ProPresenter file on disk, When the operator imports it, Then native `.cpres`/support records are created (see [Import](spec-design-import.md)) and no ProPresenter export path exists in the product.
- **AC-PRO-010**: Given Settings or Output Setup, When the operator inspects integration options, Then no required partner sign-in or marketplace step blocks local operation.
- **AC-PRO-011**: Given any install, When the app launches, Then all in-scope production features are available without activation or seat checks.
- **AC-PRO-012**: Given Show, Editor, Reflow, Themes, Output Setup, and Settings, When the operator navigates among them, Then live layer slots are not cleared by navigation alone.

## 6. Test Automation Strategy

- **Test levels**: Unit tests for model invariants (selection vs live, library vs occurrence, Look vs theme vs stage layout, asset vs cue). Integration tests for document services + content change bus without WinUI. Host adapter tests only for intent dispatch, not live math.
- **Frameworks**: xUnit, FluentAssertions, and Moq. Do not use MSTest.
- **Placement**: Runtime and Core tests under `tests/` against `ChurchPresenter.Application` and `ChurchPresenter.Core`. No `Microsoft.UI.*` in Application test projects.
- **Test data**: In-memory libraries with two occurrences of one presentation; one asset with two cues; Looks with two audience screens; a frozen live slot plus a newer source stamp.
- **CI**: GitHub Actions runs xUnit suites on Application/Core. Packaged WinUI E2E is not required to prove model math.
- **WinUI E2E**: When a host workflow must be proven (Show vs Editor navigation does not clear live), use `scripts/windows/` with the winapp CLI. Never Visual Studio F5 or `dotnet run` as the verification path.
- **Coverage**: Every REQ-PRO in section 3 has at least one xUnit test or an E2E case cited in AC. CON-PRO items are asserted by architecture tests (no license types, Application has no `Microsoft.UI` reference).

## 7. Rationale & Context

Live worship production fails when the operator cannot trust the distinction between “what I am looking at” and “what the room sees.” Mixing selection into live state causes accidental takes. Mixing themes into Looks causes a sanctuary reroute to rewrite slides. Mixing stage dashboards into audience matrices causes confidence monitors to steal program layers. Mixing asset records into cue overrides makes one retrigger destroy another cue’s in/out.

A single runtime owner of `LiveSessionSnapshot` is required so keyboard, macros, Network Link, and the Show deck cannot diverge. Freezing payloads at take-live is required so an operator can edit the next slide — or even the live slide’s source — without the congregation watching the edit. Native formats as the system of record are required so import remains a convenience, not a second product. Omitting licensing keeps every machine fully capable and keeps portable files free of vendor sessions.

Four layers exist because church content must move between computers while displays, NDI, and SDI cannot. Workflow families exist so Editor pasteboard adorners never leak into audience scenes, and so Output Setup can bind endpoints without touching playlists.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: Windows display topology — machine binding for `SystemDisplay` endpoints only.
- **EXT-002**: Local Bible translation files — scripture generation input; not a network service.

### Third-Party Services

- None.

### Infrastructure Dependencies

- **INF-001**: Windows App SDK / WinUI 3 host process for `ChurchPresenter`.
- **INF-002**: .NET 10 for all three projects.

### Data Dependencies

- **DAT-001**: Native `.cpres`, `.cplibrary`, `.cpplaylist`, `.cpsupport` as the product data plane.
- **DAT-002**: Optional one-way import sources per [Import](spec-design-import.md).

### Technology Platform Dependencies

- **PLT-001**: WinUI 3 + Windows App SDK + .NET 10. No macOS host.

### Compliance Dependencies

- **COM-001**: No licensing/activation program. Copyright remaining on imported lyrics or Bibles is a local-file concern, not an automated reporting integration.

## 9. Examples & Edge Cases

```text
// Selection is not live
Select(slide: "s-12")           // host selection only
LiveSessionSnapshot.Slide.Cue  // still previous take, or empty

// Take-live freezes
Take(slide: "s-12", stamp: v3)  // slot.PreparedCue stamp = v3
Edit(slide: "s-12") -> v4       // source cache warms v4; slot stays v3
Take(slide: "s-12")             // slot becomes v4 with normal transition

// Looks route; themes style
Look "Sanctuary" : Slide+Media on Main, Slide-only on Stream
Look "Stream"    : Slide+Messages on Stream
Activate("Stream")              // payloads unchanged; routing changes

// Asset ≠ cue
Asset "logo.png"
  Cue A: Media layer, full screen, loop
  Cue B: slide-attached, 3s, lower-third crop
Trigger(Cue B)                  // does not rewrite Cue A or the asset
```

**Edge cases.**

- Deleting the live presentation: graph-safe delete clears or invalidates references; live slot still requires explicit clear/replace — do not leave a dangling auto-update from the deleted source.
- Duplicate playlist occurrences: each occurrence has its own arrangement choice and notes; take-live uses the occurrence context, not “first match in the library.”
- Empty library after deleting the last presentation: Show selection clears; live output changes only via clear/take commands.
- Import then edit: provenance records import origin; the working file is `.cpres`; re-import must not silently overwrite local edits without an explicit merge/replace flow ([Import](spec-design-import.md)).
- Network Link peer with a missing presentation id: replicate by id and surface unresolved content; do not fall back to “slide index 3.”

## 10. Validation Criteria

1. Six models are named in types, namespaces, or service boundaries; agents can locate Content vs Cue vs Show vs Live-state vs Output vs Control without reading host pages.
2. `ChurchPresenter.Application` has zero `Microsoft.UI.*` references.
3. No license/seat/activation types exist in the three projects.
4. No required external-service API clients exist.
5. `OutputLayerStack.BottomToTop` matches REQ-PRO-015.
6. Tests prove selection does not mutate `LiveSessionSnapshot` layer slots.
7. Tests prove Look activation does not mutate documents.
8. Tests prove library delete vs occurrence remove semantics.
9. Native format round-trip is the authoring path; ProPresenter files appear only on the import boundary.
10. Section 5 ACs pass via xUnit and, where host-visible, `scripts/windows/` + winapp CLI.

## 11. Related Specifications / Further Reading

- [Runtime](spec-architecture-runtime.md)
- [Output](spec-architecture-output.md)
- [Rendering](spec-architecture-rendering.md)
- [Import](spec-design-import.md)
- [Authoring](spec-design-authoring.md)
- [Libraries / Bibles](spec-design-libraries-playlists.md)
- [Outputs / Looks](spec-design-outputs-broadcast.md)
- [Stage](spec-design-stage-operator.md)
- [Media](spec-design-media-audio.md)
- [Automation / Control](spec-design-automation-control.md)
- [Administration](spec-design-administration.md)
- [Native presentation](spec-schema-cpres-v1.md)
