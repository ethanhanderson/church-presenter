---
title: ChurchPresenter Output Architecture
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-02
owner: ChurchPresenter
tags: [architecture, app]
---

# Introduction

This specification defines the target-state output architecture for ChurchPresenter. Output is four independent decisions: what is live, which layer it occupies, which logical screen composes it, and which endpoint delivers it. Audience and stage are different compositor products. Looks are routing matrices. Capture consumes resolved frames. Host windows keep stable identity so players are not rebound when topology is unchanged.

## 1. Purpose & Scope

**Purpose.** Keep routing, delivery, and compositing separable so a Look change cannot recreate windows, a capture session cannot fork the pipeline, and a placeholder screen cannot leak the Windows desktop.

**Audience.** Agents implementing output topology, Looks, stage assignment, HostAdapter apply, and endpoint transports in `ChurchPresenter.Application` and WinUI host adapters.

**In scope.**

- `OutputScreen`, `OutputEndpoint`, `ScreenMapping`, `EndpointCapability`.
- Audience vs stage; screen arrangements Single, Mirror, Grouped, EdgeBlend.
- Endpoint kinds: SystemDisplay, Placeholder, Ndi, Sdi, Capture, RtmpStream.
- Looks (rows = layers, columns = audience screens), Make Live / activate Look reroute.
- Screen fallback, slide background-above-media diagnostic, per-screen Mask.
- Announcements lane, props persistence, messages vs stage messages.
- Capture: one session per configured screen, resolved frames only.
- Stable output window identity; HostAdapter contract; Identify mode.
- Capacity: at least eight unique logical outputs per machine.

**Out of scope.** Syphon. macOS. Licensing. Cue pipeline internals except where HostAdapter and FrameComposer meet [Runtime](spec-architecture-runtime.md). Raster math owned by [Rendering](spec-architecture-rendering.md).

## 2. Definitions

| Term | Definition |
|---|---|
| **Live content** | Frozen `PreparedCue` in a layer slot. Decision 1. |
| **Layer** | `OutputLayerKind` slot. Decision 2. Visual order: LiveVideo, Media, Slide, Announcements, Props, Messages, Mask. Audio last in `OutputLayerStack.BottomToTop` (non-visual). |
| **Logical screen** | `OutputScreen`: named render target with `Id`, `Kind` (Audience \| Stage), `RenderSize`. Decision 3. Survives monitor unplug. |
| **Endpoint** | `OutputEndpoint`: delivery target. Decision 4. |
| **ScreenMapping** | One `ScreenId` → zero or more `EndpointId`s. |
| **EndpointCapability** | Flags: local window, placeholder, audio, capture, transparency, key/fill, mirroring, grouping, edge blend, HDR, bit depth, user toggle. Alpha/key is never implied by a clear. |
| **Screen arrangement** | How a logical screen binds displays: Single, Mirror, Grouped, EdgeBlend. |
| **Look** | Audience routing matrix. Rows = `OutputLayerKind`, columns = audience screens. Cell = enabled + optional theme/layout variant. |
| **Stage layout** | Stage-screen dashboard. Separate compositor product from audience Frames. |
| **Screen fallback** | Surface below all routed layers. Default black for opaque local displays. Clears reveal fallback, not the OS desktop. |
| **Mask** | Per-screen compositing constraint applied after content layers. Not ordinary slide content. |
| **Identify mode** | Operator mode that labels/flashes each mapped screen so physical displays can be matched to `OutputScreen` names. |
| **Stable window identity** | Unchanged `(ScreenId, EndpointId, bounds/mode)` must not recreate layer slots or rebind players. |
| **HostAdapter** | `ApplyFrame`, `EnsureSurfaces`, `BindPlayer`, `RaiseHealth`, `Shutdown`. |
| **Capture session** | Consumer of a screen’s resolved frames. One session per configured screen. |
| **Announcement lane** | Independent presentation lane with destination metadata, routed by Looks onto the Announcements layer. |
| **Prop** | Persistent reusable overlay on the Props layer; survives slide changes. |
| **Message** | Operator-triggered audience overlay on the Messages layer. Distinct from stage messages. |
| **Stage message** | Text sent to stage layouts / stage screens; not the audience Messages layer unless a command targets both (`StageAndAudience`). |

## 3. Requirements, Constraints & Guidelines

- **REQ-OUT-001**: Output shall treat live content, layer, logical screen, and endpoint as four independent decisions. Binding an endpoint shall not change which cue is live. Taking a cue live shall not create a screen. Activating a Look shall not rebind endpoints.
- **REQ-OUT-002**: Types `OutputScreen`, `OutputEndpoint`, `ScreenMapping`, and `EndpointCapability` shall be the topology vocabulary. Logical screens survive device changes; endpoints may be attached, missing, placeholder, or failed.
- **REQ-OUT-003**: Audience screens and stage screens shall use separate compositor products (`AudienceFrameSet` vs `StageFrameSet`). Stage layouts shall not be stored as Looks; Looks shall not be stored as stage layouts.
- **REQ-OUT-004**: Screen arrangements shall include Single, Mirror, Grouped, and EdgeBlend. Mirror duplicates one composed frame to additional endpoints. Grouped/EdgeBlend are arrangement modes of one logical screen, not extra live-state pipelines.
- **REQ-OUT-005**: `OutputEndpointKind` shall be SystemDisplay, Placeholder, Ndi, Sdi, Capture, RtmpStream. Syphon shall not exist.
- **REQ-OUT-006**: Looks: rows = layers, columns = audience screens. Slide cells decide visibility **and** optional alternate theme. Mask cells select which mask (or none). Activating a Look (Make Live) shall reroute existing payloads without mutating documents or selection. Taking a different presentation shall not change the active Look unless a Look action is attached. Look activation MAY cross-dissolve (duration including 0).
- **REQ-OUT-007**: Screen fallback for opaque local displays defaults to black. Layer clears and completed transitions shall reveal fallback, never the Windows desktop or an uninitialized transparent host. Transparency and key/fill require an explicit `EndpointCapability` and endpoint mode.
- **REQ-OUT-008**: An explicit slide background fill lives in the Slide layer, which composites **above** Media. When that fill would hide a live Media payload, FrameComposer shall emit `BackgroundAboveMediaNote`. A slide with no background fill is transparent and does not cover Media.
- **REQ-OUT-009**: Mask is a per-screen compositing constraint applied after content layers (LiveVideo through Messages). It is routed per screen/Look but is not stacked as ordinary content.
- **REQ-OUT-010**: Announcements are an independent lane with destination metadata plus Look routing onto `OutputLayerKind.Announcements`. Announcement playback must not occupy the Presentation/Media Files transport lane.
- **REQ-OUT-011**: Props persist across slide changes. A Slide take must not clear or restart the Props slot unless a batch action explicitly targets Props.
- **REQ-OUT-012**: Audience Messages (`OutputLayerKind.Messages`) are distinct from stage messages. A stage-only message must not appear on audience screens. `StageAndAudience` delivery is explicit on the command.
- **REQ-OUT-013**: Capture shall consume resolved composed frames (or publisher surfaces at `RenderSize`). There shall be one capture session per configured screen. Capture must not instantiate a second semantic pipeline or a second player identity. Destinations: disk or RTMP/RTMPS. Opaque codec H.264; Windows alpha HAP Alpha. Encode size/fps MAY differ from screen `RenderSize`.
- **REQ-OUT-014**: Unchanged `(ScreenId, EndpointId, bounds/mode)` shall not recreate output window slots, layer surfaces, or media player bindings. Display polling and health checks may update `EndpointHealth` without reattach.
- **REQ-OUT-015**: HostAdapter shall implement `ApplyFrame`, `EnsureSurfaces`, `BindPlayer`, `RaiseHealth`, and `Shutdown`. Cue pipeline applies frames to these hosts, not to XAML windows directly.
- **REQ-OUT-016**: Identify mode shall show a unique label (and optional flash) on each mapped audience and stage screen/endpoint so operators can match physical devices to `OutputScreen` names without taking content live.
- **REQ-OUT-017**: The product shall support at least eight unique logical outputs (`OutputScreen` records) per machine as the parity capacity target. Each has its own `RenderSize` and mappings.
- **REQ-OUT-018**: Visual z-order bottom→top: LiveVideo, Media, Slide, Announcements, Props, Messages, Mask. Audio is non-visual and last in `OutputLayerStack.BottomToTop`.
- **REQ-OUT-019**: NDI and Blackmagic SDI endpoints subscribe to the same publisher as system displays. RTMP is an endpoint kind that encodes the composed frame plus optional audio; it is not a second compositor.
- **REQ-OUT-020**: Placeholder endpoints remain valid logical destinations (for Stream/Lobby setup without a monitor). They still compose at `RenderSize` so capture/NDI can attach later without a live-state fork.
- **REQ-OUT-021**: The screen fallback/background is owned by the output host root, outside the fixed content-layer stack. Clearing a layer hides that slot only.
- **REQ-OUT-022**: Per-slot transitions use pre-allocated front/back surfaces. Unaffected slots keep playing when a frame diff applies.
- **REQ-OUT-023**: Clearing a media-capable layer (Media, Audio, Announcements) or hiding it via a Look shall pause transport and hide the slot. It shall **not** dispose, unbind, or recreate the `MediaPlayer` for that `LayerSlotId`. Retaking the same source on that slot shall reuse the warm player with no cold decoder open. Players are disposed only when the slot identity is destroyed (screen removed, host shutdown) or the source path actually changes (rebind in place on the same player instance).
- **REQ-OUT-024**: Operator preview is an in-tree, aspect-sized card that paints the same canonical compositor as the selected screen (dropdown below the card). The composed frame fills the preview paint host; do not add a second letterbox inset inside the card. Audience and stage **windows** still letterbox when the monitor aspect differs from `RenderSize`. Toggling audience/stage **windows** must not stop compose, recreate layer surfaces, or rebind players. Preview target switching changes which screen is mirrored, not which player is live.
- **CON-OUT-001**: WinUI 3 + Windows App SDK + .NET 10 only. SystemDisplay uses `AppWindow` / display APIs; SDI uses Blackmagic Desktop Video; NDI uses the NDI SDK. No Syphon, no macOS.
- **CON-OUT-002**: RTMP is a generic ingest URL in machine bindings.
- **CON-OUT-003**: Looks never duplicate live payloads per screen. One slot payload is routed; variants are theme/layout, not a second take.
- **GUD-OUT-001**: Name screens by role (Main, Stream, Lobby, Confidence), not by GPU output number. Native display ids stay in machine bindings.
- **GUD-OUT-002**: Identify mode should be cancellable without changing Looks or live slots.
- **GUD-OUT-003**: When a SystemDisplay is unplugged, the logical screen remains; endpoint health becomes Missing; live slots remain until the operator clears or retakes.
- **PAT-OUT-001**: FrameComposer iterates visual layers in stack order, applies Look visibility and variants, then applies Mask, then publishes. Audio is mixed on a parallel non-visual path.
- **PAT-OUT-002**: `ProgramRenderService` (host) is the lifetime owner of per-screen composition trees and implements audience/stage HostAdapter.
- **SEC-OUT-001**: RTMP URLs and stream keys are machine-local secrets; they shall not be written into portable `.cpsupport` by default.
- **SEC-OUT-002**: NDI discovery and SDI device indexes are machine bindings, not portable screen ids.

## 4. Interfaces & Data Contracts

### 4.1 Four decisions

```text
PreparedCue (live content)
  -> LayerRouter slot (layer)
  -> FrameComposer per OutputScreen (logical screen)
  -> ScreenMapping -> OutputEndpoint (endpoint)
```

### 4.2 Core types

```csharp
enum OutputScreenKind { Audience, Stage }

enum OutputScreenArrangement { Single, Mirror, Grouped, EdgeBlend }

enum OutputEndpointKind
{
    SystemDisplay, Placeholder, Ndi, Sdi, Capture, RtmpStream
}

sealed record OutputScreen
{
    string Id { get; init; }
    string Name { get; init; }
    OutputScreenKind Kind { get; init; }
    PixelSize RenderSize { get; init; }
    OutputScreenArrangement Arrangement { get; init; }
    Color FallbackColor { get; init; }  // default black when opaque
}

sealed record OutputEndpoint
{
    string Id { get; init; }
    string Name { get; init; }
    OutputEndpointKind Kind { get; init; }
    EndpointCapability Capabilities { get; init; }
    EndpointHealth Health { get; init; }
    string? NativeId { get; init; }
}

sealed record ScreenMapping
{
    string ScreenId { get; init; }
    IReadOnlyList<string> EndpointIds { get; init; }
}
```

### 4.3 Look matrix (illustrative)

```json
{
  "lookId": "look-sanctuary",
  "columns": ["screen-main", "screen-stream"],
  "rows": {
    "LiveVideo":     { "screen-main": false, "screen-stream": false },
    "Media":         { "screen-main": true,  "screen-stream": false },
    "Slide":         { "screen-main": true,  "screen-stream": { "enabled": true, "themeVariantId": "stream-lower-third" } },
    "Announcements": { "screen-main": false, "screen-stream": true },
    "Props":         { "screen-main": true,  "screen-stream": true },
    "Messages":      { "screen-main": true,  "screen-stream": true },
    "Mask":          { "screen-main": "mask-16x9", "screen-stream": null }
  }
}
```

Activating this Look does not copy slides. It changes which slots draw on which audience screens.

### 4.4 HostAdapter

```csharp
interface IHostAdapter
{
    Task ApplyFrame(ScreenRenderFrame frame, CancellationToken ct);
    void EnsureSurfaces(string screenId, PixelSize renderSize);
    void BindPlayer(PlayerIdentity player, SurfaceHandle surface);
    void RaiseHealth(EndpointHealthReport report);
    void Shutdown(string screenId);
}
```

Window identity key: `(ScreenId, EndpointId, Bounds, PresenterMode)`. Equal key ⇒ reuse surfaces and players.

### 4.5 Capture

```text
ProgramRenderService @ RenderSize
  -> IScreenFramePublisher.GetScreenSurface(screenId)
       -> SystemDisplay window (mirror)
       -> Ndi / Sdi / RtmpStream encoder
       -> Capture session (one per screen)
```

No second `LayerRouter`. No second `MediaPlayer` for the same player identity.

## 5. Acceptance Criteria

- **AC-OUT-001**: Given live Slide + Media payloads, When the operator activates a Look that hides Media on Stream, Then Main still shows Media, Stream does not, and both documents and slot payloads are unchanged.
- **AC-OUT-002**: Given an opaque SystemDisplay endpoint, When the operator clears all visual layers, Then the window shows the fallback color (default black), not the Windows desktop.
- **AC-OUT-003**: Given live Media and a slide whose background color is opaque, When that slide is taken live, Then Media is covered by the Slide layer and diagnostics include `BackgroundAboveMediaNote`.
- **AC-OUT-004**: Given a Mask assigned to Main, When FrameComposer runs, Then Mask is applied after Messages and does not appear as a takeable slide in the Slide layer.
- **AC-OUT-005**: Given a prop live, When the operator advances slides, Then the Props slot remains live with the same payload.
- **AC-OUT-006**: Given a stage-only message command, When it executes, Then stage screens show the message and audience Messages layer is unchanged.
- **AC-OUT-007**: Given announcements playing on the Announcements layer, When Presentation/Media Files transport is selected, Then announcement playback continues and the selected transport lane is not Announcements.
- **AC-OUT-008**: Given one capture session for Main, When NDI is also mapped to Main, Then both consume the same composed frames; player identities are not duplicated.
- **AC-OUT-009**: Given a mapped SystemDisplay with unchanged bounds and mode, When display topology is polled, Then HostAdapter does not recreate slots or rebind players.
- **AC-OUT-010**: Given Identify mode, When the operator enables it, Then each mapped screen shows a unique identity label and live payloads are not replaced.
- **AC-OUT-011**: Given eight logical screens configured (mix of Audience and Stage, including placeholders), When the runtime starts, Then all eight compose at their `RenderSize` without requiring eight physical monitors.
- **AC-OUT-012**: Given an SDI endpoint with KeyFill capability enabled, When layers clear, Then key/fill continues as endpoint mode; fallback does not force an opaque desktop reveal on that endpoint.
- **AC-OUT-013**: Given a Placeholder Stream screen, When an RTMP endpoint is later mapped, Then live slots are reused; no new pipeline instance is created.
- **AC-OUT-014**: Given a looping video live on Media, When the operator clears Media then takes the same cue live again, Then the same player identity is reused, first-frame is already ready, and the audience window does not flash a decoder-open stall.
- **AC-OUT-015**: Given live Media, When the operator preview target is Main and the audience window is toggled off then on, Then compose continues, the player is not rebound, and the window remirrors the same `RenderSize` surface.

## 6. Test Automation Strategy

- **Test levels**: Unit tests for Look matrix application, z-order, fallback vs alpha capability, mask-after-content, four-decision independence, capture-not-fork, window-identity reuse. Integration tests for FrameComposer + fake HostAdapter.
- **Frameworks**: xUnit, FluentAssertions, Moq. Mock `IHostAdapter` and `IScreenFramePublisher`. Do not use MSTest.
- **Test data**: Two audience screens + one stage screen; Look A vs Look B; opaque vs KeyFill endpoints; prop + slide sequence; announcement lane vs media lane.
- **CI**: Application output tests on every PR. Do not require physical SDI/NDI hardware; use fake endpoints.
- **WinUI E2E**: Identify mode, clear-to-black on a SystemDisplay window, Look switch without player restart, prop persistence across slide takes. Use `scripts/windows/` + winapp CLI. Never F5 or `dotnet run`.
- **Coverage**: REQ-OUT-001–024 each have a test or an E2E citation. Capacity test constructs eight `OutputScreen` records.

## 7. Rationale & Context

Production output is a routing problem, not a window problem. If taking a slide created a display, operators could not preview Stream without a second monitor. If Looks duplicated payloads, a dissolve on Main would desync Stream. If capture opened its own player, the recording would drift from the room.

Fallback-to-black exists because a cleared layer that reveals the desktop is a broadcast incident. Alpha is therefore an endpoint capability, not the absence of content.

Slide background above Media is an explicit stacking rule. Operators who set a solid slide fill must be told when that fill hides the worship lyric background video — hence `BackgroundAboveMediaNote`.

Props persist because lower-thirds and persistent art are not slides. Messages are momentary audience overlays; stage messages are confidence-monitor communication. Collapsing them causes the congregation to see director notes.

Stable window identity exists because rebinding `MediaPlayer` on every `DisplayAreaWatcher` tick produces black frames and loop gaps. Clearing a layer is a visibility/transport pause, not a teardown: worship loops must resume without a decoder reopen. Identify mode exists because “which cable is Main?” cannot be answered by taking live content.

Operator preview is the same program as the audience window because a second raster or a second player would disagree on pause, loop points, and quality. The audience window letterboxes that `RenderSize` surface; it does not own a smaller compositor.

Eight logical outputs is the capacity floor so Main, Stream, Lobby, recording, and multiple confidence screens can coexist on one machine, including placeholders.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: Windows display topology for SystemDisplay.
- **EXT-002**: NDI SDK for Ndi endpoints.
- **EXT-003**: Blackmagic Desktop Video for Sdi endpoints.
- **EXT-004**: RTMP ingest destination (URL + stream key) for RtmpStream.

### Third-Party Services

- None.

### Infrastructure Dependencies

- **INF-001**: Windows App SDK windowing and composition for SystemDisplay hosts.
- **INF-002**: Encoder pipeline for Capture and RtmpStream consuming publisher frames.

### Data Dependencies

- **DAT-001**: Portable Look, screen, mask, and stage-layout records in support files.
- **DAT-002**: Machine-local endpoint bindings and secrets.

### Technology Platform Dependencies

- **PLT-001**: WinUI 3 + Windows App SDK + .NET 10.
- **PLT-002**: Win2D/Composition and MediaPlayer bindings as specified in [Rendering](spec-architecture-rendering.md).

### Compliance Dependencies

- **COM-001**: Stream keys and device serials stay machine-local.

## 9. Examples & Edge Cases

```text
// Four decisions stay independent
Take(slide s-12)                         // content + layer only
Map(screen-main -> DISPLAY2)             // endpoint only
ActivateLook("Stream")                   // routing only
Arrange(screen-main, Mirror, DISPLAY3)   // arrangement only

// Clear reveals fallback
Clear(Slide); Clear(Media); ...
Audience window pixels == FallbackColor  // not DWM desktop
```

**Edge cases.**

- Monitor unplug during dissolve: complete or cancel the slot transition on existing surfaces; mark endpoint Missing; do not dispose player until Shutdown or remap.
- EdgeBlend: one logical screen, one compositor, two endpoints with overlap metadata; not two Looks.
- Grouped: one logical screen spanning multiple SystemDisplay rectangles; still one `RenderSize` compositor.
- Capture + RTMP on the same screen: two consumers, one publisher, one player identity.
- Theme variant on Stream: Slide slot payload is shared; Stream rasterizes with the variant’s theme at prepare/compose time without mutating the document.
- Empty mapping (screen with zero endpoints): still compose for capture/preview; no window.
- Identify mode during live video: overlay identity chrome in the host window without replacing the LiveVideo slot payload.
- More than eight screens: allowed; eight is the minimum capacity, not a maximum.

## 10. Validation Criteria

1. Topology types match section 4; endpoint kinds match REQ-OUT-005 (no Syphon).
2. Look activation tests prove documents and payloads are immutable.
3. Clear-all visual layers on opaque SystemDisplay equals fallback color.
4. `BackgroundAboveMediaNote` fires in the opaque-fill + live media case and does not fire when slide background is transparent.
5. Props survive slide takes in unit tests.
6. Stage-only vs audience messages are separate slots/providers.
7. Capture tests use a fake publisher and assert a single player identity.
8. Window-identity tests: equal key ⇒ `EnsureSurfaces` does not recreate; `BindPlayer` is not recalled.
9. Eight-screen topology constructs and composes in tests.
10. WinUI E2E via `scripts/windows/` + winapp CLI for Identify, fallback, and Look switch.

## 11. Related Specifications / Further Reading

- [Product model](spec-architecture-product-model.md)
- [Runtime](spec-architecture-runtime.md)
- [Rendering](spec-architecture-rendering.md)
- [Slide objects](spec-architecture-slide-objects.md)
- [Outputs / Looks / capture](spec-design-outputs-broadcast.md)
- [Stage / Show Controls](spec-design-stage-operator.md)
- [Media / audio](spec-design-media-audio.md)
- [Automation / Control](spec-design-automation-control.md)
- [Administration](spec-design-administration.md)
- [Support package](spec-schema-cpsupport-v1.md)
