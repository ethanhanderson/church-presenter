---
title: Editor Selection Outlines and Layer Transform System
version: 1.18
date_created: 2026-09-15
last_updated: 2026-10-11
owner: ChurchPresenter
tags:
  - architecture
  - editor
  - selection
  - transform
  - geometry
---

# Introduction

This specification defines the **Figma/Sketch-class** editor selection chrome and **Application-owned** layer transform mathematics for ChurchPresenter. The WinUI host paints adorners (`EditorSelectionAdorner`); `ChurchPresenter.Application` computes oriented bounds, handle positions, hit tests, resize/rotate/move deltas, and multi-select union transforms without referencing `Microsoft.UI.*`. Evidence from Figma Help, the Figma Plugin API, and Sketch documentation informed operator expectations; ChurchPresenter locked decisions in this folder win.

## 1. Purpose & Scope

**Audience:** coding agents implementing canvas selection outlines, transform handles, marquee selection, pointer gesture routing, `IEditorCanvasGeometryService` extensions, and `EditorSelectionAdorner`.

**In scope:**

- Single-select **oriented selection box (OBB)** and multi-select chrome (per-object OBB outlines + union AABB handles).
- Pointer-down preview, pointer-up commit, Escape cancel-restore (**transform session**).
- Hit testing (OBB body, handle zones, rotation proximity zones, marquee intersection).
- Resize, move, rotate, nudge, keyboard resize, flip (inspector + optional accelerators).
- Windows modifier table (Shift axis lock, Ctrl snap disable, Ctrl+drag duplicate, Alt rotate / Alt+edge resize-from-center).
- Line-shape endpoint handles; locked and `editorHidden` interaction rules.
- Coordinate mapping: presentation pixels (document) ↔ artboard-local screen DIPs (`presentation × zoom`).
- Interactive resize preview that **re-tessellates** vector geometry at the live local size (no stretched overlay bitmap), with the selection outline, handles, and dimension badge staying visible and tracking that live container.
- Interactive overlay re-raster when a layer’s axis-aligned bounds are not fully inside the last-mile artboard/tile clip, so content that re-enters the artboard is painted.
- Dimension badge on the most readable OBB edge (closest to horizontal), rotated with the layer and centered on that edge’s perpendicular bisector.

**Out of scope:**

- Figma auto-layout, frame constraints, components, matching layers across frames (**CON-SEL-001**).
- Sketch Scale tool (K), transform/skew, custom rotation-origin crosshair, flatten-to-zero-rotation, inspector W/H distance suffixes (l/r/t/b) (**CON-SEL-002**).
- Negative-size flip-on-drag (**CON-SEL-003**).
- Global pixel-fitting mode (grid snap already exists via editor geometry) (**CON-SEL-004**).
- Hold-to-hide chrome (**CON-SEL-005**).
- Live output selection rings ([spec-design-authoring.md](spec-design-authoring.md) AUTH-060) — distinct from editor canvas selection.
- Scene compiler paint ([spec-architecture-slide-objects.md](spec-architecture-slide-objects.md)).

**Assumptions:** Editor workspace per [spec-architecture-editor.md](spec-architecture-editor.md); transform fields per REQ-OBJ-017; adorners never serialize (AUTH-020, REQ-EDT-007); zoom/pan do not mutate transforms (REQ-EDT-006).

## 2. Definitions

| Term | Definition |
|---|---|
| **Selection outline** | Host-only accent stroke drawn around selected object(s). Never serialized. |
| **Oriented selection box (OBB)** | Rectangle aligned to an object's local width/height axes after rotation about the object center. Corners are the rotated local rectangle corners — not the axis-aligned bounding box (AABB) of those corners. |
| **Axis-aligned bounding box (AABB)** | `GetLayerBounds` envelope in presentation space. Used for union multi-select metrics, ruler bands, snap peer envelopes, and broad-phase hit tests — **not** for handle layout on rotated objects. |
| **Local box** | Unrotated width × height rectangle with top-left at Inspector **X, Y** (REQ-OBJ-017). Rotation is a separate field; positive degrees = clockwise. |
| **Transform session** | In-progress pointer gesture (move, resize, rotate) from pointer-down through pointer-up or Escape. May write live `LayerTransformModel` values during drag if a start snapshot enables cancel-restore. |
| **Resize handle** | One of four screen-constant white-filled, accent-stroked squares on OBB **corners** (single or multi union). Corners resize both local axes. Edge midpoints have **no** square handles. |
| **Outline side** | The selection-outline edge between two corners. Dragging a side resizes one local axis (no midpoint handle). |
| **Rotation zone** | Pointer in corner **proximity** outside the corner resize handle (typically ~24–32 DIP). No dedicated rotation circle. On the handle itself, corners resize. Click without drag passes through to select behind (stacked slides). |
| **Dimension badge** | Host label showing local W×H (single) or union AABB W×H (multi). Sits outside the OBB (or union) edge whose readable orientation is closest to horizontal (glyphs stay in (−90°, 90°]); among equally readable edges, the one whose midpoint is closer to the bottom of the artboard. Centered on that edge’s perpendicular bisector through the object center. |
| **Hover highlight** | Host-only accent stroke shown while the pointer is over an object (canvas or Object List). Not a second selection; no handles. Non-text objects use a **thicker** OBB stroke on the same corners as the selection outline (no gap). Text objects use per-line **baseline underlines** inside the text box. |
| **Artboard-local DIPs** | Screen coordinates relative to the fitted artboard origin: `presentation × zoom` (REQ-EDT-021). Stroke and handle size stay screen-constant. |
| **EditorSelectionAdorner** | WinUI control that consumes Application-computed handle points and draws chrome; it does not invent geometry. |

## 3. Requirements, Constraints & Guidelines

### Chrome vs document

- **REQ-SEL-001**: Selection outlines, corner handles, dimension badge, hover highlights, and marquee rubber band SHALL be host-only adorners. They MUST NOT serialize into `.cpres`, audience frames, or thumbnails (AUTH-020, REQ-EDT-007). The host SHALL NOT draw a dedicated rotation-handle circle.
- **REQ-SEL-002**: On pointer-down for move/resize/rotate, the host SHALL start a transform session with a snapshot of affected `LayerTransformModel` values. During drag, preview MAY update in-memory transform values IF pointer-up commits via document services and Escape restores the start snapshot (REQ-EDT-009).
- **REQ-SEL-003**: On pointer-up after a transform session, the host SHALL commit through document services (validate, `MarkDirty`, autosave rules). The adorner geometry is never authoritative persisted state.
- **REQ-SEL-004**: Zoom and pan SHALL NOT mutate object transforms (REQ-EDT-006). They only change viewport mapping used by `MapPresentationObbToArtboardLocal`.
- **REQ-SEL-005**: Application geometry services MUST NOT reference `Microsoft.UI.*` (CON-EDT-001). All OBB math lives in `ChurchPresenter.Application`.
- **REQ-SEL-006**: Document coordinates SHALL be presentation pixels. Chrome coordinates SHALL be artboard-local screen DIPs (`presentation × zoom`). Stroke thickness and handle size SHALL remain screen-constant across zoom levels (REQ-EDT-021).

### Geometry model

- **REQ-SEL-010**: Persisted transform fields SHALL be `x`, `y`, `width`, `height`, `rotationDegrees`, `flipX`, `flipY`, `lockAspectRatio` per REQ-OBJ-017. Width and height are **unrotated local** size. Rotation is stored separately. Positive `rotationDegrees` = clockwise. Canvas move/resize/nudge and inspector X/Y/W/H SHALL persist **whole presentation pixels** (REQ-SEL-046).
- **REQ-SEL-011**: Single-select outline SHALL be the **OBB** of the local rectangle after rotation about the object center (center of local W×H). It SHALL NOT be the AABB of rotated corners.
- **REQ-SEL-012**: Resize handle positions SHALL sit on the four rotated **corners** of the OBB (or union AABB corners for multi-select). Edge midpoints SHALL NOT receive square handles.
- **REQ-SEL-013**: Resize deltas SHALL be mapped through **inverse rotation** into local axes, then applied to local W/H and position so `rotationDegrees` stays constant unless the operator is rotating. The implementation MUST NOT resize by mutating AABB width/height when rotation ≠ 0.
- **REQ-SEL-014**: Canvas rotate pivot SHALL be the object center (center of local W×H), not the AABB center.
- **REQ-SEL-015**: Inspector X/Y SHALL remain the unrotated top-left of the local box (Figma rule) regardless of rotation.
- **REQ-SEL-016**: Minimum local width and height SHALL clamp to a positive epsilon of **8 presentation pixels** unless a stricter domain minimum already exists. Dragging past the opposite edge SHALL clamp — **no flip**; width and height signs stay positive.
- **REQ-SEL-017**: `GetLayerBounds` AABB SHALL remain valid for: multi-select union, ruler highlight bands, snap peer envelopes, and output intersection tests. AABB MUST NOT be used for handle layout or oriented body hit-test on rotated objects.
- **REQ-SEL-018**: Body hit-test SHALL use OBB (oriented rectangle). AABB MAY be used only as a broad-phase reject before OBB test.
- **REQ-SEL-019**: Marquee selection SHALL use intersection with each candidate object's OBB (touch-inclusive). Shift+marquee SHALL add to the current selection. Full containment (Sketch Option-marquee) is not required in v1.
- **REQ-SEL-020**: Objects MAY sit outside the artboard (AUTH-018). Move and nudge SHALL NOT clamp to slide bounds.
- **REQ-SEL-021**: Groups: first canvas click selects the group; Ctrl+click deep-selects a child. Group bounds for chrome = union of child OBBs (presentation space), with group-level selection rules matching document group node semantics (REQ-OBJ-032).

### Selection chrome appearance and behavior

- **REQ-SEL-030**: Single-select chrome SHALL use Windows accent color for the outline stroke; **four** corner resize handles (white fill, accent stroke); dimension badge per REQ-SEL-045. There SHALL be no midpoint handles and no rotation-handle circle.
- **REQ-SEL-031**: Multi-select chrome SHALL draw (1) per-object rotated OBB outlines **without** per-object handles, and (2) one axis-aligned **union** box with move affordance, four corner handles, and dimension badge showing union AABB W×H. No midpoint handles and no rotation-handle circle.
- **REQ-SEL-032**: Bulk resize on the union box SHALL scale each object's position and local size relative to the union origin (union-scale transform).
- **REQ-SEL-033**: Bulk rotate on the union box SHALL rotate each object around the union center, updating each object's `x`, `y`, and `rotationDegrees`.
- **REQ-SEL-034**: Hover on canvas or Object List SHALL show a non-handle highlight on the hovered object. Hover highlight is not a second selection and SHALL not show handles. For **non-text** objects the hover stroke SHALL follow the object's OBB with **no gap** (the same four corners as the selection outline) and SHALL be **visually thicker** than the selection stroke: **3 DIP** hover vs **1 DIP** selection, screen-constant and independent of zoom. For **text** objects (`TextLayer`) the hover highlight SHALL be a simple underline at each laid-out line's **baseline**, spanning **only the glyphs on that line** (not the full text-box width). Empty or whitespace-only lines SHALL not receive an underline. Underlines SHALL use the same text layout as scene paint (wrapping, alignment, scale-to-fit, padding, vertical trim) and SHALL map through the object's rotation and flip. Standard leading places each underline on the baseline of the untrimmed line stack. Cap-height trim places each underline on the painted baseline of the trimmed block, using the same vertical shift as scene paint, for top, middle, and bottom alignment.
- **REQ-SEL-041**: Hover chrome SHALL stay visible while the pointer remains over a hoverable object, including through a **click without drag** (press and release below the click-drag threshold). Pointer capture and PointerExited caused by a click SHALL NOT clear hover. Hover chrome SHALL be hidden after a transform **drag** actually begins (canvas move/resize/rotate past the click-drag threshold, or inspector geometry scrub) and while an inspector color flyout or Stroke settings flyout is open. After commit, Escape restore, or flyout close, if the pointer is still over a hoverable object, hover SHALL remap from live geometry immediately — it MUST NOT stay hidden until the next pointer-move sample, and MUST NOT remain at the pointer-down OBB.
- **REQ-SEL-042**: Canvas drag, inspector geometry scrub, inspector color-flyout ColorPicker interaction, and Stroke settings interaction SHALL keep **layer visuals** in sync with live `LayerTransformModel` and paint at display-frame rate. The Inspector control that is driving the session (NumberBox displayed digits, color-field preview swatch) SHALL show the live value on that same vsync — including **paint-only** samples that do not change the transform snapshot (fill/stroke/shadow opacity, stroke width, shadow blur, feather radius, typography numerics). A paint-only fill-opacity scrub SHALL NOT wait for a geometry delta before updating the opacity field. Selection chrome (outline, handles, dimension badge, and hover) SHALL be **hidden** during a canvas **move** or **rotate**, an inspector geometry scrub, an inspector color-flyout ColorPicker interaction, a Stroke settings interaction, and a type-settings flyout interaction, and SHALL return when that session ends (pointer-up, Escape restore, or flyout close). A canvas **resize** — corner handle, outline side, or line endpoint — SHALL keep the selection outline, resize handles, and dimension badge **visible** and tracking the live local box for the whole drag so the operator can see the container size; hover SHALL stay hidden for that drag (REQ-SEL-041). The host MUST coalesce overlay re-raster and adorner rebuilds to at most one layout pass per vsync and MUST NOT rebuild the adorner visual tree, clone the slide, or replace inspector paint rows once per property-change notification or ColorChanged sample. ColorPicker `ColorChanged` during an open flyout SHALL write live paint onto the layer model without TwoWay `ColorText`/`PaintOpacity` DP writeback per sample. Inspector hex and opacity fields MAY sync on flyout close when the ColorPicker owns the gesture; a **NumberBox opacity/weight/radius scrub** SHALL update its displayed digits live (REQ-EDT-026). The Fill, Stroke, Effects/shadow, text, and slide color-field preview swatches SHALL follow that live paint at display-frame rate by mutating the preview brush in place (no ColorText/PaintOpacity DP writeback, no per-sample Win2D raster for solid/linear/radial; angular/diamond MAY coalesce one raster per vsync). Overlay re-raster after a paint-only sample SHALL leave the interactive overlay transform identity and MUST NOT follow with an extra affine overlay update on the same frame.
- **REQ-SEL-043**: Changing local **width or height**, **layer opacity**, **corner radii** (uniform or per-corner), **fill/stroke opacity**, **stroke width**, **stroke style / join / miter angle / width profile**, or **fill/stroke/shadow/text/outline color** during a transform session, inspector geometry scrub, open inspector color flyout, or open Stroke settings flyout SHALL preview by **re-rasterizing** the compositor overlay band from a live-compiled `SlideScene` at the live geometry and paint values. When `fills[]` or `strokes[]` has multiple entries, inspector scrubs, color-flyout edits, and Stroke settings edits of fill/stroke color, fill opacity, stroke opacity, stroke width, or stroke options SHALL preview the entry at the scrubbed array index ([AUTH-083](spec-design-authoring.md)). Opening Stroke settings SHALL start that preview session so in-panel mutations MUST NOT clone the slide or rebuild `StrokeRows` (that would dismiss the flyout). Opening the type-settings flyout (Basics, Details, Variable, and Underline) SHALL start that same session so those edits MUST NOT clone the slide per sample. Shape, text, and vector nodes (`StaticVector` / `DynamicGlyphs`) SHALL be re-tessellated: stroke width, dash, and corner radii stay in document units; primitive paths (ellipse, rounded rect, star, polygon, arrow, line) rebuild for the live W×H. The host MUST NOT apply a non-uniform overlay `TransformMatrix` scale to a frozen raster of those nodes — that stretches strokes and vertices. Overlay re-raster SHALL also run when a pose change (X, Y, or rotation) happens while the layer’s axis-aligned bounds are **not fully inside** the last-mile clip — the document slide artboard intersected with the visible editor tile — at session start **or** at the live pose. A frozen overlay only contains pixels drawn inside that clip; translating it cannot reveal the portion that was off-artboard (or off-tile) at raster time. After a commit that left a layer clipped, the next session SHALL re-draw the overlay as the layer re-enters so the previously clipped content appears smoothly inside the artboard view. Move-only and rotation-only with unchanged W×H MAY keep a translation/rotation matrix on the overlay **only while** both the start and live AABBs stay fully inside that clip. Overlay re-raster SHALL run on the vsync preview pump (REQ-SEL-042), MUST NOT re-raster stationary below/above bands, and MUST NOT wait for pointer-up. Toggling fill, stroke, or shadow visibility, or text outline, text shadow, object feather, or line-fill mask, SHALL re-raster that layer from the live document on that change. Only `enabled` changes; the paint entry stays. During a live layer-property session that re-raster is the overlay on the vsync pump and SHALL NOT clone the slide. See [REQ-RND-039](spec-architecture-rendering.md).
- **REQ-SEL-035**: Locked layers SHALL NOT be selectable by canvas click or marquee. They MAY be selected from the Object List; once selected from the list, transform handles SHALL be disabled until unlocked.
- **REQ-SEL-036**: `editorHidden` objects SHALL NOT be canvas-hit-testable and SHALL NOT appear in marquee results.
- **REQ-SEL-037**: Line shapes (`shapeType == line`) SHALL show two endpoint handles — not a four- or eight-handle rectangle. Rotate uses the same corner-proximity zone as other objects (the line OBB corners). Endpoint drags mutate line geometry per shape path rules in Application services.
- **REQ-SEL-038**: Rotation SHALL be available by placing the pointer in a **corner proximity zone** outside the corner resize handle (AUTH-066). Alt SHALL NOT be required to enter rotate. On the corner handle itself, drag SHALL resize both local axes. There SHALL be no dedicated rotation-handle circle.
- **REQ-SEL-044**: Dragging a **side** of the selection outline SHALL resize the corresponding local axis (`Top` / `Right` / `Bottom` / `Left`). The host SHALL hit-test a screen-constant corridor along each OBB (or union AABB) edge, excluding the corner-handle radius so sides do not steal corners. Interior of the outline SHALL still move (REQ-SEL-050).
- **REQ-SEL-045**: The dimension badge SHALL sit **outside** the selection OBB (union AABB for multi-select) on the **most readable** of the four outline edges — the edge whose long axis is closest to horizontal after flipping 180° so glyphs stay upright (effective rotation in (−90°, 90°]). It MUST NOT be limited to the local top and bottom (width-parallel) edges: when rotation brings a local left or right edge closer to horizontal, the badge SHALL move to that side. Among edges with equal readability, pick the midpoint closer to the **bottom of the artboard** (larger artboard-local Y). The badge **center** SHALL lie on the outward perpendicular through that edge’s midpoint (the layer’s middle axis for that edge) — the host MUST NOT use a hardcoded half-width offset on the AABB. Gap from the outline is screen-constant (half badge height plus a few DIP).
- **REQ-SEL-046**: Canvas interaction (move, resize, nudge, align, distribute, tidy) SHALL write layer `x`, `y`, `width`, and `height` as **whole presentation pixels** (nearest, ties away from zero). Inspector X/Y/W/H SHALL round typed or scrubbed decimals to the same whole pixels. Rotation remains a degree quantity (two decimal places per REQ-EDT-023), not a pixel field. Grid/object snap MAY run first; the final committed X/Y/W/H SHALL still be integers.
- **REQ-SEL-039**: Click in a rotation zone without sufficient drag SHALL pass through to select the object behind (stacked slides / overlapping objects).
- **REQ-SEL-040**: Space+drag SHALL pan the pasteboard (GUD-EDT-002). Space SHALL NOT hide selection chrome (Show uses Space for take-live).

### Modifiers (Windows)

| Action | Gesture | Requirement |
|---|---|---|
| Move | Drag object body or interior of selection outline | **REQ-SEL-050** |
| Move axis lock | Shift while moving (dominant axis) | **REQ-SEL-051** |
| Move/resize without snap | Ctrl held | **REQ-SEL-052** |
| Duplicate while drag | Ctrl+drag (AUTH-066) — **not** Alt+drag | **REQ-SEL-053** |
| Duplicate in place | Ctrl+D when canvas or Object List focused | **REQ-SEL-054** |
| Resize | Outline **side** = one local axis; corner handle = both | **REQ-SEL-055** |
| Aspect lock | Shift while resizing OR persistent `lockAspectRatio`; Ctrl during resize temporarily ignores persistent lock | **REQ-SEL-056** |
| Resize from center | Alt while resizing an outline **side** (not corner rotate zone) | **REQ-SEL-057** |
| Rotate | Pointer near a corner, outside the handle | **REQ-SEL-058** |
| Rotate 15° snap | Shift while rotating | **REQ-SEL-059** |
| Nudge | Arrow 1 px; Shift+arrow 10 px; no artboard clamp | **REQ-SEL-060** |
| Keyboard resize | Ctrl+arrow 1 px local; Ctrl+Shift+arrow 10 px | **REQ-SEL-061** |
| Flip | Inspector; Shift+H / Shift+V when accelerators do not conflict with existing commands — otherwise inspector-only with documented conflict | **REQ-SEL-062** |
| Escape | Active transform session → cancel and restore snapshot; canvas text edit → end edit and keep selection; else clear canvas selection (not live output) | **REQ-SEL-063** |
| Align / distribute / tidy | Existing geometry service; locked layers excluded from canvas transforms but alignable only when unlocked | **REQ-SEL-064** |

- **REQ-SEL-050**: Dragging the object body or the interior of the selection outline (not on a handle) SHALL move selected objects in presentation space.
- **REQ-SEL-051**: Shift during move SHALL constrain motion to the dominant axis (horizontal or vertical) from the gesture start.
- **REQ-SEL-052**: Ctrl held during move or resize SHALL disable snap (grid, objects, guides) for that gesture.
- **REQ-SEL-053**: Ctrl+drag SHALL duplicate selected object(s) and drag the duplicate(s). Alt+drag SHALL NOT duplicate.
- **REQ-SEL-054**: Ctrl+D SHALL duplicate selected objects in place when canvas or Object List has focus (not when Slide Navigator owns focus for slide duplicate semantics).
- **REQ-SEL-055**: Outline **sides** SHALL resize one local axis; corner handles SHALL resize both local axes (mapped through inverse rotation per REQ-SEL-013).
- **REQ-SEL-056**: Shift during resize OR `lockAspectRatio == true` SHALL maintain aspect ratio. Ctrl during resize SHALL temporarily ignore persistent `lockAspectRatio` for that gesture.
- **REQ-SEL-057**: Alt during **outline-side** resize SHALL resize from the object center (symmetric local delta). Alt SHALL NOT be required to rotate; corner proximity outside the handle is rotate (REQ-SEL-038).
- **REQ-SEL-058**: Corner-proximity drag SHALL update `rotationDegrees` about object center (single) or union center (multi). The host MUST NOT draw or hit-test a rotation-handle circle.
- **REQ-SEL-059**: Shift during rotate SHALL snap to 15° increments from gesture start or from 0° baseline per Application policy (documented in `ApplyRotation`).
- **REQ-SEL-060**: Arrow keys SHALL nudge 1 presentation px; Shift+arrow 10 px. Nudge SHALL NOT clamp to artboard bounds.
- **REQ-SEL-061**: Ctrl+arrow SHALL keyboard-resize 1 presentation px on local axes; Ctrl+Shift+arrow 10 px.
- **REQ-SEL-062**: Flip horizontal/vertical SHALL be available in Inspector. Shift+H / Shift+V MAY be wired when they do not steal existing Editor commands; if conflict exists, inspector-only is acceptable with the conflict noted in host shortcut tables.
- **REQ-SEL-063**: Escape during an active transform session SHALL cancel and restore the pointer-down snapshot. Escape during canvas text edit SHALL end that edit and keep the layer selected (AUTH-085, REQ-EDT-027). Escape with no active session and no text edit SHALL clear canvas selection only — not live output (AUTH-066).
- **REQ-SEL-065**: During canvas text edit, selection handles and the dimension badge SHALL be hidden. The selection outline SHALL stay so the text box remains visible. A double-click that enters text edit SHALL NOT move the layer.
- **REQ-SEL-064**: Align, distribute, and tidy-up SHALL use existing `IEditorCanvasGeometryService` methods. Locked objects SHALL be skipped for canvas-driven transforms initiated by handles but MAY participate when explicitly included via inspector align commands if unlocked.
- **REQ-SEL-066**: Pointer-down on a selectable layer body SHALL select that layer before the press returns. Shift adds it to the selection; otherwise the selection becomes that layer. The same press SHALL arm a move. Selection chrome SHALL update before that press returns. The press SHALL NOT compile the slide and SHALL NOT rasterize the canvas. A release below the click-drag threshold SHALL keep that selection and SHALL NOT commit a transform. A drag past the threshold SHALL preview through the interactive overlay (REQ-SEL-042, REQ-SEL-043). Pointer-down on empty canvas SHALL still start a marquee. Before that overlay’s first frame, the editor scene SHALL already contain a node for each selected layer id. A text node SHALL carry the string resolved from its text block (or layer content). That compile SHALL run only when a drag is about to show the overlay, SHALL NOT rasterize the full canvas, and SHALL NOT wait on a media preload. While the opening editor render has not yet stored its scene, a selection press SHALL NOT start another compile. For `RenderIntent.Editor`, a slide text layer SHALL be that node even when a linked theme would otherwise paint a separate theme text layer for the same text block; audience, stage, thumbnail, and preview compiles keep the theme text layer and omit the duplicate slide text layer.

### Constraints (v1 omissions)

- **CON-SEL-001**: Auto-layout, frame constraints, Figma components, and matching layers across frames are out of scope.
- **CON-SEL-002**: Sketch Scale tool (K), skew/transform panel, custom rotation-origin crosshair, flatten-to-zero-rotation, and inspector W/H edge distance suffixes are out of scope.
- **CON-SEL-003**: Negative width/height via flip-on-drag past the opposite edge is prohibited; use clamp (REQ-SEL-016).
- **CON-SEL-004**: Global pixel-fitting / subpixel snapping mode is out of scope; `SnapToGrid` remains available.
- **CON-SEL-005**: Hold-to-hide selection chrome is out of scope.

### Guidelines and patterns

- **GUD-SEL-001**: Prefer one transform session per pointer capture; do not interleave commit paths for the same gesture.
- **GUD-SEL-002**: Draw hover chrome with the accent color at slightly reduced opacity. Distinguish hover from selection by **stroke thickness** (REQ-SEL-034), not by leaving a gap around the object.
- **GUD-SEL-003**: Union multi-select dimension badge uses AABB W×H even though per-object outlines are OBB — operators expect the enclosing box size.
- **PAT-SEL-001**: Pointer route → hit-test (Application) → start transform session → preview updates (optional in-memory) → pointer-up commit OR Escape restore → document service → change bus.
- **PAT-SEL-002**: `EditorSelectionAdorner` binds to `EditorSelectionChromeModel` computed by Application; host code maps points to `Path`/`Rectangle` visuals only.
- **PAT-SEL-003**: Geometry extensions live in `ChurchPresenter.Application/Services/Editor/` beside existing `EditorCanvasGeometryService`.
- **PAT-SEL-004**: Inspector layer-property values use the same session as canvas transforms: `EditorLivePropertySession` (Application) tracks pending geometry/paint/effects/typography kinds; the host vsync pump consumes one frame that updates overlay **and** inspector displayed digits ([REQ-EDT-026](spec-architecture-editor.md)).
- **SEC-SEL-001**: Transform commits SHALL pass through the same document validation as inspector edits; no host bypass that writes `.cpres` bytes directly.

## 4. Interfaces & Data Contracts

### 4.1 Core types (Application)

```csharp
/// <summary>Unrotated local transform persisted on the document object.</summary>
public sealed record LayerTransformModel(
    double X, double Y,
    double Width, double Height,
    double RotationDegrees,
    bool FlipX, bool FlipY,
    bool LockAspectRatio);

/// <summary>Four corners of an oriented box in presentation pixels, order: TL, TR, BR, BL (local axes, rotated).</summary>
public sealed record OrientedBox(
    (double X, double Y) TopLeft,
    (double X, double Y) TopRight,
    (double X, double Y) BottomRight,
    (double X, double Y) BottomLeft)
{
    public (double X, double Y) Center =>
        ((TopLeft.X + BottomRight.X) / 2, (TopLeft.Y + BottomRight.Y) / 2);
}

/// <summary>Screen-constant handle layout in artboard-local DIPs.</summary>
public sealed record EditorHandleLayout
{
    public IReadOnlyList<(double X, double Y)> ResizeHandles { get; init; } = []; // four corners
    public (double X, double Y)? RotationHandle { get; init; } // unused; always null (REQ-SEL-038)
    public IReadOnlyList<(double X, double Y)> LineEndpoints { get; init; } = [];
    public OrientedBox OutlineObb { get; init; }
    public LayerBounds? UnionAabb { get; init; } // multi-select only
    public EditorDimensionBadgePlacement? DimensionBadge { get; init; }
}

public readonly record struct EditorDimensionBadgePlacement(
    (double X, double Y) EdgeMidpoint,
    (double X, double Y) OutwardUnit,
    double RotationDegrees);

/// <summary>One hover underline in artboard-local DIPs (text objects).</summary>
public readonly record struct EditorHoverUnderline(
    (double X, double Y) Start,
    (double X, double Y) End);

public sealed class EditorSelectionChromeModel
{
    public IReadOnlyList<(string ObjectId, OrientedBox Obbox)> PerObjectOutlines { get; init; } = [];
    public EditorHandleLayout? ActiveHandles { get; init; }
    public EditorDimensionBadgePlacement? DimensionBadge { get; init; }
    public bool HandlesDisabled { get; init; } // locked selection
}
```

### 4.2 `IEditorCanvasGeometryService` extensions

Existing methods **retained**: `ViewportToPresentation`, `PresentationToViewport`, `GetLayerBounds` (AABB), `GetUnionBounds`, `MapPresentationBoundsToArtboardLocal` (AABB), `AlignLayers`, `DistributeLayers`, `TidyUpLayers`, `SnapToGrid`, `ComputeRulerHighlights`, `NudgeBounds`, `ComputeRulerTickStep`.

**New or replaced oriented APIs:**

```csharp
public interface IEditorCanvasGeometryService
{
    // ... existing members ...

    /// <summary>Builds OBB corners from local x,y,w,h,rotation about local center.</summary>
    OrientedBox GetOrientedBox(LayerTransformModel transform);

    /// <summary>OBB corners mapped to artboard-local DIPs for adorner drawing.</summary>
    OrientedBox MapPresentationObbToArtboardLocal(
        OrientedBox presentationObb,
        EditorCanvasTransform transform);

    /// <summary>Maps one presentation-space point to artboard-local screen DIPs.</summary>
    (double X, double Y) MapPresentationPointToArtboardLocal(
        double presentationX,
        double presentationY,
        EditorCanvasTransform transform);

    /// <summary>Maps a point in the unrotated local box through flip and rotation about the object center.</summary>
    (double X, double Y) MapLocalPointToPresentation(
        EditorLayerTransform transform,
        double unrotatedX,
        double unrotatedY,
        bool flipX,
        bool flipY);

    /// <summary>Inflates an OBB outward along edge normals (utility; hover chrome does not inflate).</summary>
    OrientedBox InflateOrientedBox(OrientedBox box, double dip);

    /// <summary>Four corner handle positions (and line endpoints) in artboard-local DIPs. RotationHandle is always null.</summary>
    EditorHandleLayout ComputeHandleLayout(
        LayerTransformModel transform,
        EditorCanvasTransform viewport,
        EditorTransformHandleMode mode,
        bool isLineShape);

    /// <summary>Dimension badge on the most readable OBB edge (REQ-SEL-045).</summary>
    EditorDimensionBadgePlacement ComputeDimensionBadgePlacement(OrientedBox artboardObb);

    /// <summary>Oriented body hit-test in presentation space. AABB broad-phase optional.</summary>
    bool HitTestOrientedLayer(
        LayerTransformModel transform,
        double presentationX,
        double presentationY);

    /// <summary>Maps pointer delta through inverse rotation; returns new local transform.</summary>
    LayerTransformModel ApplyOrientedResize(
        LayerTransformModel start,
        EditorTransformHandle handle,
        double deltaPresentationX,
        double deltaPresentationY,
        bool maintainAspect,
        bool fromCenter);

    /// <summary>Rotates about local center (single) or union center (multi overload).</summary>
    LayerTransformModel ApplyRotation(
        LayerTransformModel start,
        double startPointerAngleDegrees,
        double currentPointerAngleDegrees,
        bool snap15);

    /// <summary>Shift axis-lock for move deltas in presentation space.</summary>
    (double DeltaX, double DeltaY) ConstrainAxisMove(
        double deltaX,
        double deltaY,
        bool shiftHeld);

    /// <summary>Scales each layer relative to union origin (multi-select bulk resize).</summary>
    IReadOnlyList<(string LayerId, LayerTransformModel Transform)> ApplyUnionScale(
        IReadOnlyList<(string LayerId, LayerTransformModel Transform)> layers,
        LayerBounds unionAabb,
        EditorTransformHandle handle,
        double scaleX,
        double scaleY,
        bool fromCenter);

    /// <summary>Rotates each layer around union center by deltaDegrees.</summary>
    IReadOnlyList<(string LayerId, LayerTransformModel Transform)> ApplyUnionRotate(
        IReadOnlyList<(string LayerId, LayerTransformModel Transform)> layers,
        LayerBounds unionAabb,
        double deltaDegrees,
        bool snap15);
}

public enum EditorTransformHandleMode
{
    SingleObject,
    MultiUnion,
    LineEndpoints,
    HoverOnly,
    DisabledLocked
}
```

### 4.3 Host adorner contract

```csharp
/// <summary>WinUI control under Controls/Editor/. Consumes EditorSelectionChromeModel only.</summary>
public sealed partial class EditorSelectionAdorner : ContentControl
{
    public void UpdateChrome(EditorSelectionChromeModel model, double strokeDip, double handleSizeDip);
}
```

The adorner SHALL NOT call `ApplyOrientedResize` or mutate transforms; the workspace view model / pointer controller invokes Application services and passes the resulting model.

### 4.4 Transform session snapshot

```csharp
public sealed class EditorTransformSession
{
    public IReadOnlyDictionary<string, LayerTransformModel> StartTransforms { get; init; }
    public EditorTransformHandle ActiveHandle { get; init; }
    public bool IsActive { get; set; }

    public void CancelRestore(IDictionary<string, LayerTransformModel> liveTransforms);
}
```

## 5. Acceptance Criteria

- **AC-SEL-001**: Given a single selected 200×100 object at (80,40) with rotation 0°, When zoom is 50% then 200%, Then the OBB outline matches AC-EDT-018 artboard-local DIPs and stroke stays 1 DIP (REQ-SEL-006, REQ-EDT-021).
- **AC-SEL-002**: Given a 100×50 object at (100,50) with rotation 90°, When the operator drags the local-right **side of the selection outline** outward by 20 presentation px along local +X (keeping the local-left edge fixed), Then `width` becomes 120, `height` remains 50, `rotationDegrees` remains 90, and the unrotated top-left becomes `x=90`, `y=60` because the local center moves along local +X (presentation +Y with the Application rotation matrix). At 0° the same gesture SHALL keep `x,y` at (100,50).
- **AC-SEL-003**: Given rotation 45°, When the operator drags a corner handle without Alt, Then resize deltas map through inverse rotation and `rotationDegrees` is unchanged after commit.
- **AC-SEL-004**: Given an active transform session, When the operator presses Escape, Then transforms restore to pointer-down snapshot and no document commit occurs.
- **AC-SEL-005**: Given an active transform session completed with pointer-up, When commit finishes, Then document service persisted values match preview and autosave rules apply.
- **AC-SEL-006**: Given a locked object, When the operator clicks it on canvas, Then it is not selected; When selected from Object List, Then outline appears with handles disabled.
- **AC-SEL-007**: Given `editorHidden` true, When canvas hit-test or marquee runs, Then the object is ignored.
- **AC-SEL-008**: Given two objects and Shift+marquee partially overlapping one OBB, When pointer-up, Then only the intersected object is added to selection.
- **AC-SEL-009**: Given multi-select of two rotated objects, When bulk union resize commits, Then each object's position and local size scale relative to union origin per REQ-SEL-032.
- **AC-SEL-010**: Given rotate with Shift held, When pointer-up, Then `rotationDegrees` is within 15° of the snapped target.
- **AC-SEL-011**: Given an object at y = -20 (above artboard), When arrow nudge down 5 px, Then y becomes -15 and no clamp to 0 occurs.
- **AC-SEL-012**: Given `shapeType == line`, When selected, Then exactly two endpoint handles render — not four or eight box handles and not a rotation-handle circle (REQ-SEL-037).
- **AC-SEL-013**: Given a click in a corner rotation zone without drag, When the click releases, Then selection passes through to the object below if any (REQ-SEL-039). Alt is not required.
- **AC-SEL-014**: Given Ctrl+drag on a selection, When pointer-up, Then duplicates exist at the new position and originals remain at start position.
- **AC-SEL-015**: Given serialized `.cpres` after edit, When inspected, Then no selection-outline or handle fields exist (REQ-SEL-001).
- **AC-SEL-016**: Given hover in Object List, When the row is hovered, Then canvas shows hover chrome without handles. Non-text objects use the object's OBB (no outward inflate). Text objects use per-line baseline underlines (REQ-SEL-034).
- **AC-SEL-017**: Given `GetLayerBounds` for a 100×50 object at 90°, When union or ruler code queries AABB, Then width/height reflect the axis-aligned envelope (50×100 presentation px) while handle layout still uses OBB corners.
- **AC-SEL-018**: Given a 100×50 unrotated OBB in artboard-local DIPs, When hovered, Then the hover outline uses the same four corners as the selection OBB (no gap) and a 3 DIP stroke versus the 1 DIP selection stroke (REQ-SEL-034).
- **AC-SEL-019**: Given an in-progress **drag** move, When hover was showing on the dragged object at pointer-down, Then hover chrome is hidden once the drag passes the click threshold; When the gesture commits, Then hover remaps from live geometry if the pointer is still over a hoverable object (REQ-SEL-041).
- **AC-SEL-020**: Given rapid move, rotate, or inspector number-field scrub, When the pointer or scrubber moves continuously, Then the layer visual tracks the live transform without waiting for pointer-up, selection chrome is hidden for the session, and overlay re-raster runs at most once per display frame (REQ-SEL-042).
- **AC-SEL-021**: Given a text object with two laid-out lines (newline or wrap), When hovered, Then two underlines render at those lines' baselines under the glyphs only (not the full text-box width) and no OBB hover box is drawn for that object (REQ-SEL-034).
- **AC-SEL-022**: Given the pointer is hovering a shape, When the operator clicks without dragging, Then hover chrome remains visible on that shape (REQ-SEL-041).
- **AC-SEL-023**: Given a shape with a 4 px document stroke (or a rounded-rect corner radius) at 100×100, When the operator resizes the local box to 200×50 during a transform session, Then the live preview stroke stays 4 px in document units, corner radii stay in document units, and the path is tessellated at 200×50 — the overlay is not a stretched bitmap of the 100×100 start raster (REQ-SEL-043).
- **AC-SEL-024**: Given a selected unrotated 100×50 object, When the operator drags the right **side** of the selection outline (not a square handle), Then `width` changes and `height` stays (REQ-SEL-044). Chrome shows four corner handles and `RotationHandle` is null (REQ-SEL-030).
- **AC-SEL-025**: Given the pointer outside a selected object near a corner, beyond the handle hit radius and within the rotation zone, When the operator drags, Then `rotationDegrees` updates and the gesture is not a corner resize (REQ-SEL-038).
- **AC-SEL-026**: Given a selected 100×50 object at (100,50) with rotation 0°, When the dimension badge is placed, Then its edge midpoint is the local-bottom midpoint (150, 100), outward is +Y, and rotation is 0°. After rotating to 90°, the badge sits on the now-horizontal local-right edge (more readable than the vertical local top/bottom). At 180°, it returns to the visually lower width-parallel edge (REQ-SEL-045).
- **AC-SEL-027**: Given a 200×100 object at (100,50) on a 1920×1080 artboard, When the operator moves it to x = −150 (AABB not fully inside the artboard) and the transform session commits, Then the on-artboard intersection is shown. When the operator then moves it back to x = 100, Then the full 200×100 content is visible again on the artboard — the overlay is re-drawn at the live transform, not a translation of the clipped commit raster (REQ-SEL-043). The same re-draw SHALL occur during a single session as the AABB crosses into or out of the clip.
- **AC-SEL-028**: Given a selected object dragged on the canvas at a zoom where pointer motion maps to a fractional presentation delta, When the preview or commit writes `x`/`y`, Then those values are whole pixels. Given inspector X of 80.6, When the field commits, Then X is 81 (REQ-SEL-046).
- **AC-SEL-029**: Given a shape with a 2 px document stroke at 100×100, When the operator scrubs stroke width in the Inspector from 2 px to 8 px during an interactive geometry preview session, Then the canvas overlay re-rasterizes each frame with an 8 px document-unit stroke (not a scaled bitmap of the 2 px start raster) and commits on scrub end (REQ-SEL-043, AUTH-083).
- **AC-SEL-030**: Given a shape with two stroke entries, When the operator scrubs Weight on the second Inspector row during interactive preview, Then the overlay re-rasterizes with the live `strokes[1].width` each frame and only that entry commits on scrub end (REQ-SEL-043, AUTH-083, AC-034).
- **AC-SEL-031**: Given a selected shape with a solid fill, When the operator opens that row's color flyout and drags the ColorPicker spectrum or sliders, Then the canvas overlay re-rasterizes the live fill color on the vsync pump, that row's color-field preview swatch follows the live color (in-place preview brush, not ColorText writeback), the flyout stays open, selection chrome is hidden while the flyout is open, and the fill color commits when the flyout closes. The host MUST NOT clone or replace the slide on each ColorChanged sample, MUST NOT write inspector ColorText/PaintOpacity DPs per sample, and MUST NOT apply an extra affine overlay transform after a paint-only re-raster (REQ-SEL-043, REQ-SEL-042, AUTH-083).
- **AC-SEL-032**: Given a selected shape, When the operator opens a fill, stroke, or shadow color flyout, or that row's Stroke settings flyout, Then the selection outline, handles, dimension badge, and hover are hidden until that flyout dismisses — the same hide as an in-progress canvas move (REQ-SEL-042, AUTH-083).
- **AC-SEL-033**: Given a selected shape whose fill opacity field shows 100, When the operator scrubs that field, Then the NumberBox digits and the canvas overlay fill opacity update together each display frame (no wait for pointer-up, no transform-snapshot gate) and the slide is not cloned per sample (REQ-SEL-042, REQ-EDT-026, AUTH-083).
- **AC-SEL-034**: Given a selected layer, When the operator drags a corner resize handle, an outline side, or a line endpoint, Then the selection outline, handles, and dimension badge stay visible and follow the live width and height for the whole drag so the container bounds stay readable; hover stays hidden until the gesture ends (REQ-SEL-042, REQ-SEL-041).
- **AC-SEL-035**: Given an unselected text layer whose string lives on the slide text block, When the operator presses that layer and drags, Then the layer is selected on pointer-down, the editor scene node for that layer id already holds the resolved string, and the interactive overlay tracks the drag without waiting for a media preload. A press and release without leaving the click-drag threshold keeps the selection and does not commit a move. Given the editor page has just opened, When the operator presses a text layer, Then selection chrome appears on that press without a slide compile or a full canvas raster. Given the same slide compiled for preview, When a linked theme text layer shares that text block, Then the preview scene uses the theme text node and omits the slide text layer (REQ-SEL-066).

## 6. Test Automation Strategy

- **Test levels:** Application unit tests for OBB math, oriented hit-test, resize at non-zero rotation, rotate snap, union scale/rotate, nudge off-artboard, session cancel-restore. Host integration via packaged winapp for adorner visibility, locked-layer chrome, and pointer routing smoke — not F5 or raw exe.
- **Frameworks:** xUnit, FluentAssertions, Moq — **not** MSTest.
- **Test data:** synthetic `LayerTransformModel` fixtures; temp `.cpres` with rotated rectangles; no network.
- **CI/CD:** `tests/ChurchPresenter.App.Tests/` and geometry-focused tests in Application test project; GitHub Actions per [spec-process-verification.md](spec-process-verification.md).
- **Named tests (minimum):**
  - `HitTestOrientedLayer_ObbHit_45deg_REQ_SEL_018`
  - `ApplyOrientedResize_At90deg_RightHandle_ChangesLocalWidth_REQ_SEL_002`
  - `ApplyRotation_ShiftSnap15_CommitsSnappedDegrees_REQ_SEL_059`
  - `NudgeBounds_OffArtboard_DoesNotClamp_REQ_SEL_020`
  - `MapPresentationObbToArtboardLocal_ScalesWithZoom_REQ_EDT_021`
  - `LockedLayer_CanvasTransformRejected_HandlesDisabled_REQ_SEL_035`
  - `TransformSession_Escape_RestoresSnapshot_REQ_SEL_063`
  - `Marquee_IntersectsObb_SelectsTouchInclusive_REQ_SEL_019`
  - `MapLocalPointToPresentation_At90deg_RotatesAboutCenter_REQ_SEL_034`
  - `RequiresVectorReraster_WidthOrHeightChange_REQ_SEL_043`
  - `RequiresVectorReraster_OffArtboardMove_REQ_SEL_043`
  - `RoundPresentationPixel_NearestWhole_REQ_SEL_046`
  - `ComputeHandleLayout_FourCornersNoRotationHandle_REQ_SEL_030`
  - `HitTestHandleLayout_OutlineRightEdge_ReturnsRight_REQ_SEL_044`
  - `HitTestHandleLayout_NearCorner_ReturnsRotate_REQ_SEL_038`
  - `ComputeDimensionBadgePlacement_Unrotated_UsesBottomEdge_REQ_SEL_045`
  - `ComputeDimensionBadgePlacement_At90deg_UsesNowHorizontalSide_REQ_SEL_045`
  - `KeepsOutlineDuringCanvasGesture_ResizeHandles_True_MoveAndRotate_False_REQ_SEL_042`
- **Coverage:** inverse-rotation resize path; clamp-not-flip at min size; multi union scale; line endpoint mode; `editorHidden` exclusion; adorner fields absent from Core serialization fixtures.
- **Host verification:** `Invoke-AgentE2EVerification.ps1` packaged run; optional WGC screenshot of selection chrome at 50% and 200% zoom.

## 7. Rationale & Context

Design tools (Figma, Sketch) treat the selection outline as an **oriented** box tied to local width/height, not the axis-aligned envelope. Resizing a rotated rectangle by mutating AABB dimensions rotates the object unintentionally or skews operator intent. ChurchPresenter persists Figma-style Inspector X/Y as unrotated top-left with separate rotation (REQ-OBJ-017), so chrome and resize math must share one OBB model.

Separating Application geometry from WinUI adorners preserves CON-EDT-001 and allows exhaustive unit tests without a UI tree. Transform sessions with snapshot cancel match REQ-EDT-009 preview/commit semantics and prevent partial commits on Escape.

Multi-select union handles match Sketch/Figma bulk transform: per-object orientation visible, one manipulator for the set. Locked layers remain editable from the list (layer management) but cannot be accidentally dragged from canvas.

Resize is not bitmap scale. Figma/Sketch rebuild path geometry in the new local box so stroke weight and corners stay true; ChurchPresenter’s interactive overlay must do the same (REQ-SEL-043) instead of stretching a start-of-drag raster. The selection outline stays on screen during that resize because painted content does not always fill the box (text, padding, stroke); move and rotate still hide chrome so the layer itself is what the operator watches.

Last-mile editor raster is the visible tile (REQ-RND-037). A frozen overlay therefore cannot invent pixels that were off the artboard or off the tile at draw time. After a commit while clipped, the next move back onto the artboard must re-draw the overlay (REQ-SEL-043) rather than translating that fragment.

Product evidence from Figma Help (transform controls, resize from center with Alt on outline sides) informed modifiers; ChurchPresenter uses **Ctrl+drag** duplicate (AUTH-066), **four corner handles** with **outline-side** resize and **corner-proximity rotate** (no rotation circle), and omits v1 features listed in CON-SEL-*.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-SEL-001**: None.

### Third-Party Services

- **SVC-SEL-001**: None.

### Infrastructure Dependencies

- **INF-SEL-001**: `IEditorCanvasGeometryService` registration in Application DI ([spec-architecture-editor.md](spec-architecture-editor.md)).
- **INF-SEL-002**: `EditorSelectionAdorner` in WinUI `Controls/Editor/`.

### Data Dependencies

- **DAT-SEL-001**: `LayerTransformModel` / document object transforms ([spec-architecture-slide-objects.md](spec-architecture-slide-objects.md) REQ-OBJ-017).
- **DAT-SEL-002**: Lock and `editorHidden` flags on scene objects ([spec-design-authoring.md](spec-design-authoring.md) AUTH-016, AUTH-023).

### Technology Platform Dependencies

- **PLT-SEL-001**: .NET 10 Application math (System.Numerics or equivalent); WinUI 3 host for adorner visuals only.
- **PLT-SEL-002**: Windows accent color resource for outline stroke.

### Compliance Dependencies

- **COM-SEL-001**: Transform handles and rotation affordance require accessible names; keyboard nudge and Escape cancel must be discoverable.

## 9. Examples & Edge Cases

### Numeric resize at 90° (REQ-SEL-002, AC-SEL-002)

```text
Rotation matrix (same as GetLayerBounds):
  rx = cx + ox * cos − oy * sin
  ry = cy + ox * sin + oy * cos
Positive degrees are clockwise in presentation space (y-down) with this matrix.

Start: x=100, y=50, width=100, height=50, rotationDegrees=90
Local center C: (150, 75)
Local offsets → presentation:
  TL (−50,−25) → (175, 25)
  TR (+50,−25) → (175, 125)
  BR (+50,+25) → (125, 125)
  BL (−50,+25) → (125, 25)
Visual AABB: x=125, y=25, width=50, height=100

Local-right edge midpoint (TR–BR) sits at (150, 125) — the AABB bottom.
Local-left edge midpoint stays at (150, 25) when width grows with the left edge fixed.

Drag +20 px along local +X (presentation +Y):
  newWidth=120, height=50, rotation=90
  C moves +10 along local +X → (150, 85)
  x = 150 − 60 = 90
  y = 85 − 25 = 60

End: x=90, y=60, width=120, height=50, rotationDegrees=90
Inspector / dimension badge show local "120×50", not AABB "50×120".
```

### Inverse rotation resize at 45°

```text
Start: width=100, height=50, rotationDegrees=45
Pointer delta in presentation (+10, 0) maps to local (~+7.07, +7.07) through inverse 45°.
Corner handle applies both axes; right-edge handle applies primarily local Δwidth.
rotationDegrees unchanged at 45 after commit.
```

### Minimum size clamp

```text
Start: width=20, height=30, rotation=0
Drag left edge inward until local width would become 4:
Clamped width=8, height unchanged, no negative width, no flipX from drag.
```

### Multi-select union rotate

```text
Object A at (0,0) 100×100, rotation 0
Object B at (200,0) 100×100, rotation 0
Union AABB: (0,0) 300×100, center (150, 50)
Rotate union +90°:
A and B positions and rotations update so the set appears rotated about (150,50).
Per-object OBB outlines redraw oriented; union box is axis-aligned around new set AABB.
```

### Edge cases

- **Zero rotation:** OBB matches local box; handles align to axis-aligned corners (AC-EDT-018 compatible).
- **flipX / flipY:** Applied inside scene compiler for rendering; selection OBB uses local W/H magnitudes and rotation for chrome (flip affects rendered content, not negative local W/H).
- **Group select:** First click selects group id; transforms apply per group policy (children or group node) as document service defines; chrome shows union of child OBBs.
- **Ctrl+drag duplicate during multi-select:** All selected objects duplicate together.
- **Snap disabled with Ctrl:** Grid and object snap suppressed for that gesture only.
- **Theme Library / Reflow canvas:** Same `EditorSelectionAdorner` contract and REQ-EDT-021 mapping when those shells enable object selection.
- **Hover (non-text):** Stroke sits on the OBB path (same corners as selection); thickness is 3 DIP so it reads as a heavier ring, not a halo with a gap.
- **Hover (text):** One underline per laid-out line at that line's baseline, spanning only the glyphs on that line (not the full text box). Empty lines are skipped. Standard leading uses the untrimmed stack. Cap-height trim uses the same vertical shift as the painted glyphs. Rotation/flip map the segments with the object.

## 10. Validation Criteria

1. Application tests pass for all named tests in §6.
2. `HitTestOrientedLayer` agrees with OBB corners for 0°, 45°, 90° fixtures.
3. `ApplyOrientedResize` never changes `rotationDegrees` unless `ApplyRotation` or union rotate is active.
4. AABB from `GetLayerBounds` unchanged for union/ruler consumers; handle layout uses `GetOrientedBox`.
5. Locked and `editorHidden` rules verified in unit and host smoke tests.
6. `.cpres` round-trip contains no adorner keys.
7. No `Microsoft.UI.*` reference in Application geometry implementations.
8. Packaged winapp verification script succeeds after host adorner integration.

## 11. Related Specifications / Further Reading

- [spec-architecture-editor.md](spec-architecture-editor.md) — workspace, REQ-EDT-007/009/021, viewport, autosave
- [spec-design-authoring.md](spec-design-authoring.md) — AUTH-030, AUTH-066 operator gestures
- [spec-architecture-slide-objects.md](spec-architecture-slide-objects.md) — REQ-OBJ-017 transform fields, line shapes
- [spec-architecture-rendering.md](spec-architecture-rendering.md) — REQ-RND-038 vector sharpness at zoom; REQ-RND-039 interactive resize overlay
- [spec-process-verification.md](spec-process-verification.md) — xUnit, packaged winapp CLI
- Figma Help — resize, rotate, transform controls (product input; not a second spec tree)
- Sketch documentation — selection, resize, rotate, marquee (product input)
