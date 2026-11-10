---
title: ChurchPresenter Rendering Architecture
version: 1.14
date_created: 2026-08-30
last_updated: 2026-09-22
owner: ChurchPresenter
tags: [architecture, app]
---

# Introduction

This specification defines the target-state rendering architecture for ChurchPresenter. Rendering is four centralized systems: Scene Rasterization, Media Quality Policy, Layer Compositor, and Screen Frame Publisher. Every surface — audience, stage, operator preview, thumbnails, editor, export, capture — uses one scene compiler, one `RenderProfile` contract, and one canonical compositor per logical screen. The compiled `SlideScene` is a retained, zoom-independent layer graph. Last-mile pixels are produced at the destination (`OutputScreen.RenderSize` or the profile’s content pixels), not by stretching a presentation-sized bitmap and not by full-frame 2× supersample-then-downsample on IMAG. Editor adorners never enter `SlideScene`. Dynamic text stores bindings, not current values.

## 1. Purpose & Scope

**Purpose.** Prevent parallel scale/DPI/decode paths so a lyric that is sharp on the IMAG screen is not soft on the preview card, and so preview cannot own a second `MediaPlayer`.

**Audience.** Agents implementing `ChurchPresenter.Application/Backend/Rendering` and WinUI composition/Win2D/MediaPlayer adapters.

**In scope.**

- Four systems and `ProgramRenderService` as the one compositor per logical screen at `RenderSize`.
- `RenderProfile` and `RenderIntent`.
- `SlideSceneCompiler` at document slide size; `SlideSceneFitter` uniform fit; one compiler path.
- Scene node kinds including dynamic text; editor adorners excluded.
- Slide-object paint classification and Slide-slot live fills ([Slide objects](spec-architecture-slide-objects.md)).
- Last-mile destination-pixel raster: Win2D DPI or fitter-then-draw onto `ContentPixelSize`; isolation surfaces only when compositing requires them.
- Preview as a view of the same player/frame identities; texture fan-out when a player cannot attach to two surfaces.
- Progressive thumbnails; first-frame gate; gapless loop via `MediaPlaybackList`.
- Win2D/Composition for vector; `MediaPlayer` into `CompositionSurfaceBrush`.
- `BackgroundAboveMediaNote`; dynamic-text resolution at prepare/render time.

**Out of scope.** Look matrix math (see [Output](spec-architecture-output.md)). Command expansion (see [Runtime](spec-architecture-runtime.md)). macOS/Syphon.

## 2. Definitions

| Term | Definition |
|---|---|
| **Scene Rasterization** | Win2D (and Composition) last-mile conversion of vector/text/shape/group/dynamic-text nodes into destination pixels. |
| **Destination pixels** | Physical pixels of the profile content area (`ContentPixelSize`). For audience/stage this is the uniform-fit of the document slide into the logical screen `RenderSize` (the configured audience/stage screen, which SHOULD match the bound monitor when arrangement is Single and the window is 1:1). |
| **Display list** | DPI-independent recorded draw commands (`CanvasCommandList` or equivalent) replayed at destination DPI. Distinct from the compiled `SlideScene`. |
| **Isolation surface** | Offscreen bitmap used only when a node/group must flatten before compositing (group opacity, non-normal blend, mask, feather, object shadow, background-effect). |
| **Media Quality Policy** | Decode-edge and fit rules for raster images, video frames, and live-video frames. |
| **Layer Compositor** | Per-screen composition of `OutputLayerStack` slots, transitions, mask, fallback. |
| **Screen Frame Publisher** | Delivers sized feeds of the canonical render to windows, preview, capture, NDI/SDI/RTMP. |
| **RenderProfile** | `{ Intent, TargetPixelSize, ContentPixelSize, DisplayScale, VectorSupersampleFactor, FitMode, ResourceStamp }`. Audience/stage default supersample is **1** (destination pixels + Direct2D AA). |
| **RenderIntent** | Thumbnail, Editor, Preview, AudienceOutput, StagePreview, Export, Benchmark. |
| **SlideScene** | Host-neutral compiled scene: stable node ids, z-order, transforms, resources, builds. Compiled at document slide size. |
| **SlideSceneCompiler** | Single compiler for editor, thumbnails, preview, audience, and export. |
| **SlideSceneFitter** | Uniform fit of a document-sized scene into `ContentPixelSize` (letterbox when aspect differs). |
| **ProgramRenderService** | App-lifetime owner of one `LayerStackHost` (or equivalent) per logical screen at `RenderSize`. Implements HostAdapter. |
| **First-frame gate** | Do not reveal a media slot until the first decoded frame is ready (`OpenOperationCompleted` + playing). |
| **Gapless loop** | `MediaPlaybackList` with `AutoRepeatEnabled = true` and `MaxPlayedItemsToKeepOpen > 0`. Never seek-to-zero to loop. |
| **Dynamic text** | Scene node whose stored value is a binding (timer, clock, media remaining, current/next). Resolved at prepare/render from runtime providers. |
| **Editor adorner** | Selection handles, rulers, grid, guides, snap, dimension badge, checkerboard, insert chrome. Host-only. |
| **BackgroundAboveMediaNote** | Diagnostic when Slide-layer background color would hide live Media. |
| **Player identity** | Runtime-owned semantic player for a layer slot. Preview and capture observe it; they do not create a second semantic player. |

## 3. Requirements, Constraints & Guidelines

- **REQ-RND-001**: Rendering shall consist of four systems — Scene Rasterization, Media Quality Policy, Layer Compositor, Screen Frame Publisher — shared by every surface.
- **REQ-RND-002**: `RenderProfile` shall include Intent, TargetPixelSize, ContentPixelSize, DisplayScale, VectorSupersampleFactor, FitMode, and ResourceStamp. AudienceOutput, StagePreview, and Preview default `VectorSupersampleFactor` is **1** (clamped even if a caller requests 2). Thumbnail MAY use 2 because the card is far below IMAG density. Scattered supersample constants are prohibited. `RenderProfile.ToCacheKey()` SHALL include destination `ContentPixelSize` and `ResourceStamp.ToCacheKey()`.
- **REQ-RND-003**: `RenderIntent` shall include Thumbnail, Editor, Preview, AudienceOutput, StagePreview, Export, and Benchmark.
- **REQ-RND-004**: `SlideSceneCompiler` shall compile at document slide size. `SlideSceneFitter` shall uniformly fit into the profile content area. Hosts shall not bitmap-stretch a presentation-sized raster into a larger slot. The fitter SHALL scale document-unit lengths (font size, padding, stroke widths, box size). It SHALL NOT scale unitless typographic multiples — especially `lineHeight` (REQ-OBJ-024). Those stay the same from Editor artboard to thumbnail and audience fit, so wrapped and newline-separated lines keep their relative spacing.
- **REQ-RND-005**: One compiler path shall serve editor, thumbnails, preview, audience, and export. Intent changes profile and consumers, not compiler implementation.
- **REQ-RND-006**: Scene node kinds shall include text, shape, raster image, vector, media, live video, web, group, and dynamic text. Persist kinds and paint stack are defined in [Slide objects](spec-architecture-slide-objects.md); `DynamicText` is a **compiled** kind (document still uses `text` + binding).
- **REQ-RND-026**: Each compiled node shall carry `ScenePaintClass` (`StaticVector`, `CachedRaster`, `LiveSurface`, `DynamicGlyphs`). In-slide video, live-input, web, and video/live fills shall be `LiveSurface` and shall not be represented on program output as a decoder first-frame still baked into the slide bitmap.
- **REQ-RND-027**: When a scene has any `LiveSurface` or `DynamicGlyphs` node, the Slide (or Announcements) slot shall composite z-ordered static batches plus live/dynamic visuals. A scene with only static classes MAY use one **destination-pixel** surface as an optimization (not a full-frame 2× intermediate).
- **REQ-RND-028**: Static-batch and text-layout caches shall be keyed by node/batch id, `ResourceStamp`, profile identity (including `ContentPixelSize` / destination density), build index, and theme variant. Dynamic glyph ticks and clock updates shall not allocate a new `CompositionDrawingSurface` when size is unchanged and shall not rebind unrelated players.
- **REQ-RND-029**: The compiler shall pass through object fills, strokes (including stroke paint `kind` and `gradient`), object shadow, text shadow, feather, blend enum, and text scale behavior into `SlideScene`. Dropping those fields at compile time is prohibited. Gradient strokes rasterize per [REQ-OBJ-013](spec-architecture-slide-objects.md).
- **REQ-RND-030**: Audience, stage, preview, and Editor artboard text antialiasing SHALL be grayscale (Direct2D grayscale coverage). Grayscale coverage keeps layer fill colors intact on premultiplied composition surfaces, including while the Editor notes drawer’s rich text box is open. Unchanged text SHALL use a cached text layout (`DrawTextLayout` / `CanvasTextLayout`), not a per-call layout rebuild.
- **REQ-RND-007**: Editor adorners shall never be serialized into `SlideScene` or audience/stage frames.
- **REQ-RND-008**: Each logical screen shall have one canonical compositor at `RenderSize`, owned by `ProgramRenderService`. Audience windows, stage windows, preview, and capture subscribe to it.
- **REQ-RND-009**: Operator preview is a view of the same player and frame identities as audience output for that screen. If the platform cannot attach one `MediaPlayer` to two surfaces, the host shall fan out decoded frames or renderer-owned textures. A second semantic player is prohibited.
- **REQ-RND-010**: Thumbnails shall be progressive. Deck and media cards shall materialize from identity/metadata first; raster arrival updates the card in place.
- **REQ-RND-011**: Media slots shall not become visible until the first-frame gate passes.
- **REQ-RND-012**: Gapless loops shall use Windows `MediaPlaybackList` with `AutoRepeatEnabled = true` and `MaxPlayedItemsToKeepOpen > 0`. Seek-to-zero on ended is prohibited for looping cues.
- **REQ-RND-013**: Vector/text/shape rasterization shall use Win2D into Composition. Video shall paint `MediaPlayer` into a `CompositionSurfaceBrush` (or equivalent Composition path).
- **REQ-RND-014**: FrameComposer shall emit `BackgroundAboveMediaNote` when an explicit slide background fill would hide live Media (Slide composites above Media). A slide with no background fill does not emit that note.
- **REQ-RND-015**: Dynamic text nodes shall persist bindings (provider id + format), not the last resolved string. Resolution happens at CuePreparation and at render ticks from runtime providers (timers, clocks, media remaining, current/next).
- **REQ-RND-016**: Vector geometry, shapes, and static glyphs shall rasterize at **destination pixels** (`ContentPixelSize`) using Direct2D/Win2D geometry antialiasing. Full-frame supersampling (`ContentPixelSize × N` into an offscreen bitmap, then cubic/linear downsample into the slot) is **prohibited** for AudienceOutput, StagePreview, and Preview. The host and `RenderProfile` SHALL clamp those intents to factor 1 even if a caller requests 2. `VectorSupersampleFactor` > 1 is allowed only for Thumbnail (and explicit benchmark/export jobs that request it), never as the IMAG quality path. A 3840×2160 destination BGRA surface is **33,177,600 bytes**; a prohibited 7680×4320 2× pass is **132,710,400 bytes** (exactly 4×). Those constants live in `LastMileRasterBudget`.
- **REQ-RND-036**: Application last-mile math SHALL be host-neutral in `LastMileRasterBudget`, `IsolationSurfacePlanner`, and `SlidePaintRunPlanner`. The host SHALL NOT allocate an offscreen `CanvasRenderTarget` larger than `ContentPixelSize` for live intents; the slot `CompositionDrawingSurface` may equal `TargetPixelSize` (the letterboxed screen framebuffer), which is not an extra supersample target.
- **REQ-RND-017**: Media decode max edge shall be `max(TargetPixelSize edge, ContentPixelSize edge, scene native edge, source natural edge when known)`.
- **REQ-RND-018**: Editor zoom/pan shall be viewport-only. They shall not change `SlideScene` coordinates or document slide size. They SHALL change last-mile raster density: vectors tessellate at **visible tile** physical pixels (the intersection of the zoomed artboard with the host viewport × `XamlRoot.RasterizationScale`). Session DPI is `96 × zoom × RasterizationScale`. Zoom, pan that moves the visible tile, and DPI change SHALL re-raster; they SHALL NOT bitmap-upscale a 100%-zoom surface (REQ-RND-037).
- **REQ-RND-032**: Coordinate mapping. The host SHALL map document coordinates onto the destination surface by either (a) `SlideSceneFitter` then draw at 96 DPI onto a surface whose **pixel** size is `ContentPixelSize`, or (b) drawing native `SlideScene` coordinates with Win2D session DPI `96 × ContentPixelSize.Width / scene.RenderSize.Width` via `CanvasComposition.CreateDrawingSession(surface, rect, dpi)`. The `rect` SHALL be **pixels** (the surface size; Win2D names it `updateRectInPixels`); session coordinates become document DIPs via DPI. Live Slide/Announcements slot brushes SHALL map 1:1 (`CompositionStretch.None`, or Fill only when surface pixels equal the visual). Editor visible-tile brushes SHALL map 1:1 **physical** pixels (surface = visible DIP × rasterization scale) using nearest-neighbor without `SpriteVisual.Scale` of a full-artboard bitmap. Comparing surface pixels to DIP size alone is prohibited because it linear-stretches on any display above 100%. Stretching a smaller bitmap onto a larger slot is prohibited.
- **REQ-RND-019**: Cache keys for rasters and decodes shall include `ResourceStamp` (and profile fragments). Live slots retain their own stamped bindings until a live command replaces them.
- **REQ-RND-020**: Layer compositor shall follow `OutputLayerStack.BottomToTop`. Audio is not visually composited. Mask applies after content layers via mask brush/constraint.
- **REQ-RND-021**: Fallback color sits below all slots. Clears reveal fallback, not the desktop (see [Output](spec-architecture-output.md)).
- **REQ-RND-022**: Export intent uses document slide native size and VectorSupersampleFactor 1 unless the export job specifies otherwise.
- **REQ-RND-031**: Destination identity. For audience/stage, `ContentPixelSize` is the uniform fit of the document slide into `OutputScreen.RenderSize`. That `RenderSize` is the configured audience/stage screen and SHOULD equal the bound SystemDisplay pixel size when arrangement is Single and the window paints 1:1. Operator-monitor DPI MUST NOT shrink or inflate that raster (REQ-RND-023).
- **REQ-RND-033**: Isolation surfaces. Extra `CanvasRenderTarget` / drawing surfaces SHALL be allocated only when a node or group requires isolation: group opacity below 1 with more than one child, `BlendModeKind` other than `Normal`, clip/mask, feather, object shadow, or background-effect. Contiguous `Normal` blend static runs SHALL draw directly into the destination surface.
- **REQ-RND-034**: Retained display list. Static vector batches on AudienceOutput, StagePreview, and Preview SHALL record a `CanvasCommandList` (DPI-independent) and replay it at destination pixels via the presentation-fit transform. A `RenderSize` change SHALL replay the list at the new pixel size; it SHALL NOT recompile `SlideScene`. Thumbnail full-frame supersample MAY skip the list and downsample. Allocating a new `CompositionDrawingSurface` when pixel size and device are unchanged remains prohibited (REQ-OBJ-055).
- **REQ-RND-035**: Slide-slot layer tree. The Slide (and Announcements) slot remains one output-stack layer. Internally it is a retained composition tree: destination-pixel static batches, live clipped surfaces, dynamic glyph surfaces, and isolation `LayerVisual`s only when REQ-RND-033 applies. One visual per document object is allowed when isolation or live fills require it; one visual per glyph is prohibited.
- **REQ-RND-037**: Editor (and SceneCanvasView Preview/Reflow/Theme) last-mile raster SHALL use the **visible tile**: `LastMileRasterBudget.IntersectArtboardWithViewport` ∩ `ResolveEditorRasterSize(visibleDip, RasterizationScale)`. That is the zoomed artboard clipped to the host viewport, not `scene.RenderSize` inside a Viewbox and not a full 400%-zoom artboard bitmap. Session DPI is `96 × zoom × RasterizationScale` so vectors tessellate at the pixels the operator is looking at. A zoom, pan that moves the tile, or DPI change SHALL re-raster; it SHALL NOT bitmap-upscale a 100%-zoom surface or `SpriteVisual.Scale` a full-artboard bitmap. `MaxEditorRasterEdge` (`16384`, Direct3D 11 max) remains a safety clamp if a host still asks for a full zoomed artboard. This is not IMAG 2× SSAA.
- **REQ-RND-038**: Editor/Reflow/Theme `SceneCanvasView` SHALL letterbox by sizing and centering the artboard visual (Uniform fit). It SHALL NOT wrap the slide in a XAML `Viewbox` to scale a document-sized or 100%-zoom bitmap. Native-slide composition sessions SHALL call `CanvasComposition.CreateDrawingSession(surface, rect, dpi)` with `dpi = 96 × zoom × RasterizationScale` (`LastMileRasterBudget.ResolveCompositionSessionDpi`) and `rect` in **pixels** (the surface size). Draw document coordinates (density 1) with a camera translation to the visible origin. Editor transparent-slide paper is host WinUI theme brushes ([REQ-EDT-022](spec-architecture-editor.md), REQ-RND-040); the scene pass stays alpha and MUST NOT paint an opaque in-raster grid over those brushes. Reflow/Theme Library MAY still raster pattern cells in that same document-space pass (constant on-screen cell size via `ResolveCheckerboardSessionCellDip`) using `SubtleFillColorSecondaryBrush` over host `LayerFillColorDefaultBrush`. Do not stretch a document-sized XAML bitmap under the tile with a Viewbox. `CanvasTextLayout` SHALL be created from that drawing session and cache-keyed by DPI so glyphs re-raster at the current zoom × display scale (Figma tile density / Sketch vector canvas).
- **REQ-RND-040**: Operator transparency grids SHALL share one WinUI pair: `LayerFillColorDefaultBrush` (alternate / checkerboard-off) and `SubtleFillColorSecondaryBrush` (pattern cells). This applies to Editor artboard paper, Theme Library, Reflow, deck/list/editor-navigator thumbnails, theme-picker previews, and empty-slide chrome. Thumbnail rasters SHALL stay alpha for transparent slides so host paper shows through; they SHALL NOT bake a content-luminance RGB grid into the bitmap. Offscreen `CanvasRenderTarget` thumbnail sessions SHALL `Clear` transparent before drawing — Win2D does not auto-clear render-target sessions, and skipping that clear stamps previous layer poses into the alpha bitmap. Pattern cells SHALL be `CheckerboardPatternBrush.LogicalCellSize` DIPs on screen after host layout scale, including a parent Viewbox. Host `WriteableBitmap` paper SHALL be sized in DIPs (1 bitmap pixel = 1 DIP); multiplying cell size by `XamlRoot.RasterizationScale` is prohibited because that inflates on-screen cells versus the Editor Win2D grid. Thumbnail cache keys SHALL NOT encode a content-luminance checkerboard palette.
- **REQ-RND-039**: During Editor interactive geometry preview, a change to overlay local **width or height**, **layer opacity**, **corner radii** (uniform or per-corner), **fill/stroke opacity**, **stroke width**, **stroke style / join / miter angle / width profile**, or **fill/stroke/shadow/text/outline color** SHALL re-draw those overlay nodes into the overlay sprite at the live transform and paint values (compile + overlay-band raster at the current visible-tile session DPI). When multiple `fills[]` or `strokes[]` entries exist, inspector scrubs, color-flyout edits, and Stroke settings edits SHALL apply live preview values to the scrubbed entry index only ([AUTH-083](spec-design-authoring.md)). Affine **scale** of a frozen overlay sprite is prohibited for `StaticVector` and `DynamicGlyphs` nodes. A pose-only change (X, Y, or rotation, unchanged W×H) SHALL also re-draw that overlay when the layer’s axis-aligned bounds are not fully inside the last-mile clip (artboard ∩ visible tile) at session start or at the live pose, so pixels that enter the clip are painted instead of translating a clipped fragment. Move-only and rotation-only MAY keep a translation/rotation matrix on that overlay only while both start and live AABBs stay fully inside the clip. Stationary below/above bands stay frozen until the session ends.
- **REQ-RND-023**: The canonical compositor visual and its `CompositionVisualSurface.SourceSize` shall equal the logical screen `RenderSize` in pixels. Audience and stage windows shall paint that surface 1:1 inside the letterbox; they must not capture at operator-preview DIP size or operator-display DPI.
- **REQ-RND-024**: Video layer frame-server copies shall use the player's `NaturalVideoWidth` × `NaturalVideoHeight`. Still-image decode for live output shall follow **REQ-RND-017** without an extra 4096-px clamp. A second `MediaPlayer` for preview or the audience window is prohibited.
- **REQ-RND-025**: Each live playback lane (presentation/media files, audio files, announcements) shall have a host playback surface on the **same** `MediaPlayer` identity as output: video uses the frame-server `CopyFrameToVideoSurface` composition path; audio-only and announcement media without a video track use a hidden `MediaPlayerElement` clock surface. `IsVideoFrameServerEnabled` shall be set **before** the source is opened and must not be combined with `MediaPlayerElement` on the same player. The surface exists so `PlaybackSession.Position` advances for transport; it is not a second semantic player.
- **CON-RND-001**: WinUI 3 + Windows App SDK + .NET 10 + Win2D + Windows Media Playback. No macOS, no Syphon.
- **CON-RND-002**: `ChurchPresenter.Application` rendering types (`RenderProfile`, `SlideScene`, compiler, fitter, media policy) shall not reference `Microsoft.UI.*`. Host adapters bind Win2D/Composition/MediaPlayer.
- **GUD-RND-001**: Thumbnail engine should use platform thumbnail providers as accelerators; on a fast miss, fall back to deterministic decode/first-frame, not a matrix of equivalent provider retries on the hot path.
- **GUD-RND-002**: Preview may re-raster slide scenes at preview-slot **physical** pixels for sharp text on the card while still mirroring media from the canonical player identity. That preview raster is not a substitute for the audience destination-pixel raster.
- **GUD-RND-003**: Diagnostics per surface should report TargetPixelSize, ContentPixelSize, MediaDecodeMaxEdge, VectorSupersampleFactor, Intent, `prepareTimeMs`, and `applyTimeMs`.
- **PAT-RND-001**: Presentation/Theme/tokens/Look variant → SlideSceneCompiler → SlideScene → RenderProfile → raster + media policy → layer payload in `PreparedCue` → Layer Compositor → Screen Frame Publisher.
- **PAT-RND-002**: Last-mile composite: vector nodes at destination pixels (Direct2D AA); raster/media nodes per Media Quality Policy; isolation bitmaps only when required; z-order from the scene then from the layer stack.
- **SEC-RND-001**: Web scene nodes shall not execute unbounded remote script as part of audience output without an explicit operator-enabled web cue. Default is static or constrained web content.
- **SEC-RND-002**: Export and thumbnail files shall not include editor adorners or operator notes chrome.

## 4. Interfaces & Data Contracts

### 4.1 Four systems

```text
PreparedCue + SlideScene
  -> [1] Scene Rasterization Service
  -> [2] Media Quality Policy
  -> [3] Layer Compositor (per-screen OutputLayerStack)
  -> [4] Screen Frame Publisher -> consumers
```

### 4.2 RenderProfile

```csharp
enum RenderIntent
{
    Thumbnail, Editor, Preview, AudienceOutput,
    StagePreview, Export, Benchmark
}

sealed record RenderProfile(
    RenderIntent Intent,
    PixelSize TargetPixelSize,
    PixelSize ContentPixelSize,
    double DisplayScale,
    int VectorSupersampleFactor,  // audience/stage default 1
    RenderFitMode FitMode,
    ResourceStamp ResourceStamp);
```

| Intent | TargetPixelSize basis | Default supersample |
|---|---|---|
| AudienceOutput / StagePreview | Screen `RenderSize` | **1×** (destination pixels + Direct2D AA) |
| Preview | Preview slot physical pixels | 1× at slot pixels |
| Thumbnail | Card slot × display scale | 2× allowed (small card) |
| Editor | On-screen artboard DIPs (slide × zoom) × rasterization scale | 1× at artboard physical pixels |
| Export | Document slide native size | 1× |
| Benchmark | Explicit job size | job-defined |

### 4.3 Scene nodes

```csharp
enum SlideSceneNodeKind
{
    Text, Shape, RasterImage, Vector, Media,
    LiveVideo, Web, Group, DynamicText
}

enum ScenePaintClass
{
    StaticVector, CachedRaster, LiveSurface, DynamicGlyphs
}

sealed record DynamicTextBinding
{
    string ProviderId { get; init; }   // timer, clock, mediaRemaining, currentSlide, ...
    string? Format { get; init; }
    // Store binding only. Do not persist resolved "3:12" as the node text.
}
```

### 4.4 Compiler and fitter

```text
Document slide size (e.g. 1920×1080)
  -> SlideSceneCompiler -> SlideScene (native coordinates, retained graph)
  -> RenderProfile: ContentPixelSize = uniform fit into screen RenderSize
  -> Optional CanvasCommandList (DPI-independent display list)
  -> Last-mile raster at ContentPixelSize pixels
       (fitter-then-96-DPI, or native coords + Win2D DPI = 96 × dest/doc)
  -> Isolation surfaces only when REQ-RND-033 applies
```

### 4.5 Publisher consumers

| Consumer | Pixel contract | Shares live player identity? |
|---|---|---|
| Audience / stage window | `RenderSize`; letterbox in window | Yes |
| Operator preview | Slot pixels; mirror and/or slide sharpen | Yes — same identity; texture fan-out if needed |
| Capture / NDI / SDI / RTMP | `RenderSize` | Yes |
| Deck thumbnail | Card profile | No — cache intent; same compiler |
| Editor | Artboard profile | No — document surface |
| Export / Benchmark | Job profile | No |

### 4.6 Host mapping (Windows)

| Concern | Binding |
|---|---|
| Vector / text | Win2D into a `CompositionDrawingSurface` whose **pixel** size is `ContentPixelSize`; grayscale AA; optional `CanvasCommandList` replay. Editor native canvas: session DPI `96 × dest/doc`, text layouts keyed by that DPI. |
| Session DPI | `CanvasComposition.CreateDrawingSession(surface, rect, dpi)` when drawing document units; Composition APIs do not auto-DPI ([Win2D DPI](https://learn.microsoft.com/windows/apps/develop/win2d/dpi-and-dips)). Default `CreateDrawingSession(surface)` is 96 DPI and MUST NOT be paired with a density scale of glyphs. |
| Slot brush | 1:1 `CompositionStretch.None` (or Fill only when sizes match); `SnapToPixels = true` |
| Isolation | Extra rendertarget / `LayerVisual` only for opacity groups, non-normal blend, mask, feather, shadow, background-effect |
| Video | `MediaPlayer` → `CompositionSurfaceBrush` |
| Loop | `MediaPlaybackList.AutoRepeatEnabled = true`, `MaxPlayedItemsToKeepOpen > 0` |
| First frame | `MediaPlaybackItem.OpenOperationCompleted` + session Playing |
| Mask | `CompositionMaskBrush` / visual surface |
| Canonical owner | `ProgramRenderService` per screen |

## 5. Acceptance Criteria

- **AC-RND-001**: Given a 1920×1080 slide on a 3840×2160 screen, When the audience compositor rasters, Then `SlideSceneFitter` (or equivalent DPI mapping) targets `ContentPixelSize` 3840×2160 and glyphs/paths are drawn at those destination pixels — not a stretched 1080p bitmap and not an 7680×4320 intermediate downsampled into the slot.
- **AC-RND-002**: Given Editor, Thumbnail, Preview, and AudienceOutput profiles of the same slide, When each rasters, Then all four call the same `SlideSceneCompiler` (one implementation) with different `RenderProfile` values.
- **AC-RND-003**: Given a selected rectangle in Editor, When the scene is taken live, Then audience frames contain no selection handles, rulers, or dimension badge.
- **AC-RND-004**: Given a dynamic text node bound to a timer, When the document is saved, Then the node stores the timer binding; when prepared/rendered, Then the visible glyphs are the current provider value.
- **AC-RND-005**: Given media looping, When playback crosses the loop point, Then `loopGapMs` is recorded and the decoder is not reopened via seek-to-zero (`MaxPlayedItemsToKeepOpen > 0`, `AutoRepeatEnabled`).
- **AC-RND-006**: Given a video take, When `OpenOperationCompleted` has not fired, Then the media slot is not revealed (fallback or prior frame remains).
- **AC-RND-007**: Given audience media playing, When operator preview is shown, Then preview uses the same player identity; if two-surface attach fails, a texture/frame fan-out is used and transport position matches.
- **AC-RND-008**: Given a media library item known only by id and filename, When the drawer opens, Then a card exists before the thumbnail raster completes.
- **AC-RND-009**: Given opaque slide fill and live Media, When frames compose, Then `BackgroundAboveMediaNote` is present.
- **AC-RND-010**: Given `ProgramRenderService` for Main, When a Capture endpoint subscribes, Then no second compositor tree is constructed for Main.
- **AC-RND-011**: Given Editor zoom 200%, When the slide is compiled, Then `SlideScene` coordinates remain document-native.
- **AC-RND-012**: Given Application rendering types, When the project is compiled, Then they do not reference `Microsoft.UI.*`.
- **AC-RND-013**: Given a 3840×2160 audience `RenderSize`, When the operator preview slot is 480px wide, Then the published mirror surface is still 3840×2160 and the audience window displays that surface letterboxed — not a 480px capture stretched to the projector.
- **AC-RND-014**: Given a 4K source video on a 4K audience screen, When frames copy through the frame-server, Then the drawing surface is the natural video size (not a preview-sized intermediate).
- **AC-RND-015**: Given an audio-bin cue live on the Audio layer (no video track), When transport Audio Files is selected, Then a clock surface is attached to that player and the scrubber position advances while playing.
- **AC-RND-016**: Given an in-slide video fill on a live slide, When program output is inspected, Then the fill is a live `LiveSurface` clipped to the object path, not a still first-frame composited into the vector raster (REQ-RND-026, [AC-OBJ-002](spec-architecture-slide-objects.md)).
- **AC-RND-017**: Given a timer `DynamicText` node and static lyric nodes, When the timer ticks, Then static batch textures are unchanged (REQ-RND-028).
- **AC-RND-018**: Given AudienceOutput at 3840×2160, When a static lyric slide is taken live, Then no offscreen `CanvasRenderTarget` larger than the slot `ContentPixelSize` is allocated (REQ-RND-016, REQ-RND-033, REQ-RND-036). The slot `CompositionDrawingSurface` MAY equal `TargetPixelSize` (the screen framebuffer, including letterbox). A 7680×4320 supersample of that slot is prohibited.
- **AC-RND-019**: Given a group with opacity 1.0 containing two opaque rectangles with blend `normal`, When rasterized, Then no isolation surface is created for that group (REQ-RND-033). `IsolationSurfacePlanner.NeedsOffscreenIsolationSurface` is false; Direct2D `CreateLayer` is also not required.
- **AC-RND-020**: Given two live profiles that differ only by `ResourceStamp`, When cache keys are compared, Then `RenderProfile.ToCacheKey()` differs and includes `ContentPixelSize` (REQ-RND-002, REQ-RND-019, REQ-RND-028).
- **AC-RND-021**: Given a recorded static display list for a live slide, When only `OutputScreen.RenderSize` changes, Then the host replays the `CanvasCommandList` with a new fit transform and does not recompile `SlideScene` (REQ-RND-034).
- **AC-RND-022**: Given AudienceOutput at 3840×2160, When BGRA working set is computed, Then destination is 33,177,600 bytes and a factor-2 supersample is 132,710,400 bytes (4×) (`LastMileRasterBudget`).
- **AC-RND-023**: Given a 1920×1080 slide on a 200% DPI monitor, When the editor artboard is at 100% zoom and fully visible, Then the composition surface is 3840×2160 and maps 1:1 physical (not a 1920-px bitmap linearly stretched). When zoom is 200% and the artboard is fully visible, Then the surface is 7680×4320 (session DPI 384), not the 100% surface Viewbox-scaled. When zoom is 400% (editor max) and only the viewport intersection is on screen, Then the surface is the visible tile × DPI (for example 2700×1600 DIP → 5400×3200 at session DPI 768), not a 15360×8640 full-artboard bitmap and not an 8192 edge linearly stretched. `LastMileRasterBudget.IntersectArtboardWithViewport` + `ResolveEditorCanvasTile` lock this (REQ-RND-037). A caller that still passes the full displayed artboard to `ResolveEditorRasterSize` MAY allocate up to `MaxEditorRasterEdge` (16384).
- **AC-RND-024**: Given the same 1920×1080 slide at 200% zoom on 200% DPI, When the editor session opens, Then Win2D session DPI is 384 (`96 × 4`) and `CanvasTextLayout` cache keys include that DPI (REQ-RND-038). A square host around a 16:9 slide letterboxes with equal top/bottom offsets (`ResolveDisplayedArtboardLetterbox`); the artboard is not non-uniformly stretched.
- **AC-RND-025**: Given an editor transform session that changes a shape’s local size, When a preview frame is presented, Then the overlay band is re-drawn at the live bounds (REQ-RND-039) and is not a non-uniform `SpriteVisual` scale of the pointer-down raster.
- **AC-RND-026**: Given an editor transform session whose overlay AABB is not fully inside the last-mile clip (partially or fully off the artboard), When the operator moves the layer so more of it intersects the clip, Then that frame’s overlay band is re-drawn at the live transform (REQ-RND-039) and is not a translation of the clipped start raster.
- **AC-RND-027**: Given a transparent slide thumbnail on a 150% DPI display inside a Viewbox-scaled card, When the card is shown, Then host paper is `LayerFillColorDefaultBrush` with `SubtleFillColorSecondaryBrush` pattern cells at 8 DIP on screen (display scale MUST NOT enlarge those cells), and the thumbnail bitmap does not contain an opaque baked checkerboard (REQ-RND-040).
- **AC-RND-028**: Given a transparent-slide thumbnail of a layer at pose A, When that layer is committed at pose B and the thumbnail re-rasters, Then the bitmap shows the layer only at B, not A and B together (REQ-RND-040, REQ-EDT-024).
- **AC-RND-029**: Given a text object with `lineHeight` 1.2 and two newline-separated lines, When `SlideSceneFitter` uniformly fits the scene onto a smaller thumbnail surface, Then `LineHeight` stays 1.2 (not multiplied by the fit scale) and both lines remain distinct with the same relative spacing as the Editor artboard (REQ-RND-004, REQ-OBJ-024).

## 6. Test Automation Strategy

- **Test levels**: Unit tests for `RenderProfile` math, `LastMileRasterBudget`, `IsolationSurfacePlanner`, `SlidePaintRunPlanner`, fitter letterbox, decode-edge policy, node-kind coverage, dynamic-text binding persistence, `BackgroundAboveMediaNote` conditions, stack order. Integration tests for compiler → fitter → fake rasterizer. Host tests for MediaPlaybackList options and first-frame gate with mocked media.
- **Frameworks**: xUnit, FluentAssertions, Moq. Do not use MSTest. Last-mile CPU benches: `tests/ChurchPresenter.Rendering.Benchmarks/LastMileRasterBenchmarks.cs`.
- **Test data**: Square vs 16:9 profiles; destination-pixel audience profiles (factor 1); thumbnail factor 2; timer binding nodes; scenes with and without opaque backgrounds; thumbnail identity-only cards; isolation vs direct-draw groups.
- **CI**: Rendering unit tests on every PR without requiring a GPU where possible (pure math + fake raster). GPU tests optional in packaged E2E.
- **WinUI E2E**: Preview matches live transport; no editor chrome on output; first-frame gate (no flash of empty slot); gapless loop visual continuity. Use `scripts/windows/` + winapp CLI. Never F5 or `dotnet run`.
- **Coverage**: REQ-RND-001–039 mapped. Compiler uniqueness can be asserted by a single registered `ISlideSceneCompiler` service. Paint-class and live-fill tests live with [Slide objects](spec-architecture-slide-objects.md).
- **Measured last-mile CPU** (12-layer lyric fixture, .NET 10, 2026 desktop CPU class): compile ~8.5 µs / ~24 KB; presentation-fit transform ~9 ns; uniform node fit ~0.8 µs; paint-run plan ~1.1 µs; profile cache key ~180 ns. That path SHALL stay under **1 ms**. The ~50 ms warm take-live budget (REQ-VER-030) is for GPU apply and composition, not an 8K supersample allocation.

## 7. Rationale & Context

Lyric projection is a typography problem at room scale. Design tools keep a retained layer graph and rasterize at the **pixels of the surface the operator is looking at** (Sketch: document points, canvas at display density; Figma: tile GPU raster at canvas zoom × device pixel ratio, with MSAA rather than full-frame 2× of an already-4K framebuffer). ChurchPresenter applies the same last-mile rule to the configured audience screen **and** the editor artboard: draw vectors at the destination, do not stretch a 1080 bitmap, do not Viewbox-upscale a 100%-zoom editor surface, and do not spend the 50 ms budget allocating an 8K supersample of a 4K IMAG slot (4× BGRA working set: 33.2 MB → 132.7 MB).

CPU compile/fit/plan for a typical lyric slide is microseconds. The quality bug that motivated destination-pixel raster was the extra 8K `CanvasRenderTarget`, not compiler cost. Isolation bitmaps exist because group opacity and blend must flatten correctly — not because every slide needs a second full-frame target. Opaque normal-blend groups draw children directly (`IsolationSurfacePlanner`).

If thumbnails, preview, and IMAG each pick a different DPI or stretch a 1080 scene onto 4K, operators cannot trust the card they click. One compiler and one `RenderProfile` make density an input, not a fork.

Preview must share player identity because a second `MediaPlayer` will drift, miss loops, and disagree on pause. When Windows cannot attach one player to two surfaces, fan-out of decoded frames preserves one clock. Audio-only players still need a host surface (hidden `MediaPlayerElement`) because frame-server mode without `CopyFrameToVideoSurface` does not pump `PlaybackSession.Position`.

First-frame gating exists because showing an empty slot is a flash of black or fallback in the sanctuary. Gapless `MediaPlaybackList` exists because seek-to-zero reopens decoders and produces a visible hitch on worship loops.

Editor adorners are host-only because rulers and handles are not church content. Dynamic text must store bindings so a saved `.cpres` does not freeze “11:02 AM” into the Sunday file.

`BackgroundAboveMediaNote` exists because Slide sits above Media by product rule; an opaque fill is a silent media killer without a diagnostic.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: Windows graphics (Win2D, Composition) for raster and layer trees.
- **EXT-002**: Windows Media Playback for `MediaPlayer` / `MediaPlaybackList`.

### Third-Party Services

- None required.

### Infrastructure Dependencies

- **INF-001**: Shared GPU device context for offscreen thumbnails and live surfaces.
- **INF-002**: Size-limited raster/decode caches keyed by `ResourceStamp` + profile.

### Data Dependencies

- **DAT-001**: Document slide size, themes, fonts, and resource stamps from portable content.
- **DAT-002**: Runtime providers (timers, clocks, transport position) for dynamic text.

### Technology Platform Dependencies

- **PLT-001**: WinUI 3 + Windows App SDK + .NET 10 + Win2D.
- **PLT-002**: `ProgramRenderService` in the host; profile/compiler/fitter in `ChurchPresenter.Application`.

### Compliance Dependencies

- **COM-001**: Exported stills/video must not include operator chrome or unlicensed watermarks.

## 9. Examples & Edge Cases

```text
// Profile resolution (audience 4K, 16:9 slide)
RenderProfile {
  Intent = AudienceOutput,
  TargetPixelSize = 3840x2160,
  ContentPixelSize = 3840x2160,
  DisplayScale = 1.0,
  VectorSupersampleFactor = 1,
  FitMode = Uniform,
  ResourceStamp = { ContentVersion = scene.Version, ResourceHash = scene.Id }
}
// Last-mile: CompositionDrawingSurface 3840×2160 px (33,177,600 BGRA bytes); Win2D DPI 192 if drawing 1920-wide document units;
// or fitter scales the scene to 3840×2160 and draws at 96 DPI / replays a CanvasCommandList. No 7680×4320 intermediate (132,710,400 bytes).

// Dynamic text
Node { Kind = DynamicText, Binding = { ProviderId = "timer:countdown-1", Format = "m:ss" } }
Prepare/Render -> glyphs "4:59"   // not stored in .cpres
```

**Edge cases.**

- Aspect mismatch: 4:3 slide on 16:9 screen letterboxes inside `ContentPixelSize`; do not non-uniform stretch unless `FitMode` is fill for that payload.
- Platform cannot share `MediaPlayer`: fan out textures; one runtime player; transport commands still target one identity.
- Thumbnail miss: show type chrome; do not block take-live.
- Web node: constrained; failure is a diagnostic rectangle, not a host crash.
- Benchmark intent: may disable caches to measure cold raster; must not change live slot payloads.
- Source invalidation: thumbnail/source scene rebuilds; live compositor keeps frozen `PreparedCue` until take/clear/refresh ([Runtime](spec-architecture-runtime.md)).
- Group nodes: transforms compose; fitter applies once at the scene root, not per nested group in a way that double-scales.
- Group opacity 1.0 / blend normal: draw children directly (no isolation surface).
- Audience 4K: destination raster is 4K, not 8K-then-downsample.

## 10. Validation Criteria

1. `RenderProfile` fields match REQ-RND-002; audience/stage default supersample is 1.
2. `RenderIntent` enum matches REQ-RND-003.
3. Scene node kinds include raster image and dynamic text as distinct kinds.
4. Tests prove Editor adorners are absent from compiled `SlideScene`.
5. Tests prove dynamic text persistence is binding-only.
6. `ProgramRenderService` is the single compositor registration per `ScreenId`.
7. Media loop configuration tests assert `AutoRepeatEnabled` and `MaxPlayedItemsToKeepOpen > 0`.
8. First-frame gate tests: slot visibility is false until ready.
9. Application rendering assemblies reference no `Microsoft.UI.*`.
10. WinUI E2E via `scripts/windows/` + winapp CLI for preview identity, gate, and no-adorner output.
11. `LastMileRasterBudget` 4K/8K byte constants match AC-RND-022; live intents throw if an offscreen target exceeds `ContentPixelSize`.
12. `IsolationSurfacePlanner` rejects isolation for opaque normal-blend groups (AC-RND-019).
13. `RenderProfile.ToCacheKey()` includes stamp + destination density (AC-RND-020).
14. Editor visible-tile raster includes zoom (AC-RND-023); a fully visible 200% artboard at 200% DPI is 7680×4320 for a 1920×1080 slide; a 400% crop is viewport × DPI (not a Viewbox upsample of 3840×2160).
15. Editor composition session DPI matches destination density (AC-RND-024); `SceneCanvasView` centers a Uniform artboard (no Viewbox).

## 11. Related Specifications / Further Reading

- [Product model](spec-architecture-product-model.md)
- [Runtime](spec-architecture-runtime.md)
- [Output](spec-architecture-output.md)
- [Slide objects](spec-architecture-slide-objects.md)
- [Authoring](spec-design-authoring.md)
- [Media](spec-design-media-audio.md)
- [Outputs / Looks / capture](spec-design-outputs-broadcast.md)
- [Import](spec-design-import.md)
- [Native presentation](spec-schema-cpres-v1.md)
