---
title: Automation, LiveCommand, and Control Surfaces
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-01
owner: ChurchPresenter
tags:
  - design
  - automation
  - api
  - winui
---

# Introduction

This specification defines the **target-state** control model for ChurchPresenter on Windows (WinUI 3 / .NET). Every live mutation enters as a `LiveCommand` on one serial bus and one executor. Macros, slide actions, markers, timeline, timecode, calendar, keyboard, Stream Deck, MIDI, DMX/Art-Net, HTTP, TCP, browser Control, Remote contracts, and Network Link are **sources**, not parallel engines. Authorization may be added later; an unlocked product may bind APIs to localhost by default.

## 1. Purpose & Scope

**Purpose.** Specify the unified command envelope, action expansion, automation documents, hardware adapters, HTTP/TCP JSON APIs, browser Control surface, Remote query/command contracts (clients may ship later), and Network Link with **stable ids**.

**Audience.** Agents implementing `Backend/Commands` (`LiveCommand` bus/executor), device adapters, `Adapters` for MIDI/DMX/Stream Deck, and any host that currently calls the pipeline directly.

**In scope.**

- `LiveCommand` fields including **source metadata** on every command.
- Macros: named batches, collections, color/icon, Action Palette.
- Playback markers; timeline scheduled commands with operator override.
- Timecode: external clock, lock/loss, offset.
- Calendar scheduling that enqueues command batches.
- Stream Deck; MIDI note + intensity **index maps for local collections**; DMX/Art-Net (sACN **not** required).
- HTTP + TCP JSON API (TCP: JSON lines + CRLF).
- Browser Control feature set.
- Remote contracts sufficient to build mobile clients later.
- Network Link: stable ids, instance identity, health, no required master, conflict handling — **not** index-based Show Controls alignment.
- `StageOnly` vs `StageAndAudience` delivery modes.

**Out of scope.** Licensing. macOS. sACN. Implementing iOS/Android apps in this repo (API completeness is required). Look/stage/clear **semantics** belong to sibling specs; this spec owns **how** they are invoked.

**Assumptions.** Single executor vs latest `LiveSessionSnapshot`. LAN bind is an explicit setting. Offline Sunday: local UI, keyboard, macros, markers, and timeline work; network APIs and Network Link degrade with diagnostics.

## 2. Definitions

| Term | Definition |
|------|------------|
| **LiveCommand** | The only mutation boundary for live production state. |
| **Command bus** | Serial `Channel<LiveCommand>` drained by one executor task. UI apply marshals to `DispatcherQueue`. |
| **CommandSource** | Origin: `Ui`, `Keyboard`, `SlideAction`, `Macro`, `Marker`, `Timeline`, `Timecode`, `Calendar`, `StreamDeck`, `Midi`, `Dmx`, `Http`, `Tcp`, `Control`, `Remote`, `NetworkLink`, `Recovery`. |
| **ActionBatch** | Normalized list of runtime actions from one command (possibly fanning out). |
| **Macro** | Named, stored action batch with collection, color, icon. |
| **Action Palette** | Catalog of attachable actions for macros, slides, and markers. |
| **Playback marker** | Timestamp on video/audio file cues that fires actions. Not for stills or slide-embedded media objects. |
| **Timeline** | Internal clock scheduling command batches along a presentation/show timeline. |
| **Timecode** | External clock (LTC/MTC or equivalent host adapter) driving timeline position. |
| **Calendar item** | Wall-clock (and optional recurrence) that enqueues a stored batch when due. |
| **Index map** | MIDI/DMX adapter table from note/channel/value to **local collection ordinal**. Maps are machine-local; they must not be Network Link’s addressing model. |
| **DeliveryMode** | `StageAndAudience` (default) or `StageOnly` (advance stage providers/cursor without mutating audience layer slots). |
| **Instance identity** | Stable install/instance GUID + display name for Control, API, and Network Link. |
| **Network Link** | Peer group of ChurchPresenter instances replicating commands by **stable content and feature ids**. |

## 3. Requirements, Constraints & Guidelines

### Unified LiveCommand

- **REQ-AUT-001**: All live state changes go through `LiveCommand`. Forbidden: view code-behind calling `LayerRouter`, `ProgramRenderService`, or players to “just take the slide live.”
- **REQ-AUT-002**: Every command **must** carry: `kind`, `source` (enum + optional detail: device name, user agent, IP), `targetScope`, `correlationId`, `intentTimestamp`. The bus stamps `enqueueTimestamp` and a monotonic `sequenceId`. Optional: `authorization`, `previewOnly`/`validateOnly`, `deliveryMode`.
- **REQ-AUT-003**: Source metadata is retained on the command log and on layer-slot diagnostics (`source command` / correlation) so operators can see *who* took a layer live.
- **REQ-AUT-004**: Validation and (future) authorization run **inside the executor** against the current snapshot. Remotes never apply against stale UI-only state.
- **REQ-AUT-005**: The bus is back-pressure aware. Overloaded executor must surface health so HTTP/TCP/Network Link can fail fast instead of unbounded queue growth.
- **REQ-AUT-006**: `deliveryMode: StageOnly` updates stage cursor/providers and must **not** write audience Slide/Media/LiveVideo/Announcements/Props/Messages slots. `StageAndAudience` is the default take path.

### Macros, slide actions, palette

- **REQ-AUT-010**: Macros: id, name, collection id, color, icon (built-in or imported), ordered actions, optional delays, optional **trigger on application startup**. Grid and table views; table shows actions. Show Controls Macros panel (**M**). Running a macro SHALL show an **M** badge on affected live chrome where official training shows it.
- **REQ-AUT-011**: Collections: create, rename, enable/disable. MIDI/DMX may address **local** collection items via index maps. Network Link, HTTP, Control, and Remote **must** use macro **ids**.
- **REQ-AUT-012**: Action Palette lists the same action kinds used on slides and markers. Drag/drop and “Add Action” both produce the same action DTOs. Nested macros SHALL expand on the same executor (`correlationId` shared).
- **REQ-AUT-013**: Slide take: resolve occurrence → compile slide payload when applicable → expand attached actions into a batch → execute on the bus with `source: SlideAction`. When a slide action and a nested macro both set the **same action kind** (e.g. Look), the **slide action SHALL win** for that kind.
- **REQ-AUT-014**: Running a macro from Show Controls, a slide, MIDI, or HTTP produces equivalent `ActionResult`s for the same macro id and snapshot. Custom-clear **macros** and named **clear groups** both exist; they are not the same document type.

### Markers, timeline, timecode, calendar

- **REQ-AUT-020**: Playback markers on video/audio **file** cues: timecode, name, color, actions. Unsupported: images, slide-canvas media objects. Transport can jump to markers; jump **executes** marker actions if present.
- **REQ-AUT-021**: Seek/loop/retrigger policy is explicit: whether markers re-fire on reverse seek and on loop wrap must be documented on the cue (default: fire when playhead crosses the marker in the forward direction; loop wrap may re-fire).
- **REQ-AUT-022**: Timeline schedules batches against an internal clock. Operator can pause/resume/stop and **override** (manual take/clear wins; timeline records skipped/late/cancelled). **Record-arm** SHALL write take/click events at the playhead; the operator MUST disarm record or further clicks keep writing. Default Clear All MAY include **stop timeline** (operator-editable).
- **REQ-AUT-023**: Timecode adapter: configured source, **lock** vs **loss**, offset, frame-rate metadata, operator-visible health. Loss must not crash; timeline freezes or follows last policy with a red diagnostic.
- **REQ-AUT-024**: Calendar: master **Enable calendar** switch; items have id, enable, schedule (one-shot or recurrence), timezone, target (playlist, presentation-in-playlist, macro, capture start/stop, Look, stage layout), stored `ActionBatch`, preconditions (optional: content exists). Host SHALL open Calendar with **Ctrl+Alt+C**. Each item SHALL expose **Test** (fire now without waiting). Linked playlists SHALL show a calendar icon. Views: current and upcoming. At fire time enqueue `source: Calendar`. Missed fires while the app was closed: log once; do **not** dump all missed batches. No vendor “event encoder” hooks are required.

### Hardware adapters

- **REQ-AUT-030**: Stream Deck adapter translates key down/up to `LiveCommand`s (take, next/prev, macros, messages, capture, clears) and may push state to key labels/icons where the SDK allows.
- **REQ-AUT-031**: MIDI: incoming notes on all channels; outgoing on a configured channel. **Note + intensity** index maps select items in **local** playlists, props, and macro collections. Auto-fill notes 0–99 (MIDI 0–127). Auto-reconnect. Maps are machine-local.
- **REQ-AUT-032**: DMX or Art-Net (operator selects hardware type, adapter, universe/address). Base address 1–499. Channel map for library/media/audio structures, cues, macros, collections, timers, clears, transport, global transitions. **sACN is not required** and must not be a blocker. Playlist **folders** are not directly addressable; indexing is sequential across flattened local lists.
- **REQ-AUT-033**: Hardware adapters live at the edge. Inside the process they only enqueue `LiveCommand`s. They must not talk to WinUI controls.

### HTTP, TCP, Control, Remote

- **REQ-AUT-040**: HTTP JSON API exposes command and query routes isomorphic to the runtime read models. TCP API: **one JSON object per line, CRLF-terminated**. TCP request members: mandatory `url`, optional `method`, optional `body`, optional `chunked` (stream updates). Responses: `url` + `data` or `error`; HTTP 204-equivalent sends no `data`.
- **REQ-AUT-041**: **Authorization is later-optional.** Default for an unlocked product: bind **localhost** only. Binding `0.0.0.0` / LAN is a **Settings** choice (`spec-design-administration.md`) with a clear warning. Do not implement licensing checks as API auth.
- **REQ-AUT-042**: Browser **Control** surface (local web UI, also offline-capable from the app) must operate: Looks, macros, audio (playlists + transport), capture, **screens** (local graphics output toggles — not NDI/SDI power), playlists (view + active item; item **select** may be view-only if specified — **ChurchPresenter Control shall allow playlist item take if the HTTP command exists**; playlist browse is required), timers, messages, **three transport lanes** (presentation/media, audio, announcements), stage (layout per screen + stage message), props, **instance identity**. Bind **localhost** (e.g. `/v1/control`) by default. LAN IP+port is a Settings choice. Do **not** require a vendor domain (e.g. control.propresenter.com).
- **REQ-AUT-043**: **Remote** server contracts (Application) must be complete enough to build a mobile client: slides (library + playlist browse, take, next), timers, macros, props, messages, audio, libraries/playlists, stage layouts/messages, notes, customizable tabs, **Follow Presentation**, **lock** (hides clears and the overflow menu), eraser/clear for layers **and** named clear groups, Looks. Follow Presentation, lock, and tab layout are **client preferences**; live state remains server-owned.
- **REQ-AUT-044**: Control Screen toggle affects **system/local graphics** outputs assigned to audience/stage screens, not NDI or SDI enablement (`spec-design-outputs-broadcast.md`).

### Network Link

- **REQ-AUT-050**: Network Link groups instances by group id. **No master is required**; any healthy member may send commands.
- **REQ-AUT-051**: Addressing uses **stable ids** (presentation, playlist item, macro, prop, timer, layout, Look, feature id). **Forbidden:** Show Controls alignment by panel **index**, or “third icon means timers.”
- **REQ-AUT-052**: Instance identity + heartbeat/health. Version/content compatibility warnings when ids are missing on a peer.
- **REQ-AUT-053**: Conflict handling: last-writer-wins per `intentTimestamp` + `sequenceId` with operator diagnostic when two peers mutate the same slot within a short window; do not silently fork live state. Go-to-next **timers** on one machine do not automatically take linked content unless the command is replicated (explicit setting default: do not replicate timer-driven next unless enabled).
- **REQ-AUT-054**: Discovery on the LAN or manual IP/port. Network disabled → Link unhealthy, local show continues.

- **CON-AUT-001**: Do not implement external automation clouds as required dependencies.
- **CON-AUT-002**: Do not require sACN.
- **CON-AUT-003**: Do not use Show Controls visual order as a wire protocol.
- **CON-AUT-004**: Do not add a second executor for “just remotes.”
- **GUD-AUT-001**: Idempotent commands where practical (`ShowProp` if already shown = success).
- **GUD-AUT-002**: `validateOnly` for Control dry-runs.
- **PAT-AUT-001**: Adapter → `LiveCommand` → bus → executor → `ActionBatch` → snapshot → frames.
- **PAT-AUT-002**: Query APIs return read models, never XAML tree dumps.

### WinUI and executor isolation

- **REQ-AUT-060**: WinUI view models call `ICueDispatcher` / `ILiveCommandBus` only. `LiveCommandExecutor` is not constructed in code-behind. Direct `ProgramRenderService` take-live from a click handler is a spec violation.
- **REQ-AUT-061**: Keyboard shortcuts enqueue commands with `source.type: Keyboard` and shortcut id in `detail`.
- **REQ-AUT-062**: Command log is queryable for Diagnostics (`spec-design-administration.md`). Retention: at least the last N commands in memory (N ≥ 200) plus optional ring-file; must include failures with reason codes.
- **REQ-AUT-063**: `previewOnly` / `validateOnly`: run validation and expansion, return `ActionResult`, do not mutate snapshot.
- **REQ-AUT-064**: Macro collections used by MIDI index maps are **local snapshots** of order at map-edit time or live order — the map document must record which. Default: live order of the **named collection**, documented in Settings. Network Link still uses ids.
- **REQ-AUT-065**: Stream Deck pages may show Look name, timer remaining, capture health by **subscribing to read models**, not by scraping WinUI automation trees.
- **REQ-AUT-066**: HTTP OpenAPI (or equivalent route table) is served from the app when network is enabled (localhost or LAN). TCP does not require HTTP clients.
- **REQ-AUT-067**: Error codes: `UnknownMacroId`, `UnknownCommandKind`, `StageOnlyRejectedForKind` (e.g. StartCapture remains audience-side), `BusBackpressure`, `BindAddressDenied`, `NetworkLinkUnknownId`, `TimecodeUnlocked`, `CalendarPreconditionFailed`.
- **REQ-AUT-068**: Browser Control may be a packaged webview or local static files; it must work **offline** against localhost. It must not require `control.*` vendor domains.
- **REQ-AUT-069**: Remote `Follow Presentation` is a client flag: the client viewport tracks server active occurrence. The server does not store per-client follow state as live production truth.

## 4. Interfaces & Data Contracts

### LiveCommand (canonical)

```json
{
  "kind": "TakePlaylistOccurrence",
  "source": { "type": "Remote", "detail": "tablet-2", "remoteAddress": "10.0.0.22" },
  "targetScope": { "playlistId": "pl_sunday", "itemId": "occ_3", "slideId": "sld_12" },
  "deliveryMode": "StageAndAudience",
  "correlationId": "c7e2…",
  "intentTimestamp": "2026-08-30T18:00:00.000Z",
  "previewOnly": false
}
```

Application types: `Backend/Commands/LiveCommandModels.cs`, `LiveCommandBus`, `LiveCommandExecutor`.

### TCP line protocol

```text
{"url":"/v1/stage/message","method":"POST","body":{"text":"2 minutes"}}<CR><LF>
{"url":"/v1/stage/message","data":{"active":true}}<CR><LF>
```

Chunked: `{"url":"/v1/clock","chunked":true}` then repeated `data` lines until disconnect.

### HTTP/Control query examples

| Method | Path | Read model |
|--------|------|------------|
| GET | `/v1/instance` | Instance identity, version, network bind |
| GET | `/v1/looks` | Looks + `activeLookId` |
| POST | `/v1/looks/{id}/live` | Activate Look |
| GET | `/v1/macros` | Macros by collection (ids) |
| POST | `/v1/macros/{id}/run` | Run macro |
| GET | `/v1/transport` | Three lanes: presentationMedia, audio, announcements |
| POST | `/v1/transport/{lane}/play` | Play/pause/seek/restart |
| GET | `/v1/capture` | Health green/yellow/red, elapsed, screenId |
| POST | `/v1/capture/start` | Start configured capture |
| GET | `/v1/screens` | Screens + local graphics enabled flags |
| GET | `/v1/playlists` | Playlists + items + active occurrence |
| GET | `/v1/timers` | Timer runtime |
| POST | `/v1/messages/{id}/show` | Show message + tokens |
| GET | `/v1/stage` | Assignments + stage message |
| GET | `/v1/props` | Props + `isActive` |
| POST | `/v1/commands` | Generic `LiveCommand` envelope |

Remote adds: library browse, slide grid take, notes, Follow Presentation cursor, custom view definitions **stored on the client**, clear groups.

### Remote contract completeness (server must implement)

| Area | Queries | Commands |
|------|---------|----------|
| Slides | Library list, presentation slides, playlist items, active + next | Take slide, next/prev, Follow is client-side |
| Timers | List + state | Start/stop/reset/configure kind, duration, overrun |
| Macros | List by collection (ids) | Run by id |
| Props | List + isActive | Toggle/show/hide by id |
| Messages | Templates + tokens | Show with token map; clear |
| Audio | Bin/playlists + lane transport | Trigger cue; play/pause/seek |
| Libraries/playlists | Full browse | Take occurrence (not destructive delete from Remote v1 unless authorized later) |
| Stage | Screens + layouts + message | Set layout by id; show/hide stage message |
| Notes | Slide notes for current/next | Read-only |
| Clears | Layer + groups | Clear by id |
| Looks | List + active | Make live by id |
| Custom views | None on server | Client-only tab layout |

### Action kinds (palette / slides / macros / markers)

TakeSlide, TriggerMediaCue, TriggerAudioCue, ActivateLiveVideo, ShowMessage, HideMessage, ShowProp, HideProp, ToggleProp, StartTimer, StopTimer, ResetTimer, ActivateLook, SetStageLayout, SendStageMessage, RunMacro, ClearLayer, ClearGroup, StartCapture, StopCapture, SetDeliveryMode, TransportPlay, TransportPause, TransportSeek, GoToMarker.

New kinds require this spec’s test: enqueue → snapshot assertion + source metadata.

### MIDI index map (local only)

```json
{
  "startNote": 0,
  "collectionId": "mc_sunday",
  "mode": "NotePlusIntensity",
  "targets": "MacrosInCollection"
}
```

Network Link must send `{ "macroId": "mac_walkin" }`, not `{ "index": 4 }`.

### Network Link hello

```json
{
  "instanceId": "inst_a",
  "groupId": "grp_sanctuary",
  "protocolVersion": 1,
  "health": "Healthy"
}
```

## 5. Acceptance Criteria

- **AC-AUT-001**: Given a macro that switches a Look, shows a prop, and starts a timer, When triggered from Show Controls, a slide action, HTTP, and MIDI (via local map), Then the resulting snapshot layer/timer/Look state matches for the same initial snapshot.
- **AC-AUT-002**: Given `deliveryMode: StageOnly` on Take next, When executed, Then audience layers are unchanged and stage current/next providers advance.
- **AC-AUT-003**: Given every take-live from the Show page, When the command log is read, Then each entry has `source.type` and `correlationId` (never empty).
- **AC-AUT-004**: Given a video cue with a marker at 00:00:10 with a ShowMessage action, When playhead crosses 10s forward, Then the message shows via the bus (`source: Marker`).
- **AC-AUT-005**: Given a running timeline, When the operator manually clears Media, Then media stays cleared (override) and the timeline records a skipped/overridden action rather than forcing media back without policy.
- **AC-AUT-006**: Given timecode loss, When lock drops, Then health is loss, commands stop scheduling from timecode, and the UI shows lock/loss — the app does not exit.
- **AC-AUT-007**: Given a calendar item at 08:55 to take an announcement loop, When the clock reaches 08:55, Then that batch is enqueued with `source: Calendar` and no external-service automation types exist in the schema.
- **AC-AUT-008**: Given API bound to localhost, When a LAN client connects to the machine’s LAN IP, Then the connection fails until LAN bind is enabled in Settings.
- **AC-AUT-009**: Given TCP `{"url":"/v1/instance"}` + CRLF, When the server responds, Then one JSON line with `data` containing instance identity.
- **AC-AUT-010**: Given Control, When the operator starts capture and changes a Look, Then both go through `LiveCommand` and capture health is visible.
- **AC-AUT-011**: Given two Network Link peers, When A runs macro `mac_walkin`, Then B runs the same **id**; reordering Show Controls on A does not change what B executes.
- **AC-AUT-012**: Given two peers sending opposite Look activations in the same second, When both apply, Then one Look is active, a conflict diagnostic is logged, and no split-brain slots remain.

## 6. Test Automation Strategy

- **Test levels**: Unit — command envelope, executor serialization, StageOnly isolation, macro expansion, marker crossing, calendar enqueue, TCP line parser, Network Link id routing vs index rejection. App — bus + router integration. Packaged — keyboard shortcut → command log; Control not required in CI.
- **Frameworks**: xUnit, FluentAssertions, Moq. Fake time for calendar/timecode.
- **Coverage**: `LiveCommandBus` / `LiveCommandExecutor` / action expansion tagged `AUT`. Every new command kind needs a round-trip test (enqueue → snapshot assertion).
- **Forbidden in tests as product paths**: driving live state via reflection into `ProgramRenderService`.
- **CI**: Core + App tests. Hardware MIDI/DMX: `[Trait("Category","Hardware")]` opt-in.

## 7. Rationale & Context

If remotes, macros, and the Show page each mutate players, Sunday recovery is impossible. One executor makes “what is live?” answerable and makes Control/Remote cheap to add.

Source metadata is a production feature: the tech booth needs to know a tablet fired Clear All.

Index maps exist because lighting consoles think in channels. They are **local adapters**. Network Link using indexes is how volunteer reordering silently switches “Timers” for “Macros” on the other PC — hence stable ids.

Localhost-default API lets a church run unlocked and still not expose the sanctuary PC to Wi-Fi guests until they opt into LAN bind. That is not licensing.

StageOnly exists so a worship leader can preview the next verse on confidence without flashing it in the room.

Calendar is a batch enqueue, not a streaming vendor. Churches already have wall clocks.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-AUT-001**: Stream Deck SDK (optional hardware).
- **EXT-AUT-002**: Windows MIDI APIs / user-supplied loopback (rtpMIDI/loopMIDI are operator OS setup, not in-app vendors).
- **EXT-AUT-003**: Art-Net/DMX adapter library at the host edge.
- **EXT-AUT-004**: Optional timecode input device/API.

### Third-Party Services

None required.

### Infrastructure Dependencies

- **INF-AUT-001**: `System.Threading.Channels.Channel<LiveCommand>` + executor hosted in Application.
- **INF-AUT-002**: HTTP listener (Kestrel or equivalent in-process) and TCP server, both optional at startup based on Settings.

### Data Dependencies

- **DAT-AUT-001**: Macro/slide-action/marker DTOs in presentations and `.cpsupport`.
- **DAT-AUT-002**: Machine-local MIDI/DMX maps and API bind address (`spec-design-administration.md`).

### Technology Platform Dependencies

- **PLT-AUT-001**: .NET on Windows; WinUI host only marshals and adapts devices.

### Compliance Dependencies

- **COM-AUT-001**: LAN bind warning is an operator safety setting, not a license gate.

## 9. Examples & Edge Cases

```text
Slide take batch:
  1. Replace Slide payload (frozen prepared cue)
  2. Optional media action → Media slot
  3. Optional SetStageLayout
  4. Optional RunMacro (nested batch, same correlationId)
```

**Nested macros.** Cap recursion; circular macro A→B→A is a validation error.

**Marker on loop.** Default: crossing 00:00:00 after loop may re-fire 00:00:00 markers if configured; tests must lock the default.

**TCP partial line.** Buffer until CRLF; do not JSON-parse incomplete lines.

**chunked clock.** Client disconnect stops the stream; server must not leak tasks.

**MIDI intensity.** Value selects index within the mapped collection; out-of-range = no-op + diagnostic, not wrap-around unless documented.

**DMX folders.** `Library/Folder/Playlist` is not a DMX index; flattened playlists only.

**Network Link missing id.** Peer B lacks `mac_walkin`: B reports `UnknownId`, A shows peer health warning, A’s local execution still succeeds.

**Go To Next timer.** Local timer advancing slides does not enqueue Network Link takes unless `replicateTimerAdvance` is true (default false).

**Bus overflow.** HTTP returns `BusBackpressure` / 503; UI click still tries enqueue and shows a toast if rejected.

**validateOnly Look.** Returns which screens would change routing without Make Live.

**Slide action StageOnly.** A slide can carry `deliveryMode: StageOnly` so confidence advances with the speaker while the house still shows the previous chorus.

**Calendar DST.** Store timezone id on the calendar item; fire in local church timezone, not UTC-only wall confusion. Missed fire while app was closed: on startup, do not dump all missed batches; log `CalendarMissedWhileClosed` once per item.

**TCP `method` default.** If omitted, treat as GET for query urls and reject POST-only urls.

**Control playlist take.** If Control playlist view is browse-only in a given build, the **HTTP** `TakePlaylistOccurrence` route must still exist for Remote.

**Agent anti-patterns.** Do not implement “Network Link” by sending Show Controls tab index. Do not add sACN “while we’re in DMX.” Do not call external automation services. Do not put API keys in `.cpres`. Do not authorize APIs with a license check. Do not `launch_app` to test Control — use packaged verification (`spec-process-verification.md`).

## 10. Validation Criteria

1. No live mutation path bypasses `LiveCommand`.
2. Source metadata and correlation ids are always present.
3. StageOnly does not write audience slots.
4. Macros/slide actions/markers/timeline/calendar/hardware/API share the executor.
5. HTTP + TCP contracts exist; TCP is CRLF JSON lines.
6. Default API bind is localhost; LAN is a setting.
7. Control covers the listed surfaces including three transport lanes and instance identity.
8. Remote contracts are sufficient for a later mobile client (including Follow Presentation).
9. Network Link uses stable ids; Show Controls order is irrelevant on the wire.
10. No sACN requirement, no external automation dependency, no licensing auth.
11. Tests tagged `AUT` pass; verification per `spec-process-verification.md`.

## 11. Related Specifications / Further Reading

- [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)
- [spec-design-stage-operator.md](spec-design-stage-operator.md)
- [spec-design-administration.md](spec-design-administration.md)
- [spec-architecture-runtime.md](spec-architecture-runtime.md)
- [spec-process-implementation-roadmap.md](spec-process-implementation-roadmap.md)
- [spec-process-verification.md](spec-process-verification.md)
- [spec-architecture-winui-host.md](spec-architecture-winui-host.md)
