---
title: ChurchPresenter Slide Object and Scene Paint Architecture
version: 1.23
date_created: 2026-09-04
last_updated: 2026-10-12
owner: ChurchPresenter
tags: [architecture, app, slide-objects, rendering]
---

# Introduction

This specification is the target-state contract for **slide objects**: the scene-graph nodes on a presentation slide. It binds the ProPresenter-class operator model (one painted element with path, fill, stroke, shadow, feather, optional text, and optional live fill) to ChurchPresenter’s four-system output engine (Scene Rasterization, Media Quality Policy, Layer Compositor, Screen Frame Publisher). Document objects persist in `.cpres`. The compiler emits an immutable `SlideScene`. The host paints classified node visuals — never a stretched 1080p bitmap of the whole slide onto a 4K screen.

Operator-visible object behavior is cloned from ProPresenter 7’s Presentation Editor and `Graphics.Element` model (path + fill + stroke + shadow + feather + optional text; media fills may be image, video, live input, or web). Native persistence is ChurchPresenter JSON, not Protocol Buffers. Vendor-specific data links are omitted.

## 1. Purpose & Scope

**Purpose.** Make slide objects first-class for **quality** (vector text at output density, live fills not first-framed), **performance** (per-node / batch caches, reused surfaces, `DrawTextLayout` reuse), and **reliability** (placeholders, first-frame gates, freeze, no compositor teardown on object ticks).

**Audience.** Agents implementing `SlideSceneCompiler`, `SlideScene` nodes, `SceneSurfaceRenderer`, `LayerStackHost` Slide-slot composition, Editor inspector paint tabs, `.cpres` layer JSON, and ProPresenter import mapping.

**In scope.**

- Three layers of identity: document object, compiled scene node, host visual.
- Shared **paint stack** on every object kind.
- Fill kinds including live fills; object effect stack (drop shadow, inner shadow, layer blur, background blur, noise, texture, glass); text shadow; stroke; feather; blend.
- `ScenePaintClass` and Slide-slot compositor strategy (batched static vs per-node live).
- Cache keys, invalidation vs live freeze, surface reuse.
- Shape families, text scale/fit, data-link bindings that are in product scope.
- Import mapping from ProPresenter `Graphics.Element` / `Slide.Element`.

**Out of scope.** Output layer stack and Looks ([spec-architecture-output.md](spec-architecture-output.md)). Cue pipeline except where prepared cues carry `SlideScene` ([spec-architecture-runtime.md](spec-architecture-runtime.md)). Media-bin cues that target the Media output layer ([spec-design-media-audio.md](spec-design-media-audio.md)). Editor adorners and transform chrome ([spec-architecture-editor.md](spec-architecture-editor.md), [spec-architecture-editor-selection.md](spec-architecture-editor-selection.md)) — transform **fields** remain REQ-OBJ-017; selection-outline math is not duplicated here. Writing ProPresenter files.

**Assumptions.** WinUI 3 + Windows App SDK + .NET 10 + Win2D + Windows Composition + `MediaPlayer`. `ChurchPresenter.Application` has no `Microsoft.UI.*`. Live payloads freeze at take-live.

## 2. Definitions

| Term | Definition |
|---|---|
| **Document object** | Persisted slide layer in `.cpres` (`SlideLayer` / JSON `layers[]`). Editable. Stable `id`. |
| **Compiled scene node** | Immutable `SlideSceneNode` produced by `SlideSceneCompiler` at document slide size. |
| **Host visual** | Win2D and/or Composition visual the adapter creates from a node (or a static batch). Never persisted. |
| **Paint stack** | Shared object appearance: `fills[]`, `strokes[]`, `effects[]`, feather, blend mode, opacity, path/shape. Independent of output-layer z-order. |
| **Text paint** | Glyph appearance on a text-capable node: glyph fill, glyph stroke/outline, text shadow, scale behavior. Independent of the object paint stack. |
| **Live fill** | A fill whose pixels move after take-live (video, live input, web, background-effect of layers behind). Must not be baked into a still. |
| **ScenePaintClass** | Compiler classification of how a node (or a contiguous static batch) is realized: `StaticVector`, `CachedRaster`, `LiveSurface`, `DynamicGlyphs`. |
| **Static batch** | Maximal contiguous z-run of `StaticVector`/`CachedRaster` nodes with no live/dynamic neighbor requirement to split. May raster to one cached texture. |
| **Object path** | Closed geometry that clips fill and hosts stroke (rectangle, ellipse, star, polygon, arrow, custom bezier). |
| **Data link** | Binding that supplies text or fill from a runtime provider (timer, clock, named object, current/next slide). Stored as binding, not last glyphs. |
| **editorHidden** | Document flag. Editor ghosts/hides the object. Does not imply output omission. |
| **outputVisibility** | Compile-time conditions (screen class, Look, destination). Independent of `editorHidden`. |
| **In-slide media** | Media node or media fill that travels in the Slide (or Announcements) payload. Distinct from a Media-layer action. |
| **Background effect fill** | Fill that samples composed content **behind** this object (blur/invert). Class `LiveSurface`. |

## 3. Requirements, Constraints & Guidelines

### Identity and compiler

- **REQ-OBJ-001**: Every slide object SHALL have a stable `id`, integer z-order, name, lock, `editorHidden`, `outputVisibility`, transform, and paint stack. Array order in `layers[]` is z-order (index 0 = back).
- **REQ-OBJ-002**: Document kinds SHALL be `text`, `shape`, `media`, `live-input`, `web`, `vector`, `group`. There is no persist kind `dynamic-text`. A `text` layer MAY carry **either** a theme projection (`themeTextBinding`: `textBlockId` / `role` → slide `textBlocks[]`) **or** a runtime data link (`textBinding`: timer, clock, named object, current slide, …). Those two bindings SHALL NOT share one JSON shape. The compiler SHALL emit `SlideSceneNodeKind.DynamicText` only for runtime data links (not for theme-resolved lyric text).
- **REQ-OBJ-003**: `SlideSceneCompiler` SHALL be the only path from document+theme+Look variant+build index → `SlideScene`. Editor, thumbnail, preview, audience, stage, and export SHALL use that compiler with different `RenderProfile` values ([spec-architecture-rendering.md](spec-architecture-rendering.md)).
- **REQ-OBJ-004**: Compiled nodes SHALL include `PaintClass`, paint stack, text paint when applicable, geometry, and resource stamps. Compiler SHALL NOT drop fills, strokes, effects, shadows, feather, blend, text outline, text shadow, or text scale behavior that the document stores.
- **REQ-OBJ-005**: `editorHidden` SHALL NOT appear as a reason to omit a node from audience/stage `SlideScene`. `outputVisibility` SHALL. Objects whose bounds do not intersect the artboard SHALL persist and MAY appear in Editor; they SHALL be omitted from output scenes (AUTH-018).
- **REQ-OBJ-006**: Theme layers compile first (back), then slide layers, except slide `text` nodes that exist only to feed a theme binding SHALL NOT double-draw ([existing compiler theme-text skip](spec-architecture-rendering.md)). Look theme variants produce `VariantScenes` without duplicating the document.

### Paint stack (object)

- **REQ-OBJ-010**: Object fill SHALL be a discriminated `kind`: `solid`, `linearGradient`, `radialGradient`, `angleGradient`, `diamondGradient`, `image`, `video`, `liveInput`, `web`, `objectRef`, `backgroundBlur`, `backgroundInvert`. Disabled fills SHALL round-trip and SHALL NOT paint. Document `fills[]` order SHALL be inspector list order: index 0 is the top of the stack (painted last; later entries paint underneath). Reordering fill rows SHALL persist that permutation. Add fill SHALL insert at index 0. Gradient kinds SHALL persist `gradient.stops[]` of `{ color, position, opacity? }` (`position` 0–100, `opacity` 0–1 default 1) and optional `angle` degrees. Flip-gradient SHALL rewrite each stop `position` to `100 − position`. Rotate-gradient SHALL rewrite `angle` to (`angle` + 90) mod 360. The compiler SHALL emit those stops (including per-stop opacity) onto `SceneGradient`.
- **REQ-OBJ-011**: `image` fills SHALL classify `CachedRaster` and decode per Media Quality Policy (REQ-RND-017). `video`, `liveInput`, and `web` fills SHALL classify `LiveSurface`. `objectRef` (fill from another object’s appearance) SHALL snapshot the referenced object’s compiled paint at prepare time; if the referenced object is `LiveSurface`, the ref is also `LiveSurface` (same player identity is prohibited — texture fan-out or shared frame server).
- **REQ-OBJ-012**: `backgroundBlur` / `backgroundInvert` SHALL classify `LiveSurface`. Default sample source is the composed content **below the Slide layer** on that screen (Media, then Live Video) — matching ProPresenter 7.11+ Background Effects — not a still of the slide bitmap. Optional “behind this object” samples already-composed Slide-slot siblings under this z. Host applies Win2D `GaussianBlurEffect` or invert and clips to the object path. Failure SHALL paint a diagnostic placeholder, not crash. Never bake this fill at take-live.
- **REQ-OBJ-013**: Stroke SHALL support enable, paint kind (`solid`, `linearGradient`, `radialGradient`, `angleGradient`, `diamondGradient`), color, optional `gradient` (same stop/angle/opacity contract as fill: `angle` degrees and `stops[]` of `{ color, position, opacity? }` with `position` 0–100 and `opacity` 0–1 default 1), opacity, width, style (`solid`, `squareDash`, `shortDash`, `longDash`), optional dash pattern, position (`center`, `inside`, `outside`), join (`miter`, `round`, `bevel`), miter angle (degrees; used when join is `miter`), width profile (`uniform`, `wedge`, `taper`, `quarterTaper`, `eye`, `mirroredTaper`), and `widthProfileReversed`. Document `strokes[]` order SHALL be inspector list order: index 0 is the top of the stack (painted last; later entries paint underneath). Reordering stroke rows SHALL persist that permutation. Add stroke SHALL insert at index 0. Stroke paint kind SHALL NOT include `image` or other live fill kinds. The compiler SHALL emit `SceneStroke.Kind` / `SceneStroke.Gradient` from those fields; disallowed kinds (including `image`) SHALL compile as `Solid`. Missing `join` SHALL compile as `round`. Missing `widthProfile` SHALL compile as `uniform`. Missing `miterAngle` SHALL compile as 28.96. Host raster SHALL map join to Win2D `CanvasLineJoin` (`Miter` / `Round` / `Bevel`) and miter angle θ to `MiterLimit` = `1 / sin(θ/2)` (SVG/Direct2D). Uniform width profiles SHALL `DrawGeometry` with that stroke style. Non-uniform profiles SHALL paint a variable-width strip whose half-width follows the profile along path length (wedge: 1→0; taper: 1→0.25; quarterTaper: 0.25→1 at t=0.25→0.25; eye: 0→1→0; mirroredTaper: 0.25→1→0.25); `widthProfileReversed` SHALL sample `1-t`. Non-uniform profiles SHALL NOT apply to dashed styles (dashed wins; raster stays uniform-width dash). Host raster SHALL paint each gradient kind through a dedicated `ISceneGradientRenderer`: linear (`CanvasLinearGradientBrush` along `angle`), radial (`CanvasRadialGradientBrush` from object-bounds center; `angle` unused), angular/conical (object-bounds `CanvasImageBrush` of wedges from `angle`), diamond (object-bounds `CanvasImageBrush` sampled by Manhattan distance from center after rotation by `angle`, so iso-lines are diamonds). Empty or missing `gradient` SHALL fall back to the stroke `color` as solid. Stroke follows the object path. On a shape or vector that path is the object path. On a text layer that path is the glyph outlines, placed with the glyphs, not the text-box rectangle, and the contour of each painted strikethrough and underline, including an underline that has its own fill. A strikethrough or following underline that is not painted because the glyph fill is off is not stroked. Center lies on the contour. Inside is clipped to the interior. Outside lies outside the contour so the fill stays whole. The stroke paints when the glyph fill is off. A disabled stroke does not paint. A stroke edit (enable, color, opacity, width, position, style, join, miter, dash, or gradient) SHALL re-raster those contours on the next display frame from the live values. Stroke width is a document unit: editor interactive resize MUST keep that width by re-drawing the path at the live local box, not by scaling a baked raster ([REQ-SEL-043](spec-architecture-editor-selection.md)).
- **REQ-OBJ-014**: Object effects SHALL be the inspector Effects stack `effects[]`, independent of text shadow. Index 0 is the top of the stack. Reordering rows SHALL persist that permutation. Add SHALL insert at index 0. Each row SHALL support enable, remove, and a settings flyout. That flyout SHALL place each field-group caption above its controls, and every numeric field SHALL use its prefix label or icon as the scrub handle. Kind SHALL be `drop-shadow`, `inner-shadow`, `layer-blur`, `background-blur`, `noise`, `texture`, or `glass`. A layer SHALL hold at most eight drop shadows, eight inner shadows, one layer blur, one background blur, two noise effects, one texture, and one glass. Adding or changing kind past a cap SHALL NOT insert. Figma shader effects are imported custom programs and SHALL NOT be a native kind. Legacy `shadows[]` (and singular `shadow` when `shadows[]` is missing or empty) SHALL read as drop-shadow effects when `effects[]` has no drop shadow: `offsetX = cos(angle) * offset`, `offsetY = sin(angle) * offset`, `blur = radius`, `spread = 0`. Writers SHALL persist `effects[]` and SHALL project drop-shadow effects back to `shadows[]` (`angle = atan2(offsetY, offsetX)`, `offset = hypot`, `radius = blur`) so older readers keep drop shadows. Host paint order, bottom to top: the first enabled background blur or glass in list order (only one; they share one backdrop slot); drop shadows behind the object, later list entries underneath; fills; inner shadows clipped inside the path; strokes; then layer blur, noise, and texture applied bottom-to-top so a row above another in the list is applied later. Drop shadow and inner shadow: `offsetX`, `offsetY`, `blur` ≥ 0, `spread` (positive drop spread expands the mask, positive inner spread contracts it), `color`, `opacity` 0–1. Layer blur and background blur: `uniform` (one `radius`) or `progressive` (`startRadius` at the top edge, `radius` at the bottom edge). Background blur and glass sample content already drawn behind the object and clip to the path; a fully opaque fill hides them. Noise: `mono` (one color + opacity), `duo` (two colors + opacities), or `multi` (opacity only); `sizeX`, `sizeY`, `density` 0–1. Texture: `sizeX`, `sizeY`, `radius` (how far the distress extends past the path), `clipToShape` (true keeps the distress inside the path; drop shadows still use the unclipped object mask). Glass: `lightAngle` degrees, `lightIntensity` 0–1, `refraction`, `depth`, `dispersion`, `frost`, and `splay` each 0–100. Drop shadow and layer blur SHALL extend past the layer bounds and, on text, past the glyph ink and the text-box rectangle. Noise follows the painted alpha (the shape, or the glyph ink on text) and SHALL NOT be cut off by the layer rectangle or the text-box rectangle. Texture with `clipToShape` false extends past the path by its radius. `clipContent` SHALL NOT clip drop shadow, layer blur, noise, or unclipped texture. Inner shadow, background blur, glass, and texture with `clipToShape` true stay inside the path. Drop shadow, inner shadow, and mono and duo noise SHALL paint the stored color and opacity. Multi noise uses opacity only. Host realization uses Win2D `CanvasCommandList`, `GaussianBlurEffect` (soft border so the fringe is not cut off at the source bounds), and `MorphologyEffect`. Cache with the static batch. Text shadow stays the glyph shadow in REQ-OBJ-022.
- **REQ-OBJ-015**: Feather SHALL support enable, radius, and style (`inside`, `center`, `outside`). Host: alpha-edge blur clipped to path. Cache with the static batch when the node is not `LiveSurface`; live nodes feather the composed brush.
- **REQ-OBJ-016**: Blend mode SHALL be a closed enum: `normal`, `multiply`, `screen`, `overlay`, `darken`, `lighten`, `plusLighter`. Unknown imported modes persist as opaque metadata and paint `normal` plus an import/compile warning. Host maps to Win2D `BlendEffect` or Composition blend; stringly-typed unused `BlendMode` on nodes is prohibited.
- **REQ-OBJ-017**: Transform SHALL include x, y, width, height, rotation degrees, opacity 0–1, flipX, flipY, clipContent, lockAspectRatio, and corner radii (uniform and per-corner). Path shape data MAY add star points, polygon sides, arrow control, rounded-rect roundness. Group nodes compose child transforms; `SlideSceneFitter` applies once at scene root (REQ-RND-004, group edge case).

### Text paint and data links

- **REQ-OBJ-020**: Text-capable nodes SHALL persist rich content as ChurchPresenter text (plain + optional run styles). ProPresenter RTF SHALL map on import to native runs; native save SHALL NOT write RTF.
- **REQ-OBJ-021**: Glyph fill kinds: `solid`, `linearGradient`, `radialGradient`, `media` (image or video), `cutOut` (knockout to show layers behind glyphs). Video/live glyph fill is `LiveSurface` (alpha from glyphs, color from player). `cutOut` is `LiveSurface`. On a text layer, the first enabled object fill supplies the glyph paint when a separate glyph fill is unset: its color and opacity for a solid, or its gradient. When every object fill is disabled, glyphs are not filled. `style.color` and the disabled fill entries remain. `style.color` SHALL NOT substitute for a disabled fill. Outline and text shadow stay independent of that visibility control. Strikethrough, and an underline whose fill is empty, use that same object fill — its color and opacity, or its gradient — and SHALL NOT paint when the fill is off. An underline with its own fill still paints that fill.
- **REQ-OBJ-022**: Glyph stroke (outline) SHALL be independent of object stroke: enable, color, width. Object strokes on a text layer paint the glyph contours and the contours of a painted underline or strikethrough (REQ-OBJ-013) and SHALL NOT replace `style.outline`. Text shadow SHALL be independent of the object effect stack: enable, color, opacity, angle (degrees), offset, and radius. Object effects on a text layer follow the painted glyph alpha, not the text-box rectangle.
- **REQ-OBJ-023**: Text scale behavior SHALL be `none`, `fitBoxToText`, `shrinkToFit`, `growToFit`, `shrinkOrGrowToFit` (ProPresenter `ScaleBehavior` mapping). Overflow remains in the document; Editor shows overflow when selected; thumbnails MAY clip (AUTH-069). Font scale applies when `textBoxSizing` is `fixed`. Auto width and auto height lay out at the styled font size (AUTH-086).
- **REQ-OBJ-034**: Text box sizing SHALL be `fixed` (default when missing), `autoHeight`, or `autoWidth`, persisted as `textBoxSizing` (AUTH-086). New text SHALL use a fixed box and `shrinkToFit`. `fitBoxToText` uses auto height: width stays, text wraps, height hugs from the top. Auto width hugs the longest line. The host SHALL measure once per change and SHALL NOT clone the slide per keystroke.
- **REQ-OBJ-024**: Alignment: horizontal `left` \| `center` \| `right` \| `justified`; vertical `top` \| `middle` \| `bottom`. Horizontal `justified` (the alias `justify` is the same alignment) fills the text box: every wrapped line except the last distributes extra space between words, and the last line of the paragraph stays at the start edge. The canvas renderer and the in-place editor SHALL accept the stored token `justified`. Line height multiple, letter spacing/kerning, padding/margins, capitalization (`none`, `uppercase`, `lowercase`, `title`, `smallCaps`, `smallCapsForced`; `allCaps` reads as `uppercase` and `titleCase` as `title`) SHALL compile into `TextSceneNode` / `DynamicTextSceneNode`. Text decoration is strikethrough or underline, not both (turning one on clears the other; either may be off). Underline style, thickness and offset as percentages of the font size (`0` is Auto). Auto thickness is the font’s underline thickness, or one sixteenth of the font size when the face does not provide one. Auto offset places the top of the underline at the font’s underline position below the baseline, which is the original position Figma and Sketch use, not on the baseline. An explicit offset percent is the distance from the baseline to the top of the stroke: positive moves the underline down, away from the glyphs, and negative moves it up. Strikethrough is a line through the center of the glyphs, with its top at the font’s strikethrough position above the baseline and its thickness from that face. Skip ink defaults on: the underline breaks where a glyph crosses it and leaves a gap so the line does not touch the glyph. Skip ink off draws that underline through the crossing. Strikethrough does not skip ink. Underline fill (empty follows the text fill; a separate fill may be solid, a gradient, or an image). Each underline spans only the glyphs on that line, from the first character to the last, and SHALL NOT run the width of the text box. A line with no glyphs gets no underline. Horizontal alignment places that span), vertical trim (`none` \| `capHeight`), list style (`none` \| `bullet` \| `numbered`), paragraph spacing, truncation (ellipsis, optional max lines), wrap style (`auto` \| `balance` \| `pretty`), paragraph indent, hanging punctuation, hanging lists, and OpenType flags SHALL compile the same way. `smallCaps` and `smallCapsForced` keep the stored characters and request the OpenType small-cap features. List markers, paragraph spacing, and balance/pretty breaks are layout-only and SHALL NOT rewrite the document string. `balance` evens line lengths. `pretty` avoids a one-word last line. Cap-height trim removes the empty leading above the cap height of the first line and below the baseline of the last line. The top edge of the trimmed block is that cap height. The bottom edge is that baseline. The space between lines stays. A descender on the last line may extend past the bottom edge; the trim does not clip glyphs unless the layer clips its box. A fixed text box keeps the operator’s width and height; the trimmed block is placed with the layer’s vertical alignment (top puts the cap height on the top content edge, bottom puts the last baseline on the bottom content edge, middle centers the trimmed block). Auto height and auto width, including fit-box-to-text, hug that trimmed block and keep the top edge pinned. `lineHeight` is a unitless multiple of default line spacing (typically ~1.0–2.0). `SlideSceneFitter` SHALL leave that multiple unchanged when scaling font size and box size ([REQ-RND-004](spec-architecture-rendering.md)).
- **REQ-OBJ-025**: Line-behind-text (`text_line_mask`) SHALL persist as `lineFillMask` (enable, offsets, style `fullWidth` \| `lineWidth` \| `maxLineWidth`) and paint as a shape behind each line using the object fill clipped to line bounds — `StaticVector` unless the fill is live.
- **REQ-OBJ-026**: In-scope data links SHALL store bindings, not resolved strings: countdown, countdown-to-time, elapsed, system clock, video countdown, audio countdown, media remaining, scripture reference, copyright fields, custom fields, named text object, current/next slide text or notes, group name/color, slide label, playlist item name, auto-advance remaining, capture status, playback marker, ticker (local text). **Omitted:** RSS/file network feeds as required product features (import MAY skip with report code `SkippedPartnerDataLink` / `SkippedNetworkFeed`).
- **REQ-OBJ-027**: Visibility links (show object when another object has/has-no text, timer running/expired, capture active, etc.) SHALL evaluate at prepare and on provider ticks for live payloads that already contain those bindings. They SHALL NOT mutate the frozen scene graph identity; they toggle `IsVisible` on the compiled node inside the frozen payload’s dynamic overlay state owned by the runtime, or the compiler emits a visibility binding the host re-evaluates. Document edits still do not replace the payload.
- **REQ-OBJ-028**: Glyph layout SHALL use the object’s **rectangular** text box (bounds + padding/margins). Text SHALL NOT be clipped to a non-rectangular object path. Shape fill/stroke still follow the path. `clipContent` on the transform clips the box, not an arbitrary star/polygon silhouette of glyphs.
- **REQ-OBJ-029**: Compiler SHALL apply `letterSpacing` / kerning to the text layout. Per-corner radii SHALL compile onto `SceneNodeTransform` and clip; shape `"rounded"` SHALL use stored roundness, not a hardcoded 10% of bounds.
- **REQ-OBJ-033**: Audience **timer/clock Messages** (Show Controls → Messages layer) remain `OutputLayerKind.Messages` overlays, not slide objects. A slide may **also** bind a text object to a timer (REQ-OBJ-026). Those two surfaces SHALL NOT share a scene graph.

### Shape families and groups

- **REQ-OBJ-030**: Shape `shapeType` SHALL include `rectangle`, `roundedRectangle`, `ellipse`, `isoscelesTriangle`, `rightTriangle`, `rhombus`, `star`, `polygon`, `rightArrow`, `doubleArrow`, `line`, `custom`. Unknown types persist and render as rectangle plus warning.
- **REQ-OBJ-031**: `star` SHALL persist `innerRadius` and `pointCount`. `polygon` SHALL persist `sideCount`. `roundedRectangle` SHALL persist `roundness`. `rightArrow` / `doubleArrow` SHALL persist control point. `custom` / `vector` SHALL persist path data + viewBox + fillRule.
- **REQ-OBJ-032**: `group` SHALL persist child object ids (or nested layers). Compile to `GroupSceneNode`. Builds and visibility apply to the group or to children, not both conflicting; child overrides win. Flattening groups on write is prohibited.

### In-slide media vs Media layer

- **REQ-OBJ-040**: A `media` document object (or `video`/`image` fill) SHALL travel with the Slide or Announcements payload, follow builds and slide clear, and SHALL NOT occupy `OutputLayerKind.Media` (AUTH-013).
- **REQ-OBJ-041**: A media-layer **action** SHALL target `OutputLayerKind.Media` via ActionBatch and MAY persist across slide takes (AUTH-014). Both on one slide is valid and independently controlled.
- **REQ-OBJ-042**: Theme **media actions** compile to Media-layer actions. Theme **media objects** (Theme Editor media button onto the theme slide) compile as in-slide media in the Slide payload (Renewed Vision Theme Editor distinction).
- **REQ-OBJ-043**: In-slide video and live-input nodes/fills SHALL use a player identity owned by the **Slide (or Announcements) layer slot**, distinct from the Media-layer player. Preview SHALL share that identity (REQ-RND-009). A second semantic `MediaPlayer` for preview is prohibited.
- **REQ-OBJ-044**: In-slide video SHALL honor first-frame gate (REQ-RND-011) **per LiveSurface node**. Until ready, that node is hidden or shows the last good frame; other static nodes on the slide remain visible. Baking a decoder first-frame still into the Win2D slide bitmap as the live representation is prohibited.
- **REQ-OBJ-045**: Video backgrounds on the slide (`background.kind = video`) SHALL classify as `LiveSurface` behind all objects in the Slide slot, same player-identity rules as in-slide video. Opaque slide background color remains subject to `BackgroundAboveMediaNote` when it would hide the **Media output layer** (REQ-OUT-008) — that diagnostic is about output-stack Media, not in-slide video.

### ScenePaintClass and Slide-slot compositor

- **REQ-OBJ-050**: Every compiled node SHALL carry `ScenePaintClass`:
  - `StaticVector` — text glyphs (static string), shapes, vectors, solid/gradient fills, strokes.
  - `CachedRaster` — still image nodes/fills, baked effect textures.
  - `LiveSurface` — video, live input, web, background-effect, live glyph/object fills.
  - `DynamicGlyphs` — data-linked text whose glyphs change on provider ticks.
- **REQ-OBJ-051**: When a scene contains **zero** `LiveSurface` and **zero** `DynamicGlyphs` nodes, the host MAY raster the entire slide to one **destination-pixel** `CompositionDrawingSurface` (`ContentPixelSize`, REQ-RND-016). Full-frame 2× supersample of that surface is prohibited for audience/stage. This is an optimization, not a different compiler.
- **REQ-OBJ-052**: When a scene contains any `LiveSurface` or `DynamicGlyphs`, the Slide (or Announcements) slot SHALL be a `ContainerVisual` of z-ordered children: static batches as cached textures, live nodes as clipped `CompositionSurfaceBrush` (or web subsurface), dynamic glyphs as a small Win2D surface refreshed on tick. The audience window still mirrors the canonical screen compositor (REQ-OUT-024).
- **REQ-OBJ-053**: Static batches SHALL be maximal contiguous z-runs. Inserting a live node splits the batch. Cache key: `(batchOrNodeId, ResourceStamp, profile identity, buildIndex, themeVariantId, geometry hash)`.
- **REQ-OBJ-054**: Changing only a dynamic text provider value SHALL NOT rebuild static batch textures and SHALL NOT rebind Media-layer or in-slide players.
- **REQ-OBJ-055**: `CompositionDrawingSurface` instances SHALL be reused when pixel size and device are unchanged. Allocating a new drawing surface on every `Render()` / tick is prohibited. Device-lost SHALL recreate surfaces and keep the frozen `PreparedCue`.
- **REQ-OBJ-056**: Vector/text in static batches rasterize at destination `ContentPixelSize` with Direct2D AA (REQ-RND-016). Thumbnail intent MAY still use `VectorSupersampleFactor` 2. Live video frames use natural video size / Media Quality Policy, clipped to object path in slot pixels — not pre-scaled to preview DIP size (REQ-RND-024).
- **REQ-OBJ-057**: Audience/stage text antialiasing SHALL use grayscale (Direct2D coverage; correct on transparent intermediates). Editor 100% zoom MAY use ClearType. `DrawText` that rebuilds a layout every call for unchanged text is prohibited; use cached `CanvasTextLayout` (or equivalent) keyed by content+format+box+stamp.

### Builds, freeze, reliability

- **REQ-OBJ-060**: Build in/out/emphasis persist as slide-root `buildSteps[]` (not `animations.buildIn` / `animations.buildOut` without `buildSteps`). Triggers: `withSlide`, `onClick`, `withPrevious`, `afterPrevious`, `afterTransition`. Delivery for text: `all`, `byBullet`, `underline`. Compile uses `BuildIndex` / `VisibleLayerIds` on `SceneCompileRequest`. Empty list means all initially visible objects show on take (AUTH-043, AUTH-070). When `BuildIndex` is `>= 0`, a layer with an `in` step stays hidden until that step’s index is reached; a later unreached `in` on the same layer SHALL NOT hide it again. A step with direction `out` hides its layer once `BuildIndex` has reached that step, until a later reached `in` shows it again. Direction `emphasis` SHALL NOT change visibility. `BuildIndex` `-1` (Editor, thumbnail, and operator preview compiles) SHALL NOT apply build-step hiding, so authoring always shows every `layer.Visible` object. Build transitions animate inside the Slide payload; they SHALL NOT restart Media-layer playback.
- **REQ-OBJ-061**: Take-live SHALL freeze the compiled `SlideScene` **and** the LiveSurface player identities captured at prepare. Source document edits invalidate source cues only (REQ-PRO-016). **Next-build** SHALL be a `LiveCommand` that advances `BuildIndex` on the frozen Slide/Announcements payload without replacing the cue identity ([runtime](spec-architecture-runtime.md) REQ-RT-024). Next-slide (Space / Right Arrow) SHALL NOT be overloaded as next-build when remaining builds exist — next-build is a distinct binding (AUTH-061).
- **REQ-OBJ-062**: Missing media/font/device SHALL produce a visible diagnostic placeholder (bounds + icon/chrome in Editor; bounds + dim glyph on output) and a `SceneDependency` with `IsResolved = false`. The host SHALL NOT crash or reveal the Windows desktop through a hole in the Slide layer (fallback still belongs to the screen, REQ-OUT-007).
- **REQ-OBJ-063**: Web nodes/fills SHALL follow SEC-RND-001: operator-chosen URI, constrained; failure is a diagnostic rectangle.
- **REQ-OBJ-064**: Warm take-live of a prepared slide with only static batches SHALL meet the ~50 ms budget (REQ-VER-030). LiveSurface nodes that are already first-frame-ready SHALL not cold-open decoders on retake of the same source on the same slot (REQ-OUT-023 applied to in-slide players).

### Constraints, guidelines, patterns

- **CON-OBJ-001**: Application scene/paint types SHALL NOT reference `Microsoft.UI.*`. Host adapters bind Win2D, Composition, `MediaPlayer`, and WebView2.
- **CON-OBJ-002**: Native write format is `.cpres` JSON. Do not persist Protocol Buffer `Graphics.Element` blobs except as optional opaque import `extensionData` for unmapped fields.
- **CON-OBJ-003**: No vendor-specific service objects on slides.
- **GUD-OBJ-001**: Prefer one destination-pixel static batch per contiguous run over one texture per rectangle when blend mode is `normal` and no live split or isolation is required. Skip isolation bitmaps when a single child would produce the same pixels (`IsolationSurfacePlanner`, REQ-RND-033).
- **GUD-OBJ-002**: Inspector: object selected → Shape (object paint; no Path properties section) and Text (when text-capable) tabs; Presentation/Slide when none selected ([spec-architecture-editor.md](spec-architecture-editor.md), [AUTH-079](spec-design-authoring.md), [AUTH-083](spec-design-authoring.md)).
- **PAT-OBJ-001**: Document object → `SlideSceneCompiler` → nodes with `PaintClass` → host: batch raster / live clip / dynamic glyphs → Slide slot in `LayerStackHost` → screen publisher.
- **PAT-OBJ-002**: Import: ProPresenter `Slide.Element` + `Graphics.Element` + `DataLink` → native object + paint + binding; skip unsupported data links; report codes.
- **SEC-OBJ-001**: Object-ref and visibility-link evaluation SHALL be acyclic. Cycles compile with a warning and disable the link.

## 4. Interfaces & Data Contracts

### 4.1 Three identities

```text
.cpres layers[]  (document object)
  -> SlideSceneCompiler
       -> SlideScene.Nodes[]  (compiled node + PaintClass + stamps)
            -> Host adapter
                 -> static batch texture | LiveSurface visual | dynamic glyph surface
                      -> LayerStackHost Slide/Announcements slot
                           -> ProgramRenderService publisher
```

### 4.2 Paint types (Application, host-neutral)

```csharp
enum ScenePaintClass { StaticVector, CachedRaster, LiveSurface, DynamicGlyphs }

enum ObjectFillKind
{
    Solid, LinearGradient, RadialGradient, AngleGradient, DiamondGradient,
    Image, Video, LiveInput, Web, ObjectRef,
    BackgroundBlur, BackgroundInvert
}

sealed record SceneGradientStop(string Color, double Position, double Opacity = 1); // Position 0–100, Opacity 0–1

sealed record SceneGradient(double? Angle, IReadOnlyList<SceneGradientStop> Stops);

enum BlendModeKind { Normal, Multiply, Screen, Overlay, Darken, Lighten, PlusLighter }

enum TextScaleBehavior { None, FitBoxToText, ShrinkToFit, GrowToFit, ShrinkOrGrowToFit }

sealed record ObjectFill(
    string Id,
    ObjectFillKind Kind,
    bool Enabled,
    double Opacity,
    string? Color,
    SceneGradient? Gradient,
    string? MediaId,
    string? Fit,
    string? Url,
    string? SourceId,
    string? ObjectId);

sealed record ObjectStroke(
    string Id, bool Enabled, string Color, double Opacity, double Width,
    string Style, string Position, string Join, double MiterAngle,
    string WidthProfile, bool WidthProfileReversed,
    ObjectFillKind Kind, SceneGradient? Gradient);

sealed record ObjectShadow(
    bool Enabled, string Color, double Opacity, double AngleDegrees,
    double Offset, double Radius);

sealed record ObjectFeather(bool Enabled, double Radius, string Style);
```

`SlideSceneNode` SHALL carry `PaintClass`, paint stack (`Fills`, `Strokes`, `Shadows` with `Shadow` as the first enabled compiled shadow for isolation), `Feather`, `BlendModeKind` (not an unbound string). Host raster SHALL paint `Fills`, `Strokes`, and `Shadows` last-to-first so document index 0 is visually on top of that stack. Compiler `SceneStroke` uses the same fields as `ObjectStroke`; `Kind` is coerced via `ObjectFillKindExtensions.ParseStrokePaint` (REQ-OBJ-013). `TextSceneNode` / `DynamicTextSceneNode` SHALL carry text paint and `TextScaleBehavior`. `DynamicTextSceneNode.Binding` is `DynamicTextBinding` (REQ-RND-015).

### 4.3 Host mapping (Windows)

| PaintClass | Host |
|---|---|
| StaticVector | Win2D into cached destination-pixel `CompositionDrawingSurface` (batch or node), grayscale AA; `CanvasCommandList` replay when size changes |
| CachedRaster | Decode per Media Quality Policy; `DrawImage` / `CanvasImageBrush` in the same batch when possible |
| LiveSurface | `MediaPlayer` → `CompositionSurfaceBrush` or live-input renderer; geometric clip from object path; first-frame gate |
| DynamicGlyphs | Win2D text surface sized to object bounds; rebuild layout only when string, format, or box changes |

Effects (shadow, feather, blur): `CanvasCommandList` + `GaussianBlurEffect` as in [Win2D effects](https://learn.microsoft.com/windows/apps/develop/win2d/quick-start). Text layouts: cache and `DrawTextLayout` ([Direct2D performance](https://learn.microsoft.com/windows/win32/direct2d/improving-direct2d-performance)).

### 4.4 ProPresenter import map (normative for IMP)

| ProPresenter | ChurchPresenter |
|---|---|
| `Graphics.Element` uuid, bounds, rotation, opacity, locked, flip, hidden | object id, transform, lock, `editorHidden` if element hidden in editor-only sense; output hidden → `outputVisibility` / `visible` |
| `Path.Shape.Type` | `shapeType` enum (REQ-OBJ-030) |
| `Fill` color / gradient / `Media` image | solid / gradient / image fill |
| `Fill` Media video / live_video / web_content | video / liveInput / web fill (`LiveSurface`) |
| `Fill` `BackgroundEffect` | `backgroundBlur` / `backgroundInvert` |
| `Stroke`, `Shadow`, `Feather` | object stroke / shadow / feather |
| `Text` + `rtf_data` | native text + runs; RTF discarded after map |
| `Text.shadow` / stroke_color | text shadow / glyph outline |
| `ScaleBehavior` | `TextScaleBehavior` |
| `DataLink` timer, clock, slide text, group, copyright local, video countdown, ticker text | native bindings (REQ-OBJ-026) |
| `DataLink` vendor-specific | skip `SkippedDataLink` |
| `DataLink` RSS/file feed | skip `SkippedNetworkFeed` unless a later spec adds constrained local-file ticker |
| `VisibilityLink` | native visibility conditions (REQ-OBJ-027) |
| `Build` in/out | `buildSteps` |
| Theme media action vs theme slide media | AUTH-033 / REQ-OBJ-042 |
| Media cue dropped on slide in Show | Media-layer action, not in-slide object |

Unmapped effect `render_id` values: opaque `extensionData` + report `UnsupportedEffect`.

## 5. Acceptance Criteria

- **AC-OBJ-001**: Given a 1920×1080 lyric text object on a 3840×2160 audience screen, When composed, Then glyphs raster at 3840×2160 destination pixels via the compiler+fitter (or equivalent Win2D DPI mapping), not a stretched 1080p slide bitmap and not an 8K intermediate (REQ-OBJ-056, AC-RND-001).
- **AC-OBJ-002**: Given a rectangle with a looping video fill, When taken live, Then the video plays inside the path clip; thumbnails MAY show a first-frame still; program output is not that still (REQ-OBJ-044).
- **AC-OBJ-003**: Given object drop shadow and text drop shadow both enabled, When rasterized, Then two shadows appear (object behind shape, text behind glyphs) (REQ-OBJ-014, REQ-OBJ-022).
- **AC-OBJ-004**: Given `editorHidden` true and `outputVisibility` allow, When Editor opens, Then the object is ghosted; When taken live, Then it appears on output (AUTH-016).
- **AC-OBJ-005**: Given a timer data link, When saved, Then `.cpres` stores the binding; When rendered, Then glyphs follow the provider (REQ-OBJ-026, AC-RND-004).
- **AC-OBJ-006**: Given in-slide video and a Media-layer action on the same slide, When taken live, Then both run on independent players (REQ-OBJ-040, REQ-OBJ-041, AC-005 authoring).
- **AC-OBJ-007**: Given only static objects, When the host paints, Then a single-surface optimization MAY be used; Given one video fill, When the host paints, Then REQ-OBJ-052 layered composition is used and static batches are cached (REQ-OBJ-051–053).
- **AC-OBJ-008**: Given a dynamic clock on a live slide, When the clock ticks, Then only the dynamic glyph surface updates; static batch textures and Media-layer players are unchanged (REQ-OBJ-054).
- **AC-OBJ-009**: Given unchanged scene stamp and surface size, When preview refreshes, Then no new `CompositionDrawingSurface` is allocated (REQ-OBJ-055).
- **AC-OBJ-010**: Given missing `mediaId` on an image fill, When compiled and shown, Then a placeholder is visible and `SceneDependency.IsResolved` is false (REQ-OBJ-062).
- **AC-OBJ-011**: Given Application paint/scene types, When the project compiles, Then they do not reference `Microsoft.UI.*` (CON-OBJ-001, AC-RND-012).
- **AC-OBJ-012**: Given a ProPresenter element with gradient fill, media fill, dual shadows, and a timer data link, When imported, Then native objects have those mapped fields and no `.pro` write occurs (REQ-OBJ §4.4, IMP-001).
- **AC-OBJ-013**: Given a text object with two newline-separated lines and `lineHeight` 1.2, When a thumbnail is fitted below slide native size, Then both lines remain distinct and `LineHeight` is still 1.2 (REQ-OBJ-024, AC-RND-029).
- **AC-OBJ-014**: Given a shape stroke with `kind` `linearGradient` and two stops, When compiled, Then `SceneStroke.Kind` is `LinearGradient` and `Gradient.Stops` round-trip in document order; When rasterized, Then the stroke paints with that gradient along the object path using the same object-bounds Win2D renderer as fills, not a solid fallback (REQ-OBJ-013). Given stroke `kind` `diamondGradient` with two stops, When compiled, Then `Kind` is `DiamondGradient`. Given a stop with `opacity` 0.36, When compiled, Then `SceneGradientStop.Opacity` is 0.36 and the raster sampler multiplies fill/stroke opacity by that stop opacity (REQ-OBJ-010, REQ-OBJ-013). Given stroke `kind` `image`, When compiled, Then `Kind` is `Solid`. Given a gradient kind with no stops, When rasterized, Then the stroke paints `color` as solid.
- **AC-OBJ-015**: Given a shape stroke with `join` `miter`, `miterAngle` 28.96, and `widthProfile` `wedge` with `widthProfileReversed` true, When compiled, Then `SceneStroke` carries those fields; When rasterized, Then corners use a miter join with miter-limit 4 and the stroke tapers along the reversed wedge profile (REQ-OBJ-013). Given a dashed style and a non-uniform width profile, When rasterized, Then the dash pattern paints at uniform width. Given a stroke with no `join` or `widthProfile`, When compiled, Then join is `round` and width profile is `uniform`.
- **AC-OBJ-016**: Given a shape whose `effects[]` lists a glass effect, a drop shadow (`offsetX` 0, `offsetY` 4, `blur` 4, `spread` 2), and a progressive layer blur, When compiled, Then `SceneLayerEffect` keeps that top-to-bottom order and those values; When `effects[]` is empty and `shadows[]` has angle 0 and offset 10, When compiled, Then one drop-shadow effect has `offsetX` 10 and `offsetY` 0 (REQ-OBJ-014). Given eight drop shadows already on the layer, When another drop shadow is added, Then the stack stays at eight.

## 6. Test Automation Strategy

- **Test levels**: Unit — fill kind classification, paint-class assignment, fitter+batch splits, data-link persistence, visibility-link acyclicity, import map tables. Integration — compiler emits strokes/shadows/feather (not dropped). Host tests with fake `IHostAdapter` for LiveSurface vs static batch. Benchmarks — 100-object static slide compile+raster; retake with cached batches.
- **Frameworks**: xUnit, FluentAssertions, Moq. No MSTest.
- **Test data**: Fixture slides: lyric text only; shape+gradient; video fill; timer binding; theme+slide text binding; group with two children.
- **CI**: App tests on every PR. GPU optional.
- **WinUI E2E**: Packaged app via `scripts/windows/` + winapp CLI: in-slide video not frozen still; clock ticks on output; editorHidden vs output. Never F5 / `dotnet run` on the WinUI project.
- **Coverage**: REQ-OBJ-001–064 mapped; REQ-RND extensions in rendering spec; schema fields in Core round-trip.

## 7. Rationale & Context

ProPresenter treats a slide object as one `Graphics.Element`: a path that can be filled with color, gradient, or media (including video, live input, and web), stroked, shadowed, and feathered, with optional text that has its **own** fill, stroke, and shadow. Operators routinely put worship lyrics in a text box, a lower-third rectangle with a video fill, and a clock bound to a timer on the same slide. ChurchPresenter clones that operator model.

The output engine already forbids a second semantic `MediaPlayer` and forbids stretching a presentation-sized bitmap onto a 4K slot. In-slide video that is flattened to a first-frame still violates both the clone bar and those engine rules. Classifying paint at compile time lets the Slide slot stay one logical layer in the output stack while internally compositing cached vectors and live surfaces.

Typed document kinds (`text`, `shape`, `media`, …) stay because inspectors and insert tools are kind-oriented. The paint stack is shared so a text box can still have a shape fill and a media fill like ProPresenter.

Caching destination-pixel static batches and reusing drawing surfaces is what makes Sunday-scale decks (dozens of objects at 4K IMAG) hold the 50 ms warm take-live budget. Full-frame 2× of 4K (8K intermediates) is too heavy for that budget and is not how design-tool last-mile raster works. Dynamic glyphs must not invalidate those caches.

Unsupported data links are skipped so native documents remain fully capable offline.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: Windows graphics (Win2D, Composition) for raster, effects, clips.
- **EXT-002**: Windows Media Playback for in-slide `LiveSurface` video.
- **EXT-003**: Capture / live-input APIs already used by the Live Video output layer, reused for in-slide live fills.

### Third-Party Services

- None.

### Infrastructure Dependencies

- **INF-001**: Shared `GpuDeviceContext` for editor, thumbnails, and live Slide-slot batches.
- **INF-002**: Size-limited texture cache keyed as REQ-OBJ-053.

### Data Dependencies

- **DAT-001**: `.cpres` layer JSON ([spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)).
- **DAT-002**: Runtime providers for data links (timers, clocks, transport, capture status).

### Technology Platform Dependencies

- **PLT-001**: WinUI 3 + Windows App SDK + .NET 10 + Win2D.
- **PLT-002**: `ProgramRenderService` / `LayerStackHost` host; compiler in `ChurchPresenter.Application`.

### Compliance Dependencies

- **COM-001**: Copyright data links display local fields only; no reporting integration.

## 9. Examples & Edge Cases

```text
// Lyric box (static) + lower-third video fill (live) + clock (dynamic)
Nodes:
  n1 Shape  PaintClass=StaticVector   fill solid #00000099  z=0
  n2 Shape  PaintClass=LiveSurface    fill video mediaId=bg-loop clip=roundedRect z=1
  n3 Text   PaintClass=StaticVector   "How Great Thou Art" z=2
  n4 Text   PaintClass=DynamicGlyphs  Binding=timer:countdown-1 z=3

Slide slot: batch(n1,n3) cached texture + live n2 clipped + glyph surface n4
Media output layer: independent (may be empty)
```

**Edge cases.**

- Video fill + object shadow: shadow uses alpha of the path (or last frame) so the shadow does not wait on first-frame gate indefinitely; gate still hides the live pixels.
- Group rotated 15° containing a live fill: clip path in parent transform; fitter still once at root.
- `objectRef` cycle: disable link, warning, solid fallback.
- Look variant restyles fonts: new variant scene and new static-batch cache; same live player if media id unchanged.
- Web fill interactive true: interaction only in Editor if ever; audience web is non-interactive constrained view (SEC-RND-001).
- Soft loop / in-out on in-slide video: same `MediaPlaybackList` rules as Media layer (REQ-RND-012) on the Slide-slot player.

## 10. Validation Criteria

1. Schema layer types and fill/stroke/effect fields round-trip (cpres REQ-014+).
2. Compiler tests: shadows, strokes, feather, blend enum, dynamic-text kind, paint class for each fill kind.
3. No `Microsoft.UI.*` in Application rendering types.
4. Host tests: surface reuse; live fill not still; clock tick isolation.
5. Import tests: mapped `Graphics.Element` subset; skipped unsupported data links.
6. Benchmarks: static 100-object slide; no per-frame surface alloc.
7. WinUI E2E via packaged scripts + winapp CLI.

## 11. Related Specifications / Further Reading

- [Rendering](spec-architecture-rendering.md)
- [Output](spec-architecture-output.md)
- [Authoring](spec-design-authoring.md)
- [Editor](spec-architecture-editor.md)
- [Editor selection](spec-architecture-editor-selection.md)
- [Native presentation](spec-schema-cpres-v1.md)
- [Domain models](spec-schema-domain-models.md)
- [Import](spec-design-import.md)
- [Verification](spec-process-verification.md)
- Renewed Vision, *Using the Presentation Editor in ProPresenter 7* (fill kinds, dual shadows, feather, text scale, text linking)
- Renewed Vision, *Guide to Using Themes in ProPresenter* (theme media action vs slide-layer media)
- ProPresenter 7 `Graphics.Element` / `Slide.Element` (reverse-engineered proto; import evidence only)
