---
title: Outputs, Screens, and Broadcast Routing
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-02
owner: ChurchPresenter
tags:
  - design
  - outputs
  - broadcast
  - winui
---

# Introduction

This specification defines the **target-state** output system for ChurchPresenter on Windows (WinUI 3 / .NET). Agents implement logical screens, fixed audience layers, Looks, endpoint transports, alpha key, capture, and diagnostics. The native host paints frames; the application runtime owns routing, live payloads, and health. This document is the contract for `OutputHosts`, `DisplayAreaWatcher`, and `ProgramRenderService`.

## 1. Purpose & Scope

**Purpose.** Specify how ChurchPresenter renders production video and delivers it to local displays, NDI, SDI, placeholders, capture files, and RTMP — without conflating a logical screen with a WinUI window, monitor id, or capture device.

**Audience.** WinUI/.NET implementation agents working in `apps/windows/ChurchPresenter`, `ChurchPresenter.Application` (`Backend/Output`, `Backend/Rendering`, pipeline), and `ChurchPresenter.Core` (portable screen/Look records).

**In scope.**

- Logical `OutputScreen` vs `OutputEndpoint` vs `ScreenMapping`.
- Audience vs stage screen categories (stage composition is specified in `spec-design-stage-operator.md`; this spec owns screen identity, mapping, and frame subscription).
- Fixed visual layer stack and the non-visual Audio layer.
- Look routing matrix (layer × audience screen, optional per-screen theme variant).
- Screen types: Single, Mirror, Grouped, Edge Blend — **modeled** even when later phases implement hardware calibration.
- Alpha encoding (straight vs premultiplied), SDI key/fill, NDI alpha, optional HDMI/DP alpha as an endpoint capability.
- NDI v6 same-subnet discovery; Blackmagic SDI capability discovery.
- Capture of **one** logical screen to disk or RTMP with green/yellow/red health.
- Identify-screens; maximum **8 unique outputs**.
- Screen fallback (default black); background-color-above-media diagnostic.
- Announcements as a destination layer; Mask as a composition constraint.

**Out of scope.** macOS hosts, Syphon, licensing. Stage layout scene graphs, Show Controls, and LiveCommand shapes are owned by sibling design specs; this spec consumes their outputs as frames and commands.

**Assumptions.** One installer, one machine, Windows App SDK. Offline Sunday: local displays, Looks, and capture-to-disk work with no network. NDI, SDI (driver), RTMP, and LAN APIs degrade with diagnostics when the network or driver is absent.

## 2. Definitions

| Term | Definition |
|------|------------|
| **OutputScreen** | Logical render target (Main, Stream, Lobby, Confidence, …). Identity is a stable GUID, not a HWND or monitor path. Owns `RenderSize`, category (Audience \| Stage), screen type, fallback color, and diagnostics. |
| **OutputEndpoint** | Delivery target: local display (`DisplayArea`), placeholder, NDI sender, SDI (Blackmagic), capture consumer, or RTMP session. |
| **ScreenMapping** | Binding of one screen to zero or more endpoints. |
| **Unique output** | One enabled endpoint that receives a distinct physical or transport signal. The product supports at most **8** simultaneous unique outputs. |
| **Audience screen** | Crowd- or program-facing screen. Layer visibility is controlled by the active **Look**. |
| **Stage screen** | Confidence/operator screen. Composition is controlled by a **stage layout**, not the Look matrix. |
| **Look** (`LookPreset`) | Saved routing matrix: rows = layer kinds, columns = audience screens, cells = visible / hidden plus optional slide-layer theme variant. |
| **Layer** | Fixed compositing slot. Not a user-defined arbitrary layer. |
| **LayerKind** | `LiveVideo`, `Media`, `Slide`, `Announcements`, `Props`, `Messages`, `Mask`, plus non-visual `Audio`. |
| **Screen fallback** | Opaque (or negotiated-transparent) root surface **below** all content layers. Default for opaque local displays: **black**. |
| **Identify** | Temporary overlay on each mapped endpoint showing screen name, endpoint name, and index so operators can match boxes to projectors. |
| **Placeholder endpoint** | Virtual destination used when hardware is not attached; still counts toward unique-output planning but does not consume a physical signal. |
| **AlphaMode** | `None`, `Straight`, or `Premultiplied` encoding of the delivered frame. |
| **Key/fill** | SDI pair: fill = color, key = alpha (or device-internal downstream key). |
| **ProgramRenderService** | App-lifetime compositor: one canonical `LayerStackHost` per logical screen at `RenderSize`. Implements audience and stage host adapters. |
| **OutputHost** | Passive WinUI window/page that mirrors `GetScreenSurface` (or equivalent) for a mapped local-display endpoint. |
| **Capture session** | Single consumer that encodes **one** logical screen to disk or RTMP. |

## 3. Requirements, Constraints & Guidelines

### Screens, endpoints, and capacity

- **REQ-OUT-001**: Every render target is an `OutputScreen` with a stable id, display name, `Audience` or `Stage` category, screen type (`Single` \| `Mirror` \| `Grouped` \| `EdgeBlend`), nominal `RenderSize`, fallback color, and health.
- **REQ-OUT-002**: Every delivery target is an `OutputEndpoint` with a stable id, kind (`LocalDisplay` \| `Placeholder` \| `Ndi` \| `Sdi` \| `Capture` \| `Rtmp`), capability flags, and health. A WinUI `AppWindow`, `DisplayArea.Id`, NDI source name, or DeckLink port is a **binding**, never the screen id.
- **REQ-OUT-003**: `ScreenMapping` maps one screen to zero, one, or many endpoints according to screen type. Unmapped screens remain in the topology and render to the canonical compositor for preview/capture eligibility.
- **REQ-OUT-004**: The product shall support at most **8 unique outputs** enabled at once. Creating a ninth unique output is rejected with an operator-visible error. Placeholders that are not sending a signal do not consume a unique-output slot until enabled against hardware or a transport.
- **REQ-OUT-005**: Screen Configuration is the operator surface for create/rename/delete screens, assign endpoints, Identify, and per-screen performance stats (internal vs actual frame rate).
- **REQ-OUT-006**: Identify paints a high-contrast label on every currently mapped local-display (and optionally NDI/SDI) endpoint until dismissed or timed out. Identify does not change live layer payloads or Looks.

### Audience vs stage

- **REQ-OUT-010**: Audience screens compose the fixed layer stack under the active Look. Stage screens compose a stage-layout scene graph (`spec-design-stage-operator.md`). They share `ProgramRenderService` / `RenderSize` infrastructure but **must not** share Look cells.
- **REQ-OUT-011**: Toolbar/system-display toggles may enable/disable **local-display** audience and stage endpoints. NDI and SDI endpoints stay enabled while configured; they are not toggled off by the same graphics-output switch.

### Screen types (model even if calibrated later)

- **REQ-OUT-020**: **Single** — one render, one endpoint.
- **REQ-OUT-021**: **Mirror** — one render, multiple endpoints; primary endpoint is leftmost in configuration; all mirrors share the same composed frame.
- **REQ-OUT-022**: **Grouped** — one render distributed across a rectangular grid of endpoints (video wall). The model stores grid rows/columns, cell rects in screen pixel space, and bezels. Implementation may land in a later phase; the schema and Look columns still treat the group as **one** logical screen.
- **REQ-OUT-023**: **Edge Blend** — one render across overlapping projectors. The model stores overlap width, blend mode (`Linear` \| `Cubic` \| `Quadratic`), radius, intensity, and black-level/color adjustment. Perfect photometric blends are not guaranteed; diagnostics must state that calibration is operator-owned.

### Fixed layers and z-order

- **REQ-OUT-030**: Visual composition order, **bottom → top**: `LiveVideo` → `Media` → `Slide` → `Announcements` → `Props` → `Messages` → `Mask`. **Audio** participates in clears, transport, and routing but is **not** a visual stack slot.
- **REQ-OUT-031**: Each visual layer (except Mask) is a slot with `{ PreparedCue, SourceLineage, Transition, ClearOverride, PriorPayload }`. Only the layer router writes slots (`spec-design-automation-control.md` / runtime).
- **REQ-OUT-032**: **Mask** is a per-screen composition constraint applied after the content stack, not an ordinary cue stacked as pixels among slides.
- **REQ-OUT-033**: Slide/presentation **background color** lives on the Slide layer and therefore sits **above** Media. If background color is enabled and a Media payload is live, the composer **must** emit diagnostic `OUT-DIAG-BG-COVERS-MEDIA`. Foreground media objects that are slide-embedded objects are Slide-layer content, not Media-layer.
- **REQ-OUT-034**: **Announcements** are a separate presentation lane. A presentation may declare destination `Presentation` (default) or `Announcements`. Looks must enable Announcements on the intended audience screens. Clearing announcements must not clear Slide unless a clear group includes both (`spec-design-stage-operator.md`).

### Fallback and host surfaces

- **REQ-OUT-040**: For opaque local-display audience/stage outputs, screen fallback defaults to **black**. Clearing layers reveals fallback, never the Windows desktop or an uninitialized transparent host.
- **REQ-OUT-041**: Alpha/key, some capture, and broadcast endpoints may negotiate transparency as an **endpoint capability**. Transparency is never implied by clearing a content layer.
- **REQ-OUT-042**: `ProgramRenderService` owns one canonical compositor per logical screen at topology `RenderSize`. Audience and stage `OutputHosts` **mirror** `GetScreenSurface`; they do not own a second live pipeline or a second `MediaPlayer` identity for the same slot.
- **REQ-OUT-043**: Unchanged `(ScreenId, EndpointId, Bounds/Mode)` must not recreate layer slots, reattach content, or rebind players (`endpoint stability`).
- **REQ-OUT-044**: `DisplayAreaWatcher` (Windows App SDK) is the host adapter for monitor connect/disconnect, bounds, and work-area changes. Hot-plug updates endpoint health and may remap; it must not rewrite `OutputScreen` identities.

### Looks

- **REQ-OUT-050**: Look matrix: rows = `LayerKind` (visual + Audio as a routing/clear participant), columns = configured **audience** screens only (stage screens are not Look columns). Slide/presentation cell = include checkbox **plus optional alternate theme** (not a second Theme Library). Mask cell = **which-mask dropdown** (or none), not only a boolean. Other visual layers = include/exclude.
- **REQ-OUT-051**: Activating a Look (`Make Live`, slide action, macro, API) **reroutes** existing live payloads. It must not mutate documents, selection, or frozen prepared cues. **Taking a different presentation/slide SHALL NOT change the active Look** unless that slide or a macro includes a Look action.
- **REQ-OUT-052**: Look presets are unlimited in count, named, renameable, and deletable. Active Look id is live-session state.
- **REQ-OUT-053**: Identify in the Looks editor highlights which layers will appear on which screens without taking a different Look live unless the operator confirms Make Live.
- **REQ-OUT-054**: Look activation MAY cross-dissolve between the previous and next routing (operator-controlled duration slider, including 0 = instant). Instant remains valid; a non-zero dissolve SHALL interpolate visibility/theme-variant application without duplicating live payloads.
- **REQ-OUT-055**: Host surfaces to edit/activate Looks SHALL include: toolbar Looks control (mustache/face chrome), Screens > Live / Make Live, and **Ctrl+Shift+1** (US QWERTY; same physical chord as Ctrl+!). Configure Screens SHALL be **Ctrl+Alt+1**. Stage Layout Editor SHALL be **Ctrl+4**.

### Alpha and broadcast endpoints

- **REQ-OUT-060**: Render frames carry `AlphaMode`: `None` (opaque), `Straight` (unassociated alpha; fill keeps full color), or `Premultiplied` (RGB already multiplied by alpha). Content **interpretation** of inbound media/NDI with alpha is a separate field from **output encoding**.
- **REQ-OUT-061**: **SDI** endpoints use Blackmagic capability discovery (device present, modes, key/fill, internal vs external key). Typical external key: one logical DeckLink screen, two physical signals (fill + key). Internal key: device as downstream keyer with video in/out. Missing driver → endpoint health `Unhealthy` with recovery hint, not a crash.
- **REQ-OUT-062**: **NDI** output is NDI **v6**. Discovery assumes **same subnet** and OS firewall allowing discovery. Health includes version, discovered/sending state, subnet/network hints, CPU/bandwidth warnings, and loopback-test status. NDI alpha is **one** network stream; receivers interpret alpha.
- **REQ-OUT-063**: **HDMI/DP (system display) alpha** is an **optional** `EndpointCapability`. When unsupported, the operator cannot assign that display as a key source. When supported, any graphics output may be designated as the key for another output (key/fill over HDMI/DP). Frame-sync is not guaranteed unless the GPU path reports it; diagnostics must say so.
- **REQ-OUT-064**: There is **no Syphon** endpoint kind.

### Capture and RTMP

- **REQ-OUT-070**: Capture encodes **exactly one** logical screen (audience or stage) at a time. Starting a second capture is rejected or stops the first — never two concurrent encode sessions in v1.
- **REQ-OUT-071**: Destination is **disk file** (path, codec, resolution, frame rate; default resolution matches captured screen) **or RTMP/RTMPS** (URL, stream key stored as machine-local secret, optional presets). No required encoder product. Do not require a vendor domain or Syphon recorder.
- **REQ-OUT-072**: Capture **subscribes** to the same resolved frames as `ProgramRenderService`; it must not fork a semantic pipeline. Capture resolution/fps MAY override the logical screen `RenderSize` for the encode only; program output stays at screen `RenderSize`.
- **REQ-OUT-073**: Health: **green** = healthy encode/stream, **yellow** = dropped frames or degraded bitrate, **red** = lost connection, disk full, or stopped unexpectedly. Elapsed time, dropped-frame count, and bitrate SHALL be visible on operator preview.
- **REQ-OUT-074**: Start/stop capture is a `LiveCommand` so UI, macros, keyboard, HTTP/TCP, and Control surfaces share one executor.
- **REQ-OUT-075**: Disk/stream video codec SHALL be **H.264** for opaque capture. Windows alpha capture SHALL use **HAP Alpha** (no ProRes on Windows). Presets SHALL include at least 360p30 through 1080p60. Alpha capture is optional and only when the captured screen’s endpoints support transparency.

### Diagnostics

- **REQ-OUT-080**: Queryable per screen: logical id, mapped endpoints, Look routing (audience), stage layout id (stage), layer visibility, cleared vs live, fallback, `RenderSize`, internal FPS, output FPS, last error category (render \| endpoint \| network \| driver \| media).
- **REQ-OUT-081**: Missing NDI network, missing Blackmagic driver, and RTMP disconnect must surface in the diagnostics UI (`spec-design-administration.md`), not only logs.

- **CON-OUT-001**: Do not implement Syphon.
- **CON-OUT-002**: Do not use a monitor id or HWND as `OutputScreen.Id`.
- **CON-OUT-003**: Do not treat stage screens as Look columns.
- **CON-OUT-004**: Do not reveal the Windows desktop when all content layers are cleared on an opaque local display.
- **GUD-OUT-001**: Prefer dedicated gigabit Ethernet for NDI; document this in operator diagnostics copy, do not hard-fail Wi-Fi.
- **GUD-OUT-002**: Placeholder endpoints exist so Looks and playlists can be built off-site.
- **PAT-OUT-001**: Command → router → snapshot → `AudienceFrameSet`/`StageFrameSet` → host adapter → endpoint. Previews, capture, and NDI/SDI consume the same frames.
- **PAT-OUT-002**: Host apply is per-slot diff; unaffected layers keep playing.

### WinUI host apply (agents)

- **REQ-OUT-090**: `ProgramRenderService` is an app-lifetime singleton. It implements `IProgramRenderService`, `IAudienceHostAdapter`, and `IStageHostAdapter`. It parents one `LayerStackHost` per logical screen on an always-composing, opacity-0 anchor (for example on `MainWindow`) so composition continues when output windows are minimized.
- **REQ-OUT-091**: Audience and stage `OutputHosts` are **mirrors**: `AppWindow` + `OverlappedPresenter` or `FullScreenPresenter`, content is `MirrorSurfaceView` bound to `GetScreenSurface(screenId)`. Hosts implement `IOutputHostTargetAware` and apply `OutputHostFrameLayout` for letterbox/fill. Operator preview is a separate in-tree `ProgramOutputSurface` card (REQ-WIN-022), not an output window.
- **REQ-OUT-092**: `DisplayAreaWatcher` subscription is owned by a display adapter service, not by each output page. On `Changed`, the service updates endpoint health and bounds; `ProgramRenderService` may update `RenderSize` for that screen; it must not recreate unrelated screens’ slots.
- **REQ-OUT-093**: Operator preview uses the same publisher: mixed/media live state mirrors `GetScreenSurface`; slide-only states may re-raster via `OutputPreviewSlideSharpenLayer` at preview-slot pixels. Preview is never authoritative live state.
- **REQ-OUT-094**: First-frame gating for video on a visual layer: do not reveal the Media/LiveVideo slot until `MediaPlaybackItem.OpenOperationCompleted` (or equivalent) reports ready. The prior payload or fallback remains visible. Warm take-live of an already-ready binding targets ~50 ms (`spec-process-verification.md`).
- **REQ-OUT-095**: Screen Configuration and Looks editors dispatch `LiveCommand`s for Make Live, enable endpoint, Identify, and start/stop capture. They may call document services for saving Look/screen **records**; they must not poke compositor internals.
- **REQ-OUT-096**: Optional per-screen overlay: internal FPS and actual output FPS when “performance statistics” is enabled in Settings (machine or user pref). Stats are chrome, not part of the captured frame unless capture includes OS overlay (it must not).
- **REQ-OUT-097**: Bit depth and HDR are **endpoint capabilities** stored on the mapping. Unsupported modes fail validation with a diagnostic; they are not silent fallbacks.
- **REQ-OUT-098**: Live video **inputs** (cameras, NDI in, SDI in) are cue sources for the LiveVideo layer (`spec-design-media-audio.md` when present). This spec requires the layer slot, Look column, and health; device enumeration is host adapter work.
- **REQ-OUT-099**: Error codes (command results): `OutputCapacityExceeded`, `EndpointMissing`, `DriverMissing` (Blackmagic), `NetworkUnavailable` (NDI/RTMP), `AlphaNotSupported`, `CaptureAlreadyRunning`, `InvalidLookCell`, `ScreenTypeNotImplemented` (grouped/blend renderer not yet applied — record still valid).

### Operator Output Setup UI

- **REQ-OUT-100**: Output Setup lists Audience and Stage groups. Add screen: Single (default), Mirror, Grouped, Edge Blend. Add endpoint: System display, Placeholder, NDI, SDI. Hardware tab: device, mode, size, alpha tab (`None` / `Straight` / `Premultiplied`), key/fill when capable.
- **REQ-OUT-101**: Looks editor: matrix, Enable Identify, rename/delete presets, Make Live, per-cell Slide theme variant dropdown. Unexpected “wrong format on stream” troubleshooting copy must mention Look theme variant.
- **REQ-OUT-101a**: Slide theme variant fallback is **not silent**. When a Look routes a Slide cell to a theme variant that is not present in the live presentation's theme (`slideThemeVariantId` unresolvable), the program output uses the base scene and the per-layer diagnostics for that cell record an error that names the missing variant and points to the Look theme variant in Output Setup (see REQ-OUT-097). The framed layer payload keeps the requested `ThemeVariantId` so the Look row and the routing stay intact.
- **REQ-OUT-102**: Capture settings: source screen picker (any audience or stage screen), disk vs RTMP, codec/resolution/frame rate, start now vs start later. Live button and Screens menu share commands.

## 4. Interfaces & Data Contracts

### Canonical WinUI types (target)

| Concern | Location |
|---------|----------|
| Canonical compositor | `Adapters/Rendering/Pipeline/ProgramRenderService.cs` (`IProgramRenderService`) |
| Audience/stage windows | `Views/OutputHosts/` (`AudienceOutputWindow`, `ProgramOutputSurface`, `StageOutputPage`) |
| Display hot-plug | Host adapter wrapping `Microsoft.UI.Windowing.DisplayAreaWatcher` |
| Portable screens/Looks | `ChurchPresenter.Application/Backend/Output/` + Core configuration JSON |
| Capture/RTMP | Host `Adapters/Capture/` consuming frame publisher; commands in Application |

### `OutputScreen` (portable + runtime)

```json
{
  "id": "scr_main",
  "name": "Main Room",
  "category": "Audience",
  "screenType": "Single",
  "renderSize": { "width": 1920, "height": 1080 },
  "fallbackColor": "#000000",
  "grid": null,
  "edgeBlend": null
}
```

`grid` is required for `Grouped`; `edgeBlend` for `EdgeBlend`. `renderSize` is native pixels when mapped to a connected display; placeholders default to 1920×1080 unless configured.

### `OutputEndpoint` (machine-local binding + capabilities)

```json
{
  "id": "ep_hdmi_1",
  "kind": "LocalDisplay",
  "displayAreaId": "{machine-local}",
  "capabilities": {
    "fullscreen": true,
    "alpha": false,
    "audio": true,
    "hdr": false,
    "keyFill": false
  },
  "health": "Healthy"
}
```

NDI example capabilities: `{ "alpha": true, "audio": true, "ndiVersion": 6 }`. SDI: `{ "keyFill": true, "internalKey": false, "modes": ["1080i59.94", "1080p29.97"] }`.

### Look matrix cell

```json
{
  "lookId": "look_sunday",
  "screenId": "scr_stream",
  "layers": {
    "LiveVideo": false,
    "Media": false,
    "Slide": true,
    "Announcements": false,
    "Props": true,
    "Messages": true,
    "Mask": true,
    "Audio": true
  },
  "slideThemeVariantId": "theme_lower_third"
}
```

### Frame publisher

`IScreenFramePublisher.GetScreenSurface(screenId)` returns the composition visual/surface for mirrors, operator preview, stage screen-preview widgets, and capture. Subscribers never call `LayerRouter`.

### Capture command payload

```json
{
  "kind": "StartCapture",
  "screenId": "scr_main",
  "destination": "Rtmp",
  "rtmpUrl": "rtmp://...",
  "profile": { "width": 1920, "height": 1080, "frameRate": 30, "audio": "stereo" }
}
```

Stream keys are **not** stored in portable `.cpsupport`. They live in machine-local secrets (`spec-design-administration.md`).

### Layer z-order constant

Agents must use a single ordered list in Application, e.g. `LayerZOrder.VisualBottomToTop = [LiveVideo, Media, Slide, Announcements, Props, Messages, Mask]`.

### Edge blend and grouped records (schema even if renderer is later)

```json
{
  "screenType": "EdgeBlend",
  "edgeBlend": {
    "overlapPx": 200,
    "mode": "Cubic",
    "radius": 0.5,
    "intensity": 0.8,
    "blackLevel": 0.12
  }
}
```

```json
{
  "screenType": "Grouped",
  "grid": { "rows": 2, "columns": 2, "bezelPx": 12, "cells": [
    { "endpointId": "ep_a", "row": 0, "column": 0 }
  ]}
}
```

### Identify command

```json
{ "kind": "IdentifyOutputs", "durationMs": 5000, "source": { "type": "Ui" } }
```

### NDI endpoint health

```json
{
  "kind": "Ndi",
  "ndiVersion": 6,
  "sameSubnet": true,
  "discoveryAllowed": true,
  "sending": true,
  "loopbackOk": null,
  "health": "Yellow",
  "hints": ["HighCpu", "HighBandwidth"]
}
```

### Capture session state

```json
{
  "active": true,
  "screenId": "scr_main",
  "destination": "Disk",
  "path": "D:/captures/sunday.mp4",
  "health": "Green",
  "droppedFrames": 0,
  "elapsedMs": 540000
}
```

## 5. Acceptance Criteria

- **AC-OUT-001**: Given two audience screens and a Look that sends Slide+Media to Main and Slide-only with a variant theme to Stream, When the operator takes a lyric slide live, Then Main shows slide+media and Stream shows the variant theme without a second presentation document.
- **AC-OUT-002**: Given all content layers cleared on an opaque HDMI audience screen, When the operator views that display, Then the image is the configured fallback (default black), not the Windows desktop.
- **AC-OUT-003**: Given a live Media payload and an enabled slide background color, When frames compose, Then media is covered by the background color and `OUT-DIAG-BG-COVERS-MEDIA` is present on diagnostics.
- **AC-OUT-004**: Given eight unique outputs already enabled, When the operator enables a ninth, Then the command fails with a capacity error and no endpoint is added.
- **AC-OUT-005**: Given Identify is invoked, When local-display endpoints are mapped, Then each shows a unique label until timeout/dismiss, and live payloads are unchanged.
- **AC-OUT-006**: Given a Mirror screen with two local displays, When a slide is taken live, Then both endpoints show the same composed frame from one compositor.
- **AC-OUT-007**: Given capture is running to RTMP and frames drop, When health is queried, Then status is yellow; when the connection is lost, Then status is red.
- **AC-OUT-008**: Given NDI v6 send on a machine with no network, When the endpoint is enabled, Then health is unhealthy with a network diagnostic and local displays continue.
- **AC-OUT-009**: Given Blackmagic hardware without Desktop Video, When SDI is selected, Then discovery reports missing driver and the endpoint is Unhealthy.
- **AC-OUT-010**: Given an announcement presentation targeted to Announcements and a Look that enables Announcements only on Lobby, When that presentation plays, Then Lobby shows announcements and Main slide/media are unaffected.
- **AC-OUT-011**: Given `AlphaMode = Straight` on an SDI key/fill endpoint, When a lower-third with transparency is live, Then fill carries unassociated color and key carries alpha; switching to Premultiplied multiplies fill by alpha.
- **AC-OUT-012**: Given a Grouped or EdgeBlend screen record imported from `.cpsupport` before that phase’s renderer exists, When Output Setup opens, Then the screen type is preserved, a diagnostic states implementation status, and Looks still have one column for that logical screen.
- **AC-OUT-013**: Given a warm media cue already first-frame ready, When taken live to a screen with Media routed on, Then time from command enqueue to visible slot swap is within the warm take-live budget (~50 ms) and other layers do not restart.
- **AC-OUT-014**: Given Identify running, When capture is active, Then the Identify overlay is **not** burned into the capture encode.
- **AC-OUT-015**: Given `DisplayAreaWatcher` reports a display removed and re-added, When the same `displayAreaId` returns, Then the previous mapping reattaches without creating a new `OutputScreen` id.

## 6. Test Automation Strategy

- **Test levels**: Unit (router, Look matrix, z-order, fallback, capacity, alpha metadata); Application (frame composer diagnostics, capture session state machine); Packaged E2E (Identify, dual-window mirror, fallback black) per `spec-process-verification.md`.
- **Frameworks**: xUnit, FluentAssertions, Moq. Benchmarks in `tests/ChurchPresenter.Rendering.Benchmarks` for compose/apply.
- **Test data**: In-memory `OutputScreen`/`LookPreset` graphs; fake `IScreenFramePublisher`; no real NDI/SDI in unit tests. Hardware tests are optional traits, never CI-blocking.
- **Coverage**: Layer router and Look application must have reference-area tests tagged `OUT` / this spec id. Warm take-live ~50 ms and first-frame gating remain pipeline tests; this spec adds composer z-order and fallback tests.
- **CI**: `dotnet test` Core + App on every change; packaged launch is agent verification, not a substitute for unit tests.
- **Performance**: Unchanged endpoints must not rebind players; `loopGapMs` is media-owned but capture must not reset the canonical player.

## 7. Rationale & Context

Church production needs **one** live show routed differently to the room, a stream, and a lobby. Encoding that as three presentations fails under time pressure. Looks plus fixed layers match operator mental models: content is live in slots; screens choose what to show.

Screens must outlive cables. Placeholders and portable `.cpsupport` records let a volunteer build Sunday off-site. Endpoints are messy (GPU, NDI, DeckLink); isolating them as bindings keeps the content graph clean.

Z-order `LiveVideo → Media → Slide → …` makes camera backgrounds sit under media under lyrics. Putting slide background color on the Slide layer (above Media) is an explicit, diagnosable choice so operators can find “missing” media.

Alpha is split into interpretation vs encoding because a switcher expecting straight key will fringe-premultiplied fill. HDMI/DP alpha is optional because most consumer GPUs cannot emit a reliable key over HDMI; forcing it would lie in the UI.

Capture is a subscriber so recording cannot drift from what the congregation sees. One-screen-at-a-time keeps GPU/encode cost predictable on church PCs.

The eight-output cap matches typical sanctuary + overflow + stream + stage + utility feeds without implying an unbounded video-wall product in v1.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-OUT-001**: Windows display topology — `DisplayArea` / `DisplayAreaWatcher` for local-display endpoints.
- **EXT-OUT-002**: NDI SDK v6 — send/receive on the local subnet; discovery may fail without network.
- **EXT-OUT-003**: Blackmagic Desktop Video — SDI I/O and key/fill; capability discovery only; no other SDI vendors required.

### Third-Party Services

- **SVC-OUT-001**: Generic RTMP ingest URL — operator-supplied; no vendor account in-product.

None.

### Infrastructure Dependencies

- **INF-OUT-001**: Packaged WinUI 3 app identity (MSIX / Windows App SDK) for output windows and display APIs.
- **INF-OUT-002**: GPU compositor (Win2D + Composition) via `ProgramRenderService`.

### Data Dependencies

- **DAT-OUT-001**: Portable Looks, logical screens, masks, announcement destination flags in support/presentation documents.
- **DAT-OUT-002**: Machine-local endpoint bindings, RTMP secrets, display ids (`spec-design-administration.md`).

### Technology Platform Dependencies

- **PLT-OUT-001**: .NET + WinUI 3 + Windows App SDK on Windows. No macOS host in this specification.

### Compliance Dependencies

- **COM-OUT-001**: None beyond operator-owned copyright display of **local** metadata on slides (`spec-design-administration.md`). No automated reporting export.

## 9. Examples & Edge Cases

```text
Look "Sunday":
  Main (Audience, Single → HDMI-1): LiveVideo off, Media on, Slide on, Announcements off, Props on, Messages on, Mask on
  Stream (Audience, Single → NDI): Media off, Slide on + theme_lower_third, Props on, Messages on
  Lobby (Audience, Single → HDMI-2): Announcements on, others off
  Confidence (Stage → HDMI-3): stage layout "Band" (not a Look column)
```

**Hot-plug.** Projector unplugged: endpoint `Missing`; screen id unchanged; compositor keeps `RenderSize` last-known or configured fallback; preview still available; Identify skips missing endpoints.

**Mirror vs Grouped.** Mirror duplicates the full frame. Grouped crops/assigns sub-rects. Agents must not implement Grouped as N independent screens each with their own Look column.

**Edge blend overlap.** Blend width consumes overlap; effective visual width < sum of projector widths. Store both raw endpoint sizes and computed content rect.

**NDI loopback.** Operator can view the NDI send locally to isolate app vs network vs receiver.

**Second capture.** `StartCapture` while a session is active returns `CaptureAlreadyRunning` with the current `screenId`.

**Alpha on opaque HDMI.** Assigning Straight/Premultiplied to a local display without `capabilities.alpha` is a validation error.

**Announcement under other layers.** If Main’s Look still enables Slide under Announcements, those layers still composite by z-order; lobby-only announcements require Slide/Media **off** on that screen.

**Capacity.** Seven local displays + one NDI = 8 unique outputs. An additional placeholder that is not enabled does not block; enabling it as a ninth send fails.

**DisplayAreaWatcher storm.** A laptop lid / GPU driver may fire many topology events. Debounce reconciliation; identity of `OutputScreen` must not churn; only `displayAreaId` bindings update.

**Fullscreen vs overlapped.** Local-display audience endpoints typically use `FullScreenPresenter` on the target `DisplayArea`. Operator MainWindow stays overlapped. Closing MainWindow must not dispose `ProgramRenderService` until process exit.

**Preview vs capture.** Capture encodes the canonical `RenderSize` frame. Operator preview may be smaller. Tests must not treat preview pixel size as program output size.

**SDI Media Express.** If Blackmagic Media Express cannot see the device, ChurchPresenter must show the same class of failure (driver/device), not a generic “output error.”

**NDI input vs output.** NDI send is an endpoint. NDI receive is a live-video **input** cue. They share the SDK but not identity.

**Mask + fallback.** Mask clips content layers; fallback remains unless the mask is defined to include the root (default: mask does not punch to the Windows desktop).

**Look Make Live during capture.** Capture continues on the same `screenId`; routing changes may change what is encoded (correct). Capture must not restart solely because a Look changed.

**Announcement destination vs Look.** Targeting a presentation to Announcements without enabling that layer on any screen is valid; diagnostics should warn “announcement live but not routed.”

**HDR mismatch.** Mapping an HDR-capable display with an SDR `RenderSize` pipeline is allowed; capability flags record HDR off until an explicit HDR mode is selected.

**Agent anti-patterns.** Do not parent a second `LayerStackHost` in `AudienceOutputWindow`. Do not use `Window.Current` monitor APIs instead of `DisplayArea`. Do not name screens after `\\\\.\\DISPLAY1`. Do not add a Syphon enum value “for later macOS.”

## 10. Validation Criteria

A build complies with this specification when:

1. Screen ids are stable across display rearrangements; only bindings change.
2. Audience Look routing and stage layouts are separate; no Look cell for stage screens.
3. Visual z-order matches REQ-OUT-030; Audio is non-visual.
4. Opaque local outputs use black (or configured) fallback; desktop never shows through.
5. Background-color-above-media diagnostic fires when applicable.
6. Unique outputs cannot exceed 8.
7. Identify works without mutating live payloads.
8. NDI is v6 with same-subnet discovery diagnostics; SDI uses Blackmagic capability discovery; no Syphon type exists.
9. Capture is one screen, disk or RTMP, with green/yellow/red health, sharing canonical frames.
10. Grouped/EdgeBlend types exist in the model and packages even if renderer calibration is later-phase.
11. Unit tests tagged to this spec pass; packaged verification follows `spec-process-verification.md` when OutputHosts change.
12. Streaming licensing gates are absent.

## 11. Related Specifications / Further Reading

- [spec-design-stage-operator.md](spec-design-stage-operator.md)
- [spec-design-automation-control.md](spec-design-automation-control.md)
- [spec-design-administration.md](spec-design-administration.md)
- [spec-design-authoring.md](spec-design-authoring.md)
- [spec-design-media-audio.md](spec-design-media-audio.md)
- [spec-architecture-output.md](spec-architecture-output.md)
- [spec-architecture-rendering.md](spec-architecture-rendering.md)
- [spec-architecture-winui-host.md](spec-architecture-winui-host.md)
- [spec-process-implementation-roadmap.md](spec-process-implementation-roadmap.md)
- [spec-process-verification.md](spec-process-verification.md)
- [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md)
