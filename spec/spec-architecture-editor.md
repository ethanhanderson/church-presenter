---
title: Editor Workspace, Canvas, Autosave, and Quick Edit
version: 1.22
date_created: 2026-08-30
last_updated: 2026-10-11
owner: ChurchPresenter
tags:
  - architecture
  - editor
  - canvas
  - autosave
---

# Introduction

This specification defines the target Editor for ChurchPresenter on WinUI 3 / .NET 10: a document-mutation host, not the owner of live state. It combines workspace layout, two-level canvas, host-only adorners, autosave, Quick Edit, Reflow, Editor Show, navigation teardown, and sibling authoring shells. Mutations go through document services. Live takes go through `ICueDispatcher`. Themes persist under the content-root `Themes/` tree ([spec-architecture-content.md](spec-architecture-content.md)).

## 1. Purpose & Scope

**Audience:** coding agents implementing Editor, Reflow, Theme Library, Quick Edit, and related shells.

**In scope:** five-region workspace; inspector scopes; navigator/object-list projections; pasteboard/artboard canvas; viewport vs `SlideScene` coordinates; adorners; autosave and navigation flush; Quick Edit live-safety; Reflow; Editor Show; compositor teardown; pluggable inspector shells.

**Out of scope:** Show live pipeline internals ([spec-architecture-winui-host.md](spec-architecture-winui-host.md)); package import ([spec-design-import.md](spec-design-import.md)); resource cache tiers ([spec-architecture-file-access.md](spec-architecture-file-access.md)).

**Assumptions:** Editor is a transient top-level route; Show is cached; daily presentation writes target unpacked JSON folders (see [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)); `.cpres` ZIP is export/import only; live payloads freeze until retake; no licensing.

## 2. Definitions

| Term | Definition |
|---|---|
| Editor | Transient authoring workspace that commits portable presentation folders (and theme JSON for Theme Library). |
| Slide Navigator | Projection of slides/groups/arrangements for the open presentation. Chrome includes the **presentation title menu**. |
| Presentation title menu | Navigator header: visible title plus a command-menu button for document-wide settings ([AUTH-025](spec-design-authoring.md), REQ-EDT-025). Not a property form. |
| Presentation info | Host ContentDialog or settings flyout for copyright block, show-on-screen, artwork, and presentation default background. Shared with Show ([LIB-051](spec-design-libraries-playlists.md)). |
| Object List | Projection of z-order on the active slide. |
| Pasteboard | Pannable/zoomable work area that holds the artboard. |
| Artboard | Rectangle of document slide pixels (e.g. 1920×1080). Origin `(0,0)` is top-left. |
| `SlideScene` | Compiled immutable scene in presentation pixels. |
| Adorner | Host-only overlay (selection, badge, rulers, grid, guides, snap). Never serialized. |
| Inspector scope | Which inspector tabs bind: Slide (empty canvas), SlideObject, SlideNotes formatting, or Media Cue (separate surface). Presentation identity is **not** a right-panel scope. |
| Quick Edit | Narrow text mutation UI using the same document services; not take-live. |
| Reflow | Text/section/notes/theme projection over the same `.cpres`, not a second file format. |
| `MarkDirty` | Host/session signal that schedules debounced autosave. |
| `NavigationTeardown` | Release of Editor compositor surfaces when leaving the route. |

## 3. Requirements, Constraints & Guidelines

- **REQ-EDT-001**: The Editor MUST NOT own live layer state, player identity, Look routing, or output-window composition. It presents the open presentation, collects mutations, previews `RenderIntent.Editor` scenes, and may dispatch take-live via `ICueDispatcher`.
- **REQ-EDT-002**: Layout five regions: Slide Navigator; Object List; Canvas (pasteboard + artboard); Inspector; view chrome including the Editor Show button. Slide notes are a drawer in that canvas footer, directly above the view chrome bar, toggled from the bar. Opening the drawer grows the footer and moves the insert bar up (AUTH-021).
- **REQ-EDT-003**: Inspector scope follows selection: nothing selected → Slide / Build (slide-level); object selected → Shape (object paint stack) and Text (glyph paint + data links) as applicable, plus Build (object-level). When the Editor page is shown, the host SHALL realize every selected-object property section, including sections that apply only to text, before the operator selects a layer. Selecting a layer SHALL show every section that applies to that layer, populated with that layer’s values, in the same turn as the selection. Slide notes formatting is the canvas footer drawer, not an Inspector scope (AUTH-021). Shape scope SHALL NOT include a Path properties inspector section for `shapeType`, shape-family parameters, or vector path editing ([AUTH-079](spec-design-authoring.md), [AUTH-083](spec-design-authoring.md)). Empty Inspector MUST NOT host copyright, presentation title, file path, Save As, CCLI, or presentation-wide background. Presentation identity is not an Inspector tab ([AUTH-024](spec-design-authoring.md), REQ-EDT-025). Media Cue Inspector is a separate dialog/window (Information, Properties, Transition, Effects, Audio, Markers) and MUST NOT replace the slide-object Inspector. Fill kinds and dual shadows: [spec-architecture-slide-objects.md](spec-architecture-slide-objects.md). Selected-object section chrome: [AUTH-083](spec-design-authoring.md).
- **REQ-EDT-004**: Navigator and object list are projections of the document (and thumbnail cache), not parallel stores. Reorder/hide/lock gestures dispatch document mutations; lists refresh from the project after commit. Navigator thumbnails SHALL re-raster from the committed slide (REQ-EDT-024).
- **REQ-EDT-005**: Canvas is two-level: pasteboard (pan/zoom in viewport) and artboard (document pixels). Presentation origin `(0,0)` is the artboard top-left; `(W,H)` is presentation size from the document (slide size command on the presentation title menu, Inspector Size picker, or Show Resize; [AUTH-025](spec-design-authoring.md), [AUTH-026](spec-design-authoring.md)). Objects may sit outside the artboard; output rendering includes only content that intersects the artboard.
- **REQ-EDT-006**: Zoom and pan change viewport only. They MUST NOT mutate `SlideScene` coordinates, object transforms, or the saved `.cpres`. They MUST re-raster the **visible tile** (artboard ∩ viewport) at displayed DIPs × `RasterizationScale` so glyphs stay vector-sharp ([REQ-RND-037](spec-architecture-rendering.md), [REQ-RND-038](spec-architecture-rendering.md)). Transparent-slide paper is specified in REQ-EDT-022. Do not keep a document-sized composition surface and bitmap-scale it with a Viewbox.
- **REQ-EDT-007**: Adorners are host-only: selection box and handles; Figma-style dimension badge on the most readable OBB (or union) edge, rotated with that edge and centered on its midpoint axis ([spec-architecture-editor-selection.md](spec-architecture-editor-selection.md) REQ-SEL-045); ruler highlight bands on **artboard** edges (cursor X/Y and/or selection span); grid; guides; smart snap/distance markers. They MUST NEVER serialize into scenes, packages, or audience frames. Bottom chrome does not show X/Y or W×H text rows. Selection outline geometry, handle layout, oriented resize/rotate, and transform sessions are specified in [spec-architecture-editor-selection.md](spec-architecture-editor-selection.md).
- **REQ-EDT-021**: Selection outlines, handles, and the dimension badge live in **artboard-local screen DIPs** (`presentation × zoom`). The box position and size SHALL track the Uniform-fitted raster (same origin and snapped artboard size as `SceneCanvasView`). Stroke thickness and handle size SHALL stay screen-constant (do not thicken with zoom). Object fills/strokes remain document units and scale with zoom. Theme Library and Reflow canvases use the same `SceneCanvasView` letterbox contract. For **unrotated** objects (rotation 0°), the selection outline matches the local box as in AC-EDT-018. For **rotated** objects, the outline is the **oriented box (OBB)** of the local rectangle — corners on rotated edges, not the axis-aligned envelope of rotated corners ([spec-architecture-editor-selection.md](spec-architecture-editor-selection.md) REQ-SEL-011).
- **REQ-EDT-022**: For slides with **no background**, Editor artboard paper SHALL use WinUI transparent theme brushes. Checkerboard off: `LayerFillColorDefaultBrush`. Checkerboard on: the same `LayerFillColorDefaultBrush` as the **alternate** cell (matching the off state) plus `SubtleFillColorSecondaryBrush` pattern cells. Deck, list, editor-navigator, and theme-picker thumbnails SHALL use that same pair ([REQ-RND-040](spec-architecture-rendering.md)). The scene raster SHALL stay alpha on transparent slides so those brushes show through. Opaque slide fills still paint in the scene pass and cover the paper.
- **REQ-EDT-023**: Inspector property numeric fields SHALL clamp committed values to **at most two decimal places** (nearest, ties away from zero). Layer transform **X, Y, width, and height** are an exception: they SHALL round to whole presentation pixels (REQ-SEL-046). Host NumberBox formatters SHALL match that rounding so typed input, scrub, and displayed digits agree. While a layer-property numeric field is focused, Up and Down SHALL change that field by its small step, and Shift+Up and Shift+Down by ten times that step. Those keys SHALL NOT nudge or resize the selected layer.
- **REQ-EDT-027**: Slide Editor text content SHALL be edited by double-clicking a text layer on the canvas ([AUTH-085](spec-design-authoring.md)). The host editor sits in that layer’s local box in artboard space. Its glyphs use the same content box, text-fit font size, line height, alignment, padding, and letter spacing as the editor raster, scaled to the snapped artboard, so the string does not move or restyle when the edit commits. Rotation and flip follow the layer. Family, weight, italic, and color match the layer. While the session is open the editor raster SHALL omit that layer’s glyphs without writing an empty string into the document. Commit SHALL be one slide mutation through the same text-content path as other editor text writes, on Escape, Ctrl+Enter, a canvas press outside the box, or when selection leaves that layer or slide. Enter inserts a line break and SHALL NOT commit. While the session is open, auto-height and auto-width boxes track the measured text with the top edge pinned, without a document clone per keystroke; the commit mutation stores the string and that fitted box together (AUTH-086). The session SHALL NOT call take-live. Typography SHALL NOT include a content text area. Layout SHALL offer auto height, auto width, and fixed for a text layer (AUTH-086).
- **REQ-EDT-026**: Selected-object Inspector controls that edit a **layer property value** (numeric fields and color/opacity scrubs) SHALL share one Application **live layer-property session** (`EditorLivePropertySession`). In scope: transform X/Y/W/H/rotation; layer opacity; corner radii; fill/stroke/shadow color and opacity (including per-entry `fills[]` / `strokes[]` / `shadows[]` indices); paint visibility toggles (fill, stroke, and shadow rows, text outline, text shadow, object feather, and line-fill mask); stroke width and stroke-option numerics; shadow angle/offset/blur; object-effect numerics on `effects[]` (shadow offset, blur, and spread; blur radii; noise size, density, and opacity; texture size and radius; glass light, refraction, depth, dispersion, frost, and splay) and effect color/opacity; feather radius; typography numerics (font size, line height, letter spacing, padding, outline width, text-shadow offsets/blur, line-fill-mask offsets), and every control on the type-settings flyout — Basics, Details, Variable, and Underline — including toggles, exclusive choices, sliders, and color. Opening that flyout, or an effect settings flyout, SHALL begin the session; closing it SHALL end the session and commit once. While the session is active the host SHALL mutate the in-memory document object in place, SHALL NOT clone the slide, project legacy `shadows[]`, or rebuild inspector paint-row collections (including `EffectRows`) per sample, and SHALL keep the editing control's **displayed value** and the Editor canvas overlay on the same vsync pump (REQ-SEL-042, REQ-SEL-043, REQ-RND-039). Paint-only samples (fill opacity, stroke width, shadow blur, effect blur, and similar) SHALL publish that display frame even when the transform snapshot is unchanged. A live overlay frame SHALL paint the updated effect on the selected layer. Legacy `shadows[]` projection and `EffectRows` refresh happen when the session ends. Session start: inspector prefix/suffix scrub past the drag threshold, the first typed change in the font-size field, open color flyout, open Stroke settings, or open effect settings. Session end: pointer-up, flyout close, or Escape restore — then normalize, `MarkDirty`, and refresh navigator thumbnails (REQ-EDT-024). Typed NumberBox commit (Enter / lost focus) MAY write without a chrome-hiding session. Live payloads stay frozen (AUTH-052).
- **REQ-EDT-008**: `ShowSafeArea` is `false` for Editor intent, including Theme Library and Reflow `SceneCanvasView` hosts that use that intent. Do not draw safe-area guides on the artboard.
- **REQ-EDT-009**: Pointer-down on a selectable layer selects it and arms a move on that press ([REQ-SEL-066](spec-architecture-editor-selection.md)). During pointer-down drag/resize/rotate, show adorner-only preview. On pointer-up, commit through document services (validate, persist per autosave rules, bump scene version). Do not treat the adorner transform as authoritative document state. In-memory preview MAY update live transform values during drag when a transform session snapshot enables Escape cancel-restore ([spec-architecture-editor-selection.md](spec-architecture-editor-selection.md) REQ-SEL-002, REQ-SEL-003). Width/height changes SHALL re-raster the overlay from live compiled geometry (REQ-SEL-043); they MUST NOT stretch a frozen shape raster. Pose-only preview SHALL re-raster that overlay when the layer is not fully inside the artboard/tile clip so content that re-enters the artboard is painted (REQ-SEL-043, REQ-RND-039). Pointer-up SHALL refresh navigator thumbnails for that slide (REQ-EDT-024).
- **REQ-EDT-024**: After a committed slide or layer mutation (inspector, keyboard nudge/resize, canvas pointer-up, add/delete/reorder objects), Slide Navigator cards SHALL re-raster from the committed document slide. Do not wait for autosave. Do not replace frozen live payloads ([AUTH-052](spec-design-authoring.md)). The new raster SHALL replace previous thumbnail pixels (clear the offscreen target first); it MUST NOT composite the new pose over the old one. Show and Reflow cards of that slide SHALL refresh when they apply the committed document: Show on `PresentationUpdated` / cached revisit after save ([AUTH-006](spec-design-authoring.md), [AC-CNT-005](spec-architecture-content.md)). Same-id deck shape SHALL apply committed slides in place (do not skip solely because `manifest.updatedAt` matches).
- **REQ-EDT-025**: Slide Navigator SHALL host the **presentation title menu** (visible title + command-menu button) and SHALL open **Presentation info** as a host ContentDialog or settings flyout ([AUTH-022](spec-design-authoring.md), [AUTH-025](spec-design-authoring.md), [AUTH-082](spec-design-authoring.md)). Those surfaces SHALL edit display title, slide size, presentation default background, default transition, default theme binding, presentation destination, and the copyright block. Empty Inspector MUST NOT host copyright, title, file path, or Save As. Dialogs and menus are host (WinUI); Application MUST NOT reference `Microsoft.UI.*` (CON-EDT-001).
- **REQ-EDT-010**: Structural deck operations (insert/duplicate/delete/reorder slides, split/merge groups) persist **immediately** (ensure a save path exists, then write). They are not debounced.
- **REQ-EDT-011**: Autosave settings live in `Configurations/Editor.json`: `autoSaveEnabled` default `true`; `autosaveInterval` default `30` seconds, effective delay `max(5, interval)`; `autoSaveOnCreate` default `true`. `MarkDirty` cancels and restarts a single timer per workspace view model. Continuous edits produce one save after pause.
- **REQ-EDT-012**: Navigation away from Editor or Reflow: flush pending save, then if still dirty prompt **Save / Discard / Cancel**. Theme Library leave: silent flush, no discard dialog. Failed autosave leaves dirty and logs; operator can retry (manual or later debounce).
- **REQ-EDT-013**: Editor Show (take-live) MUST save first (`SaveCoreAsync`) then `ICueDispatcher` — same take path as a Show slide click. Do not take live with unsaved buffer if a path exists or can be chosen.
- **REQ-EDT-014**: When `autoSaveOnCreate` is true, new slides do not start the debounce timer until a save path exists (or Save As completes). Theme Library create/duplicate/delete always schedules autosave when enabled (global theme files already have paths).
- **REQ-EDT-015**: Quick Edit uses the same document services and stamps as Editor. It MUST NOT take live, clear, or replace layer payloads. If the edited slide is currently live, mark source-newer-than-live (diagnostics + source cue invalidation) and leave the frozen payload on program.
- **REQ-EDT-016**: Reflow is a projection over the same open `.cpres`. Split/combine/line-break MUST preserve slide ids, notes, actions, and media attachments. Reflow is not a separate on-disk format. Display density settings persist in `Configurations/Reflow.json`, not via Editor autosave.
- **REQ-EDT-017**: On leaving Editor, `NavigationTeardown` releases the Editor compositor (`TeardownCompositionSurfaces`). `ProgramRenderService` (app lifetime) MUST remain running.
- **REQ-EDT-018**: Theme, Stage, Props, and Mask editors reuse the Editor host framework with pluggable inspector scopes and navigator content. Commits still go through the appropriate document/support services and change bus.
- **REQ-EDT-019**: Theme Library writes `Themes/{themeId}.json` and `Themes/Index.json` under the content root. Applying a theme to a presentation commits the `.cpres` immediately and does not by itself mark the theme library dirty.
- **REQ-EDT-020**: Successful Editor/Reflow saves publish `PresentationChanged`; Theme Library saves publish `ThemeChanged`. Neither replaces live slots ([spec-architecture-content.md](spec-architecture-content.md)).
- **CON-EDT-001**: Application editor services (viewport math, geometry, snap, mutations) MUST NOT reference `Microsoft.UI.*`.
- **CON-EDT-002**: No vendor-specific fields in Inspector. Provenance is the locked kind set only.
- **GUD-EDT-001**: Center-column work area occupies at least 75% of available center height so chrome stays usable.
- **GUD-EDT-002**: Gestures: wheel pan vertical; Shift+wheel pan horizontal; Ctrl+wheel zoom at pointer; middle-drag or Space+drag pan; Ctrl+0 fit; Ctrl+1 100%; arrows nudge 1 px, Shift+arrow 10.
- **GUD-EDT-002a**: Alignment keyboard accelerators: Alt+Shift+Left align left, Alt+Shift+Right align right, Alt+Shift+Up align top, Alt+Shift+Down align bottom, Alt+Shift+C center horizontally, Alt+Shift+M middle vertically. Distribute: Alt+Shift+V distribute vertical, Alt+Shift+H distribute horizontal. Tidy up: Ctrl+Alt+Shift+T. These keys are reserved; they must not be reassigned by nudge, zoom, or pan gestures.
- **GUD-EDT-002b**: Save Ctrl+S, Save As Ctrl+Shift+S, Duplicate Ctrl+D, Delete Del (canvas selection), all scoped to the Editor workspace page. Shift+arrow nudges 10 px (unaltered) so it stays distinct from alignment.
- **PAT-EDT-001**: `EditorCommand` / mutation request → document service → persist → change bus → invalidate source cues/thumbnails → optional source-newer-than-live flag.
- **PAT-EDT-002**: Feature UI under `Features/Editor/`; viewport/geometry services under `ChurchPresenter.Application/Services/Editor/`.
- **PAT-EDT-003**: Inspector value gesture → `EditorLivePropertySession.Begin` → in-place layer mutation + `Note(kind)` → vsync consume (overlay re-raster + displayed NumberBox digits) → `End` → `MarkDirty`. One session type for geometry, paint, effects, and typography — not a per-field commit path.
- **SEC-EDT-001**: File Save As for first path uses the host picker; Application receives a path, never a WinUI `StorageFile` type.

## 4. Interfaces & Data Contracts

### 4.1 Selection and inspector

```csharp
public enum EditorInspectorScope { Slide, SlideObject, SlideNotes, MediaCue }

public sealed class EditorHostState // view model; not live truth
{
    public string? ActivePresentationId { get; set; }
    public string? ActiveSlideId { get; set; }
    public IList<string> SelectedObjectIds { get; } // ordered multi-edit
    public EditorInspectorScope InspectorScope { get; set; }
    public double ZoomPercent { get; set; }
    public double ViewOffsetX { get; set; }
    public double ViewOffsetY { get; set; }
}
```

`EditorInspectorScope.Slide` is the empty-canvas right panel (this slide + slide-level Build). Presentation settings are navigator chrome + Presentation info (REQ-EDT-025), not a fifth inspector scope.

### 4.2 Viewport (Application)

```csharp
public interface IEditorCanvasViewportService
{
    EditorViewportLayout ComputeLayout(Size viewportDips, Size slidePixels, double zoom, double panX, double panY);
    void ZoomAtPoint(double screenX, double screenY, double newZoom);
    void Pan(double dx, double dy);
    double ComputeFitZoomPercent(Size viewportDips, Size slidePixels);
}

// screenX = (pasteboardX - ViewOffsetX) * Zoom
// pasteboardX = presentationX + SlideOriginX
```

`IEditorCanvasGeometryService` owns presentation ↔ viewport mapping, axis-aligned union bounds (`GetLayerBounds` / `GetUnionBounds`), **oriented** selection geometry (`GetOrientedBox`, `MapPresentationObbToArtboardLocal`, `ComputeHandleLayout`), oriented hit-test and resize/rotate (`HitTestOrientedLayer`, `ApplyOrientedResize`, `ApplyRotation`, `ApplyUnionScale`, `ApplyUnionRotate`, `ConstrainAxisMove`), align (including single-layer align to slide frame), distribute (3+ layers), tidy-up (2+ layers), `SnapToGrid`, ruler tick step. Full contracts: [spec-architecture-editor-selection.md](spec-architecture-editor-selection.md) §4.2. Host `EditorSelectionAdorner` consumes Application-computed handle points; it does not invent geometry.

### 4.3 Autosave config

```json
{
  "autoSaveEnabled": true,
  "autosaveInterval": 30,
  "autoSaveOnCreate": true
}
```

Path: `{contentRoot}/Configurations/Editor.json`.

```csharp
public interface IAuthoringAutosavePolicy
{
    bool AutoSaveEnabled { get; }
    TimeSpan EffectiveDelay { get; } // max(5s, interval)
    bool ShouldScheduleOnCreate { get; }
}
```

### 4.4 Persistence

```csharp
public interface IEditorMutationService
{
    Task SaveProjectAsync(PresentationProject project, string path, string? selectedSlideId, CancellationToken ct);
}

public interface IPresentationProjectService
{
    Task<PresentationProject> LoadAsync(string path, CancellationToken ct);
    Task SaveAsync(PresentationProject project, string path, CancellationToken ct);
}
```

Editor `SaveCoreAsync` → `IEditorMutationService.SaveProjectAsync`. Reflow `SaveCoreAsync` → `IPresentationProjectService` / commit service. Both publish `PresentationChanged`.

### 4.5 Quick Edit

```csharp
public interface IQuickEditService
{
    QuickEditDraft CreateDraft(string presentationId, string slideId, string? objectId);
    Task CommitAsync(QuickEditDraft draft, CancellationToken ct);
    // After commit: if live slide id matches, set SourceNewerThanLive; do not DispatchTakeLive
}
```

### 4.6 Show and teardown

Editor Show: `SaveCoreAsync` then `ICueDispatcher.DispatchAsync(take-slide command)`.

Leave Editor: `NavigationTeardown.TeardownCompositionSurfaces` on the Editor route only.

### 4.7 Mutation categories

| Category | Examples | Persist |
|---|---|---|
| Structural | Insert/delete/reorder slides; split/merge groups; arrangement edits | Immediate |
| Scene | Create/update/delete objects; transform; fill; text; build; visibility | Debounced via `MarkDirty` |
| Slide metadata | Enabled (navigator / Show deck menus, not Inspector), hot key, label, notes, slide media actions | Debounced via `MarkDirty` |
| Presentation metadata | Size, background, default transition, copyright block — edited from the presentation title menu / Presentation info (REQ-EDT-025), not the empty Inspector | Debounced via `MarkDirty` |
| Theme apply | Bind theme/template; preserve text, actions, groups unless operator opts into destructive apply | Debounced (Editor) or immediate if "apply to presentation" from Theme Library |

### 4.8 View chrome bar

| Cluster | Controls |
|---|---|
| View toggles | Rulers, grid, guidelines, checkerboard, slide notes drawer |
| Snap | Snap to grid; snap to objects/guides; distance markers |
| Zoom | Zoom out, percent, zoom in, Fit, optional presets |
| Editor Show | Take-live after save (`ICueDispatcher`) |

The bar MUST NOT display pointer X/Y or selection W×H (rulers + dimension badge own those).

### 4.9 Sibling shells

| Shell | Navigator content | Inspector plugin |
|---|---|---|
| Theme Library | Theme slides | Theme / style / theme-slide |
| Stage | Stage layout elements | Stage element bindings |
| Props | Prop list | Prop content / style / behavior |
| Mask | Mask list | Mask geometry / per-screen routing |

Each shell is transient, uses the same pasteboard/artboard rules when a canvas is shown, and publishes `ThemeChanged` or `SupportRecordChanged` as appropriate — never live-slot replacement.

### 4.10 Navigation flush

```text
Editor / Reflow:
  FlushPendingSaveAsync
  if still dirty → Save / Discard / Cancel
Theme Library:
  FlushPendingSaveAsync (silent; no Discard)
Discard (Editor/Reflow):
  drop in-memory project; disk stays at last successful save
App close:
  best-effort flush on Window.Closed
```

Theme Library silent flush is required even if other design specs mention a discard dialog; this architecture spec wins for Theme Library leave.

### 4.11 Live layer-property session (Application)

```csharp
[Flags]
public enum EditorLivePropertyKind
{
    None = 0,
    Geometry = 1,
    Paint = 2,
    Effects = 4,
    Typography = 8,
}

public sealed class EditorLivePropertySession
{
    public bool IsActive { get; }
    public bool HasMutated { get; }
    public void Begin();
    public void Note(EditorLivePropertyKind kind);
    public bool TryConsumeFrame(out EditorLivePropertyKind kinds);
    public void End();
}
```

Host inspector NumberBox scrubs and color-flyout samples call `Note` after in-place mutation. The vsync pump calls `TryConsumeFrame` once per display frame and MUST publish inspector displayed digits whenever the consumed kinds are not `None`, including paint-only (`Paint` / `Effects` / `Typography` with unchanged transform snapshot).

## 5. Acceptance Criteria


- **AC-EDT-001**: Given an object dragged past the artboard edge, When the operator takes the slide live, Then output shows only the intersection with the artboard.
- **AC-EDT-002**: Given zoom at 50% then save, When the document is reopened, Then object x/y/width/height are unchanged.
- **AC-EDT-017**: Given a 1920×1080 slide at 200% editor zoom on a 200% DPI display, When the artboard is fully visible, Then the composition surface is 7680×4320, not a 3840×2160 bitmap scaled by the canvas Viewbox. When zoom is 400% and only the viewport intersection is on screen, Then the surface is that visible tile × DPI, not a full-artboard 15360 raster ([AC-RND-023](spec-architecture-rendering.md)).
- **AC-EDT-018**: Given a selected 200×100 object at (80,40) presentation pixels, When zoom is 50% then 200%, Then the selection box is 100×50 at (40,20) then 400×200 at (160,80) in artboard-local DIPs, sharing the artboard origin with the raster, and the outline stroke stays 1 DIP (REQ-EDT-021).
- **AC-EDT-003**: Given a selection, When the dimension badge is visible, Then it sits on the most readable OBB (or union) edge, rotated with that edge and centered on the edge midpoint axis, and is absent from `.cpres` (REQ-SEL-045).
- **AC-EDT-020**: Given an inspector stroke weight of 1.234, When the field commits, Then the stored value is 1.23. Given inspector X of 10.4, When the field commits, Then X is 10 (REQ-EDT-023, REQ-SEL-046).
- **AC-EDT-004**: Given a drag in progress, When the pointer is still down, Then the document on disk is unchanged; When pointer-up completes, Then the mutation is committed (and dirty/autosave scheduled unless structural-immediate).
- **AC-EDT-005**: Given duplicate slide, When the command finishes, Then the `.cpres` on disk already contains the new slide (no wait for 30 s).
- **AC-EDT-006**: Given `autoSaveEnabled` true and a path, When the operator pauses 30 s after typing, Then the file is saved and `PresentationChanged` fires without replacing the live slot.
- **AC-EDT-007**: Given dirty Editor, When navigating to Show, Then Save/Discard/Cancel appears after flush if still dirty; Cancel stays on Editor.
- **AC-EDT-008**: Given failed disk write, When autosave throws, Then `IsDirty` remains true.
- **AC-EDT-009**: Given Quick Edit on the live slide, When commit succeeds, Then program pixels stay on the old payload and source-newer-than-live is set.
- **AC-EDT-010**: Given Reflow split of a text slide, When combine is later used, Then notes, actions, and media cues still belong to the surviving slide ids.
- **AC-EDT-011**: Given Editor Show, When invoked, Then save completed before `ICueDispatcher` (or Save As if no path).
- **AC-EDT-012**: Given leave Editor, When teardown runs, Then Editor composition surfaces are released and audience `ProgramRenderService` still composes.
- **AC-EDT-013**: Given `ShowSafeArea` on Editor-intent `SceneCanvasView` (Editor artboard, Reflow preview, Theme Library preview), When the canvas renders, Then no safe-area overlay is shown.
- **AC-EDT-014**: Given Theme Library dirty, When the operator switches to Show, Then themes are saved without a Discard option.
- **AC-EDT-015**: Given `autoSaveOnCreate` and a new unsaved presentation, When the operator adds a slide, Then no autosave timer starts until Save As provides a path.
- **AC-EDT-016**: Given Stage editor reuse, When a layout element is committed, Then `SupportRecordChanged` fires and program output is unchanged until an explicit stage/live command.
- **AC-EDT-019**: Given a slide with no background, When checkerboard is off, Then artboard paper is `LayerFillColorDefaultBrush`. When checkerboard is on, Then alternate cells match that brush and pattern cells are `SubtleFillColorSecondaryBrush` (REQ-EDT-022). Deck/list thumbnails of that slide SHALL use the same pair, with cells `LogicalCellSize` DIPs on screen after card layout scale (REQ-RND-040).
- **AC-EDT-021**: Given an Editor navigator thumbnail of a slide, When the operator finishes dragging a layer and pointer-up commits, Then that navigator card re-rasters to match the committed layer pose before autosave writes disk, with no ghost of the previous pose. Given Show cached off-screen with the same presentation, When autosave completes and the operator returns to Show, Then deck thumbnails of that slide match the saved document and the live slot is unchanged (REQ-EDT-024, AUTH-006, AUTH-052, AC-CNT-005).
- **AC-EDT-022**: Given Editor with no canvas object selected, When the Inspector binds, Then `EditorInspectorScope` is `Slide` with Slide + Build (slide-level) tabs, and the panel does not contain copyright, presentation title, file path, Save As, or CCLI editors (REQ-EDT-003, REQ-EDT-025).
- **AC-EDT-023**: Given the presentation title menu, When the operator chooses Presentation info and commits copyright fields, Then the document copyright block is persisted via `MarkDirty` and no licensing network is called (REQ-EDT-025). When the operator chooses Slide size (title menu, Inspector Size DropDownButton, or Show Resize), Then artboard `(W,H)` updates from the document via the shared size picker, not from a separate Artboard caption field (REQ-EDT-005).
- **AC-EDT-025**: Given a text layer, When the operator double-clicks it, Then text edit opens inside that box, the glyphs stay on the same frame as the canvas text, and the Inspector Typography section has font and size but no content field and no glyph color field. When they press Escape, Then the string is stored on that layer (and its text block when bound), the layer stays selected, and the raster shows that string in the same place. When the layer is auto height, Enter grows the box downward around the new line and the committed raster matches that taller box (AUTH-086). A click on empty canvas commits and clears selection (REQ-EDT-027, AUTH-085).
- **AC-EDT-024**: Given a selected shape with fill opacity 100%, When the operator scrubs that Fill row's opacity field to 40%, Then each vsync shows **40** (or the live scrubbed percent) in the field and the canvas overlay paints that fill at 0.40 — without cloning the slide or rebuilding `FillRows` per pointer sample. The same field/overlay lockstep SHALL hold for layer opacity, stroke width, shadow blur, and an object-effect blur field (REQ-EDT-026, REQ-SEL-042).
- **AC-EDT-026**: Given the Editor page is open and no layer is selected, When the operator selects a text layer, Then Position, Layout, Appearance, Typography, Fill, Stroke, Effects, Text paint, and Build are populated in that selection turn. That press does not compile or rasterize the slide (REQ-EDT-003, REQ-SEL-066).

## 6. Test Automation Strategy

- **Test levels**: Application — mutations, viewport/geometry/snap, autosave policy (`max(5, interval)`, create gate), Quick Edit live flag, Reflow preserve metadata, theme path under content-root `Themes/`. Host — inspector scope, adorner non-serialization, navigation dialogs, teardown — via winapp CLI.
- **Frameworks**: xUnit, FluentAssertions, Moq (`ICueDispatcher`, `IContentChangeBus`, file saver).
- **Host UI**: `Invoke-AgentE2EVerification.ps1` packaged run. Never F5 or `dotnet run` on the WinUI project.
- **Test data**: temp `.cpres`; `Configurations/Editor.json` fixtures; no network imports.
- **Named tests**: `EditorViewportDoesNotMutateSceneTests`, `EditorAutosavePolicyTests`, `AutoSaveOnCreateGateTests`, `StructuralSlidePersistImmediateTests`, `QuickEditDoesNotTakeLiveTests`, `ReflowSplitCombinePreserveTests`, `ThemeLibrarySilentFlushTests`, `EditorShowSaveThenDispatchTests`, `MapPresentationBoundsToArtboardLocal_ScalesWithZoom_REQ_EDT_021`, `RoundInspectorDecimal_ClampsToTwoPlaces_REQ_EDT_023`, `RoundPresentationPixel_NearestWhole_REQ_SEL_046`, `EditorLivePropertySessionTests` (REQ-EDT-026: paint-only samples consume a display frame without a transform delta).
- **Coverage**: each inspector scope mapping (Slide vs SlideObject vs SlideNotes vs MediaCue; empty Inspector MUST NOT be Presentation); autosave debounce cancel; Theme Library silent flush; Editor Show save-then-dispatch; Quick Edit does not call take-live; Reflow split/combine notes/actions/media; adorners absent from `.cpres`; navigator thumbnail refresh on layer commit; Show cached revisit applies committed slides in place.
- **Not asserted in host tests**: scene compiler pixel correctness (renderer tests); zip internals (Core).

## 7. Rationale & Context

Empty inspect is slide production (this slide + slide-level Build), not a dump of document identity. Title, copyright, size, and presentation defaults live on the presentation title menu and Presentation info — a named-file command menu, not CCLI fields on deselection. Pasteboard vs artboard lets objects hang off-slide for authoring while output stays cropped. Adorners stay host-only so packages and house frames do not contain Figma badges. Autosave matches “no Save button” muscle memory; structural ops persist immediately because losing a delete to debounce is worse than extra writes. Quick Edit during a live slide must not flash house screens. Reflow sharing `.cpres` avoids a fork that packages cannot round-trip. Sibling shells reuse the host so Stage/Props/Mask do not invent a second mutation pipeline.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: None.

### Third-Party Services

- **SVC-001**: None. Bible generation may populate slides with `BibleGeneration` provenance; Inspector does not call external lyric stores.

### Infrastructure Dependencies

- **INF-001**: Content-root `Configurations/Editor.json` and `Themes/`.
- **INF-002**: WinUI transient page + `NavigationTeardown` in the host.

### Data Dependencies

- **DAT-001**: `.cpres` via `CpresDocumentService` / `PresentationProjectService`.
- **DAT-002**: `ICueDispatcher` and live snapshot query for source-newer-than-live chrome.

### Technology Platform Dependencies

- **PLT-001**: .NET 10; WinUI 3 host controls; Application geometry without `Microsoft.UI.*`.
- **PLT-002**: Shared scene compiler `RenderIntent.Editor`.

### Compliance Dependencies

- **COM-001**: Canvas objects and Show button need accessible names; keyboard nudge and tab order in navigator/list/inspector.

## 9. Examples & Edge Cases

```text
Autosave:
  edit → MarkDirty → delay max(5, 30s) → SaveCoreAsync → PresentationChanged
  new slide + autoSaveOnCreate + no path → no timer until Save As
Structural:
  duplicate → persist now → ISlideItemActionService
Theme Library leave:
  dirty → FlushPendingSaveAsync (no Discard)
Quick Edit live slide:
  CommitAsync → stamp bump → SourceNewerThanLive = true
  ICueDispatcher.TakeLive  // NOT called
```

**Edge cases**

- First save: autosave and flush cannot write until picker returns a library path.
- Discard: navigate without write; disk stays at last successful save.
- App close: host best-effort flush on window close.
- Multi-select: Inspector edits common properties; dimension badge uses union bounds.
- Guides from theme: template guides read-only; slide guides persist in the document, not as adorners-only.
- Media object on canvas: editor-local scrub player allowed; take-live player identity still comes from runtime at command time.
- `autoSaveEnabled` false: no timer; manual save and navigate guards remain.

## 10. Validation Criteria

1. Five regions present; inspector scopes match REQ-EDT-003 (empty canvas is Slide + Build, not Presentation). Presentation title menu and Presentation info match REQ-EDT-025.
2. Zoom/pan tests prove document coordinates unchanged; selection artboard-local bounds scale with zoom (AC-EDT-018).
3. Adorner fields absent from serialized `.cpres` fixtures.
4. `ShowSafeArea` false on Editor-intent canvases (Editor, Reflow, Theme Library).
5. Autosave JSON defaults and 5 s floor covered by unit tests.
6. Quick Edit tests: no `ICueDispatcher` invoke; live flag set when slide is live.
7. Reflow split/combine preserves notes/actions/media.
8. Application Editor services have no `Microsoft.UI.*` reference.
9. Host leave path calls teardown; packaged verification never uses F5.

## 11. Related Specifications / Further Reading

- [spec-architecture-product-model.md](spec-architecture-product-model.md)
- [spec-architecture-runtime.md](spec-architecture-runtime.md)
- [spec-architecture-content.md](spec-architecture-content.md)
- [spec-architecture-winui-host.md](spec-architecture-winui-host.md)
- [spec-architecture-file-access.md](spec-architecture-file-access.md)
- [spec-design-authoring.md](spec-design-authoring.md)
- [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)
- [spec-design-import.md](spec-design-import.md)
- [spec-architecture-editor-selection.md](spec-architecture-editor-selection.md)
