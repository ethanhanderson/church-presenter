---
title: ChurchPresenter Live Runtime Architecture
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-04
owner: ChurchPresenter
tags: [architecture, app]
---

# Introduction

This specification defines the target-state live runtime for ChurchPresenter. Every live behavior — take, clear, Look, stage layout, overlay, timer, capture, transport — travels one serial command path from a typed source to a host adapter. The runtime lives in `ChurchPresenter.Application`. WinUI shall dispatch through `ICueDispatcher` and shall not call `CuePipelineRuntime` directly. Live payloads freeze at take-live; `ContentInvalidated` never dispatches `ReplaceLayerPayload`.

## 1. Purpose & Scope

**Purpose.** Give coding agents a single, testable command pipeline so keyboard, macros, Network Link, MIDI, and the Show deck cannot diverge, and so source edits cannot mutate the congregation’s frame.

**Audience.** Agents implementing `ChurchPresenter.Application` (`Backend/Commands`, `Backend/Pipeline/`) and thin WinUI adapters that enqueue commands.

**In scope.**

- Single path: Command source → `LiveCommand` → validation → `ActionBatch` → `CueRequest` → CuePreparation → `PreparedCue` → `LayerRouter` → `LiveSessionSnapshot` → FrameComposer → HostAdapter → Endpoint.
- `LiveCommand` fields, `LiveCommandSourceKind` expansion, serial bus with back-pressure.
- Cue subtypes, prepared-cue stamps, layer slots, source vs live decoupling.
- Transport lanes, clear-active projection, macro/slide-action expansion, cold-start warming, timing diagnostics.

**Out of scope.** External service APIs, licensing, macOS hosts, ProPresenter export, Syphon, and Look/screen topology details owned by [Output](spec-architecture-output.md) and raster policy owned by [Rendering](spec-architecture-rendering.md).

**Assumptions.** WinUI 3 + Windows App SDK + .NET 10. `ChurchPresenter.Application` has no `Microsoft.UI.*`. Visual z-order per [Product model](spec-architecture-product-model.md).

## 2. Definitions

| Term | Definition |
|---|---|
| **LiveCommand** | Sole boundary for live-state changes. Immutable after enqueue except bus stamps. |
| **LiveCommandSource** | `{ Kind, Id, Actor }` describing who or what issued the command. |
| **LiveCommandSourceKind** | Operator, Keyboard, SlideAction, Macro, Marker, Timeline, Timecode, Calendar, Remote, Api, Device, NetworkLink, Capture. |
| **Device** | MIDI, DMX, or Stream Deck (and equivalent local control surfaces) mapped to commands. |
| **ActionBatch** | Normalized set of `LiveAction` values from one command or expansion, sharing `CorrelationId`. |
| **CueRequest** | `{ CueKind, LayerKind, ContentRef, Overrides, RoutingHints, Transition, Triggers }` entering preparation. |
| **CuePreparation** | Deterministic pass that materializes an immutable `PreparedCue` from documents, themes, tokens, and resources. |
| **PreparedCue** | Immutable, layer-typed snapshot: compiled scene and/or playback descriptor plus retained hot resources. |
| **Source cue** | Latest prepared snapshot for a `ContentRef`, used for thumbnails, previews, hover warm, and the next take. |
| **Live payload** | `PreparedCue` frozen in a layer slot at take-live. Program output truth for that slot. |
| **LayerRouter** | Sole writer of audience layer slots inside `LiveSessionSnapshot`. |
| **Layer slot** | `{ PreparedCue, SourceLineage, EnterTimestamp, Transition, ClearOverride, PriorPayload }`. |
| **LiveSessionSnapshot** | Immutable production truth after an applied batch. Diffs drive composition and host apply. |
| **FrameComposer** | Builds `AudienceFrameSet` and `StageFrameSet` from the snapshot + Looks + masks. |
| **HostAdapter** | Native apply of composed frames. Contract: `ApplyFrame`, `EnsureSurfaces`, `BindPlayer`, `RaiseHealth`, `Shutdown`. |
| **ICueDispatcher** | Host-facing enqueue API. WinUI view models call this; they do not call `CuePipelineRuntime`. |
| **CuePipelineRuntime** | Internal pipeline owner (bus drain, prepare, route, compose). Application-internal. |
| **ContentInvalidated** | Content-change-bus event that stale-marks **source** cache entries only. |
| **ReplaceLayerPayload** | Router action reserved for command-driven slot replacement (retake/refresh/recovery). |
| **Transport lane** | Presentation/Media Files, Audio Files, or Announcements. Tab selection does not change Looks or clear layers. |
| **Clear active** | Projection: true iff at least one of the action’s target layers has live content. |

## 3. Requirements, Constraints & Guidelines

- **REQ-RT-001**: All live mutations shall follow: Command source → `LiveCommand` → validation → `ActionBatch` → `CueRequest` → CuePreparation → `PreparedCue` → `LayerRouter` → `LiveSessionSnapshot` → FrameComposer → HostAdapter → Endpoint.
- **REQ-RT-002**: `LiveCommand` shall include `Id`, `Kind`, `Source` (kind + id + actor), `Target`, payload, transition, look, clear, stage, overlay, timer, capture (each present when that kind requires it), `CorrelationId`, timestamps (`IntentTimestamp`, `EnqueueTimestamp`), and a monotonic `Sequence` assigned by the bus.
- **REQ-RT-003**: `LiveCommandSourceKind` shall include Operator, Keyboard, SlideAction, Macro, Marker, Timeline, Timecode, Calendar, Remote, Api, Device, NetworkLink, and Capture. Device covers MIDI, DMX, and Stream Deck. Do not collapse Marker/Timeline/Timecode/Calendar into a single Automation kind in the contract.
- **REQ-RT-004**: The command bus shall be serial: many producers, one executor, arrival order, applied against the latest `LiveSessionSnapshot`. The bus shall apply back-pressure (bounded channel). Producers shall never block the WinUI UI thread waiting for execution.
- **REQ-RT-005**: Validation and authorization shall run inside the executor against the snapshot, not against transient UI state.
- **REQ-RT-006**: Cue subtypes shall exist for slide, media, audio, live video, announcement, prop, mask, and message. Each subtype declares `LayerKind` and must not write a different layer’s slot.
- **REQ-RT-007**: Every `PreparedCue` shall stamp `ContentVersion`, `ThemeVersion`, `ResourceStamp`, and `CueOverridesHash`. Cache keys shall include layer, content ref, routing hash, and stamp.
- **REQ-RT-008**: Each audience layer slot shall store `PreparedCue`, `SourceLineage`, `EnterTimestamp`, `Transition`, `ClearOverride`, and `PriorPayload`.
- **REQ-RT-009**: `LayerRouter` shall be the only writer of audience layer slots. Hosts, preview, capture, and content services shall not assign slot payloads.
- **REQ-RT-010**: Take-live shall copy the then-current source `PreparedCue` into the slot. Re-taking the same identity is a normal replacement using the transition hierarchy (per-cue → presentation/asset → Show default), not an in-place edit of the current frame.
- **REQ-RT-011**: `ContentInvalidated` shall mark source cache entries stale and re-prepare in the background for future takes, thumbnails, and previews. It shall never dispatch `ReplaceLayerPayload`.
- **REQ-RT-012**: Transport lanes shall be Presentation/Media Files, Audio Files, and Announcements. Switching the selected transport tab shall not change Looks, retarget content, or clear layers.
- **REQ-RT-013**: Transport commands (Play, Pause, Seek, Restart, marker jump) shall be `LiveCommand` values targeting the selected lane. Hosts shall not mutate `MediaPlayer` objects except inside HostAdapter in response to runtime player identity.
- **REQ-RT-014**: Clear-control `IsActive` shall be true only when a target layer has live content. It shall not reflect recent button press, selection, or output refresh.
- **REQ-RT-015**: Macros and slide actions shall expand to an `ActionBatch` whose actions share one `CorrelationId`. The batch shall apply against one snapshot so frames are coherent.
- **REQ-RT-016**: Preparation shall run off the UI thread. Cold-start warming shall be hinted by selection change, hover, drawer open, look-ahead (next arrangement/playlist cue), and macro fan-out.
- **REQ-RT-017**: The runtime shall publish `prepareTimeMs`, `routeTimeMs`, `composeTimeMs`, `applyTimeMs`, `mediaReadyTimeMs`, and `loopGapMs` per take or per slot as applicable.
- **REQ-RT-018**: Implementation placement: `ChurchPresenter.Application/Backend/Commands` and `ChurchPresenter.Application/Backend/Pipeline/`. Hosts call `ICueDispatcher`. `CuePipelineRuntime` shall not be called from WinUI (`ChurchPresenter` project).
- **REQ-RT-019**: Look changes shall reroute existing slot payloads and must not mutate slot payloads or documents.
- **REQ-RT-020**: Clears target a layer or configured clear group and retain `PriorPayload` when recovery is supported. `Clear All` is a configured clear group, not a hardcoded special case outside that model.
- **REQ-RT-021**: Replacing a payload on one layer shall not restart other layers (slide advance must not restart Media or Audio).
- **REQ-RT-022**: `IsSelectionLive` shall compare identity **and** stamp, not merely slide id.
- **REQ-RT-023**: Rejected commands shall surface a reason plus `CorrelationId`. Accepted commands shall be visible to audit/replay consumers.
- **REQ-RT-024**: **Next-build** shall be a `LiveCommand` kind that advances `BuildIndex` (and compiled visibility) on the frozen Slide or Announcements `PreparedCue` without a new take-live, without mutating the source document, and without restarting Media, Audio, Live Video, or in-slide `LiveSurface` players whose media id is unchanged. When no remaining builds exist, next-build is a no-op (or follows presentation Go To Next if that slide action is attached). Next-slide remains a separate take of the next arrangement slide ([slide objects](spec-architecture-slide-objects.md) REQ-OBJ-061).
- **REQ-RT-025**: **One canonical render per screen.** Take-live shall resolve the composed frame set **exactly once**: `FrameComposer.Compose` is the single frame-resolution point for a command's snapshot. The render engine shall be a pure state transformer — `Apply` updates `LiveSessionSnapshot` and shall NOT independently resolve a second frame set or persist frames to a write-only store with no readers. Hosts, preview, capture, and content services apply the composed frames produced by that one resolution; they shall not re-resolve per consumer.
- **CON-RT-001**: WinUI 3 + Windows App SDK + .NET 10 only. Command bus mapping is `System.Threading.Channels.Channel<LiveCommand>` drained by a worker; UI marshal uses host `DispatcherQueue` only for host apply, not for executor logic.
- **CON-RT-002**: No external-service command sources are required. Calendar/Timeline/Timecode are local schedulers.
- **CON-RT-003**: `ChurchPresenter.Application` shall not reference `Microsoft.UI.*`.
- **GUD-RT-001**: Warm the full managed media catalog at bootstrap; drawer open should raise priority, not discover the library for the first time.
- **GUD-RT-002**: Query snapshots should notify hosts only when observable product state changes (layers, clears, Look, stage, players, endpoints, diagnostics).
- **GUD-RT-003**: Clear-action read models use durable ids (`clear-layer-{LayerKind}` or clear-group id). Status changes update `IsActive` in place.
- **PAT-RT-001**: Source document → source prepared cues (cache) → live layer payloads (frozen). Three distinct lifetimes.
- **PAT-RT-002**: Bounded channel + single executor. If the channel is full, remote/API/Device/NetworkLink producers degrade (drop or nack with back-pressure) rather than grow without bound.
- **PAT-RT-003**: HostAdapter methods: `ApplyFrame`, `EnsureSurfaces`, `BindPlayer`, `RaiseHealth`, `Shutdown`.
- **SEC-RT-001**: Remote, Api, Device, and NetworkLink commands use the same validator as Operator commands. Unauthenticated listeners default off.
- **SEC-RT-002**: Preview/validate mode on `LiveCommand` shall not mutate the snapshot.

## 4. Interfaces & Data Contracts

### 4.1 Pipeline

```text
Command source
  -> LiveCommand
  -> validation / authorization / preview
  -> ActionBatch
  -> CueRequest
  -> CuePreparation
  -> PreparedCue
  -> LayerRouter
  -> LiveSessionSnapshot
  -> FrameComposer
  -> HostAdapter
  -> Endpoint
```

### 4.2 LiveCommand

```csharp
sealed record LiveCommand
{
    Guid Id { get; init; }
    LiveCommandKind Kind { get; init; }
    LiveCommandSource Source { get; init; }  // Kind, Id, Actor
    LiveCommandTarget Target { get; init; }
    RenderPayloadDescriptor? Payload { get; init; }
    LayerTransitionState? Transition { get; init; }
    LookPreset? Look { get; init; }
    ClearCommand? Clear { get; init; }
    string? StageLayoutId { get; init; }
    OverlayContentState? Overlay { get; init; }
    TimerSnapshot? Timer { get; init; }
    CaptureSessionState? Capture { get; init; }
    string? CorrelationId { get; init; }
    DateTimeOffset IntentTimestamp { get; init; }
    DateTimeOffset EnqueueTimestamp { get; init; }  // bus stamp
    long Sequence { get; init; }                     // bus stamp, monotonic
}

enum LiveCommandSourceKind
{
    Operator, Keyboard, SlideAction, Macro, Marker,
    Timeline, Timecode, Calendar, Remote, Api, Device,
    NetworkLink, Capture
}
```

`LiveCommandKind` includes at least: SetLayerPayload, Clear, SetLook, SetStageLayout, SetOverlayState, SetTimerState, SetCaptureSessionState, TransportControl.

### 4.3 CueRequest and PreparedCue stamp

```csharp
enum CueKind { Slide, Media, Audio, LiveVideo, Announcement, Prop, Mask, Message }

sealed record CueRequest
{
    CueKind CueKind { get; init; }
    OutputLayerKind LayerKind { get; init; }
    ContentRef ContentRef { get; init; }
    IReadOnlyDictionary<string, string>? Overrides { get; init; }
    string? RoutingHints { get; init; }
}

sealed record PreparedCueStamp
{
    string ContentVersion { get; init; }
    string ThemeVersion { get; init; }
    ResourceStamp ResourceStamp { get; init; }
    string CueOverridesHash { get; init; }
}
```

### 4.4 Layer slot and snapshot (illustrative)

```json
{
  "lookId": "look-sanctuary",
  "layers": {
    "Slide": {
      "preparedCue": { "stamp": { "contentVersion": "12", "themeVersion": "3", "resourceStamp": "rs-9", "cueOverridesHash": "h1" } },
      "sourceLineage": { "contentRef": "slide:pres-1/s-12", "displayName": "Verse 2" },
      "enterTimestamp": "2026-08-30T18:01:02Z",
      "transition": { "kind": "Dissolve", "durationMs": 250 },
      "clearOverride": false,
      "priorPayload": null
    }
  },
  "transport": {
    "selectedLane": "PresentationMediaFiles",
    "presentationMediaFiles": { "playing": true, "positionMs": 12040 },
    "audioFiles": { "playing": false },
    "announcements": { "playing": false }
  }
}
```

### 4.5 Placement

```text
ChurchPresenter.Application/Backend/Commands/     # LiveCommand models, executor types
ChurchPresenter.Application/Backend/Pipeline/     # bus, cues, routing, compose, diagnostics
  Commands/   LiveCommandBus, ICueDispatcher
  Cues/       CueRequest, CuePreparation, PreparedCue cache
  Routing/    LayerRouter, LiveSessionSnapshot
  Rendering/  FrameComposer
  HostAdapter/ IAudienceHostAdapter, IStageHostAdapter
ChurchPresenter.Application/Services/Pipeline/    # CuePipelineRuntime (internal)
ChurchPresenter (WinUI)                           # calls ICueDispatcher only
```

## 5. Acceptance Criteria

- **AC-RT-001**: Given a Show click and a MIDI Device note mapped to the same slide, When both enqueue, Then both are `LiveCommand` values with distinct `Source.Kind` (Operator vs Device) and the executor applies them in `Sequence` order.
- **AC-RT-002**: Given a bounded full channel, When a NetworkLink client enqueues, Then the producer receives back-pressure or a nack and the UI thread is not blocked.
- **AC-RT-003**: Given a slide with a media action and a Look change in one macro, When the macro runs, Then one `ActionBatch` with a shared `CorrelationId` updates Slide, Media, and Look against a single snapshot.
- **AC-RT-004**: Given a live Slide payload at stamp v3, When the operator edits the slide to v4, Then `ContentInvalidated` re-prepares source cues and thumbnails, the slot remains v3, and no `ReplaceLayerPayload` is dispatched.
- **AC-RT-005**: Given the same slide id live at v3 and selected at v4, When a read model computes `IsSelectionLive`, Then the result is false.
- **AC-RT-006**: Given Media playing and Slide advancing, When the slide take completes, Then the Media slot player identity and position are unchanged.
- **AC-RT-007**: Given Announcements playing, When the operator selects the Presentation/Media Files transport tab, Then Looks are unchanged, no layer clears, and Play/Pause targets the Presentation/Media Files lane only.
- **AC-RT-008**: Given Slide live and Media empty, When clear-button read models update, Then Clear Slide is active and Clear Media is inactive, regardless of which slide is selected.
- **AC-RT-009**: Given selection of the next playlist item, When hover and look-ahead fire, Then CuePreparation runs off the UI thread and a subsequent take of a warm cue does not block UI.
- **AC-RT-010**: Given a take-live, When diagnostics are published, Then `prepareTimeMs`, `routeTimeMs`, `composeTimeMs`, `applyTimeMs`, and (for media) `mediaReadyTimeMs` and `loopGapMs` are present.
- **AC-RT-011**: Given WinUI ShowViewModel, When a slide is taken live, Then the call graph reaches `ICueDispatcher` and does not reference `CuePipelineRuntime`.
- **AC-RT-012**: Given a preview-mode `LiveCommand`, When the executor runs, Then the snapshot is unchanged and a dry-run `ActionBatch` is returned.

## 6. Test Automation Strategy

- **Test levels**: Unit tests for expansion, routing, stamps, invalidation, transport lanes, clear-active projection, and bus sequencing. Integration tests for prepare + route + compose without WinUI. Host tests only for dispatcher wiring.
- **Frameworks**: xUnit, FluentAssertions, Moq. Do not use MSTest. Mock `ICueDispatcher` in host tests; mock HostAdapter in runtime tests.
- **Test data**: In-memory snapshots with independent layer slots; stamped `PreparedCue` pairs (v3 live / v4 source); bounded channel of capacity 1 for back-pressure; macros that fan out three actions.
- **Timing**: Tests may assert diagnostic fields exist and that `loopGapMs` is recorded at loop boundaries; do not assert wall-clock budgets in unit tests unless a fake clock is injected.
- **CI**: xUnit on Application pipeline assemblies every PR.
- **WinUI E2E**: Transport tab does not clear layers; clear buttons track layer truth; take-live from Show. Use `scripts/windows/` + winapp CLI. Never F5 or `dotnet run`.
- **Coverage**: REQ-RT-001 through REQ-RT-024 mapped to tests. Architectural test: WinUI project must not compile against `CuePipelineRuntime`.

## 7. Rationale & Context

A live room has many hands on the same output: the operator, a Stream Deck, a lyric-cue keyboard, a scheduled clock, and a balcony Network Link client. If each surface writes players or layers directly, the last writer wins in undefined ways and recovery becomes guesswork. One serial executor against one snapshot makes cause and effect auditable via `CorrelationId` and `Sequence`.

Back-pressure exists because remotes can outrun a 50 ms dissolve. Blocking the UI thread would freeze the one surface the operator uses to recover.

Source/live decoupling exists because worship operators edit while presenting. Auto-replacing the live frame would show half-typed lyrics. `ContentInvalidated` therefore warms the next take without touching program output.

Separate transport lanes exist because announcement playback must not steal the media scrubber, and switching a tab must never be interpreted as a Look or clear.

Cold-start warming exists because a first-time take that opens a decoder on click is a production failure. Timing diagnostics exist because gapless loop regressions are invisible until Sunday.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: Local MIDI/DMX/Stream Deck devices as `Device` sources.
- **EXT-002**: Network Link peers (stable-id replication) as `NetworkLink` sources.
- **EXT-003**: Local HTTP/TCP control as `Api` sources (optional, default off).

### Third-Party Services

- None.

### Infrastructure Dependencies

- **INF-001**: .NET thread pool for CuePreparation.
- **INF-002**: `System.Threading.Channels` for the serial bus.
- **INF-003**: `Microsoft.Extensions.Caching.Memory` (or equivalent size-limited cache) for source `PreparedCue` entries with declared size cost.

### Data Dependencies

- **DAT-001**: Portable documents and support records via [Product model](spec-architecture-product-model.md).
- **DAT-002**: Resource stamps from the content/file layer for cache keys.

### Technology Platform Dependencies

- **PLT-001**: .NET 10. Host marshal: WinUI `DispatcherQueue` for apply only.
- **PLT-002**: Windows Media APIs are used inside HostAdapter, not inside `LayerRouter`.

### Compliance Dependencies

- **COM-001**: No licensing checks on command execution.

## 9. Examples & Edge Cases

```text
// Macro expansion (shared CorrelationId)
LiveCommand { Kind = RunMacro, Source.Kind = Operator, CorrelationId = "c-9" }
  -> ActionBatch {
       CorrelationId = "c-9",
       Actions = [
         SetLayerPayload Slide,
         SetLayerPayload Media,
         SetLook "Stream"
       ]
     }

// Invalidation must not replace live
ContentInvalidated(slide s-12, v4)
  -> PreparedCueCache.Stale(s-12)
  -> Re-prepare source for s-12
  -> LayerRouter: no-op
```

**Edge cases.**

- Cold take (no warm cache): executor waits for preparation on a worker; UI thread stays responsive; other layers keep playing.
- Duplicate take of the live identity after edit: prepare vNext, `ApplyPreparedCue` with normal transition; `PriorPayload` retained for recovery if configured.
- Marker at media timeline fires `LiveCommandSourceKind.Marker` while operator also clicks: both enqueue; sequence order wins; do not coalesce unless payloads are identical and policy says so.
- Capture source starting a recording issues `LiveCommandSourceKind.Capture` for session state; it must not fork a second pipeline (see [Output](spec-architecture-output.md)).
- Keyboard repeat while a dissolve is in flight: later commands still enqueue; executor applies them in order; do not drop on the UI thread.
- Empty `ActionBatch` after validation failure: snapshot unchanged; diagnostic + `CorrelationId` published.

## 10. Validation Criteria

1. One code path from `ICueDispatcher` to HostAdapter; no host-local layer writers.
2. `LiveCommandSourceKind` contains all kinds in REQ-RT-003.
3. `PreparedCue` stamp has four fields in REQ-RT-007.
4. Tests prove `ContentInvalidated` never calls `ReplaceLayerPayload`.
5. Tests prove transport tab selection does not emit Look or Clear commands.
6. Tests prove clear `IsActive` tracks layer occupancy only.
7. WinUI project has no compile-time use of `CuePipelineRuntime`.
8. Application project has no `Microsoft.UI.*`.
9. Diagnostics fields in REQ-RT-017 are populated on take-live of a media cue.
10. Section 5 ACs pass in xUnit; host-visible ACs use `scripts/windows/` + winapp CLI.

## 11. Related Specifications / Further Reading

- [Product model](spec-architecture-product-model.md)
- [Output](spec-architecture-output.md)
- [Rendering](spec-architecture-rendering.md)
- [Slide objects](spec-architecture-slide-objects.md)
- [Authoring / Show](spec-design-authoring.md)
- [Automation / Control](spec-design-automation-control.md)
- [Media](spec-design-media-audio.md)
- [Outputs / Looks / capture](spec-design-outputs-broadcast.md)
- [Stage](spec-design-stage-operator.md)
- [Import](spec-design-import.md)
