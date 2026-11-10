---
title: WinUI 3 Host, Shell, and Output Adapters
version: 1.1
date_created: 2026-08-30
last_updated: 2026-09-17
owner: ChurchPresenter
tags:
  - architecture
  - winui
  - host
  - output
---

# Introduction

This specification defines the target WinUI 3 / .NET 10 host for ChurchPresenter: solution shape, shell navigation, command and query boundaries, program composition, output windows, media/mask/vector adapters, cue preparation, media drawer warmup, feature folders, DTO rules, packaging, accessibility, and localization. The host expresses operator intent and applies runtime frames. The application runtime owns live truth. Native content rules live in [spec-architecture-content.md](spec-architecture-content.md).

## 1. Purpose & Scope

**Audience:** coding agents implementing `apps/windows` host code and adapters.

**In scope:** three-project solution; windows, menus, XAML, adapters, accessibility, MSIX; Show cache vs transient pages; `ICueDispatcher` and `ILiveSessionQueryService`; `ProgramRenderService`; output windowing; composition surfaces; media/mask/vector; command bus marshaling; media drawer; feature folders; view-model state; DTO hygiene; localization.

**Out of scope:** portable graph mutations ([spec-architecture-content.md](spec-architecture-content.md)); cache tiers ([spec-architecture-file-access.md](spec-architecture-file-access.md)); Editor canvas semantics ([spec-architecture-editor.md](spec-architecture-editor.md)); cue routing internals beyond host apply.

**Assumptions:** packaged MSIX; portable content outside the install directory; WinUI only (no second desktop host in this spec); live payloads frozen until retake; no licensing UI.

## 2. Definitions

| Term | Definition |
|---|---|
| Host | WinUI project `ChurchPresenter`: XAML, windows, adapters, packaging. |
| Runtime | `ChurchPresenter.Application`: commands, live session, preparation, diagnostics. MUST NOT reference `Microsoft.UI.*`. |
| Core | `ChurchPresenter.Core`: portable document/package primitives. |
| `ICueDispatcher` | Sole live-command entry from WinUI (take-live, clear, media, timer, transport). |
| `ILiveSessionQueryService` | Read-model projection of live session for chrome (clears, rings, transport). |
| `CuePipelineRuntime` | Runtime orchestrator. Pages and view models MUST NOT call it. |
| `ProgramRenderService` | App-lifetime owner of one canonical compositor per logical screen. |
| `OutputLayerKind` | Fixed layer identity used in clear ids and routing. Never `LayerKind`. |
| Feature folder | Host UI grouped by operator workflow (`Features/Show/`, `Features/Editor/`, …). |
| Host state | Selection, layout, dialogs, viewport, optimistic display — not live truth. |

## 3. Requirements, Constraints & Guidelines

- **REQ-WIN-001**: The Windows solution is `apps/windows/ChurchPresenter/ChurchPresenter.slnx` with three product projects: `ChurchPresenter` (host), `ChurchPresenter.Application`, `ChurchPresenter.Core`. Tests live under `tests/` and MUST NOT add `Microsoft.UI.*` to Application.
- **REQ-WIN-002**: The host owns windows, menus, XAML pages, platform adapters, accessibility, localization, and packaging. The runtime owns live session, Looks, clears expansion, player identity, and recovery decisions.
- **REQ-WIN-003**: `ShowPage` uses `NavigationCacheMode.Required`. Editor, Reflow, Themes, Output Setup, and Settings use `NavigationCacheMode.Disabled` (transient). Leaving Show tears down preview attach once from navigation services, not from duplicate `OnNavigatedFrom` paths.
- **REQ-WIN-004**: WinUI live commands go only through `ICueDispatcher`. Pages, code-behind, and view models MUST NEVER call `CuePipelineRuntime`.
- **REQ-WIN-005**: Clear chrome binds to `ILiveSessionQueryService` snapshots. The query service MUST drop equivalent snapshots (same live-content **occupancy** — looks, layer payload ids, clear groups) before notifying the UI. Playback **position** is not an occupancy field and MUST NOT be gated by that drop. Transport chrome binds to `IMediaTransportService` lane snapshots (`Changed` plus a playing-state clock poll) so the scrubber tracks `IMediaSlotBinding.Position`. Clear-action ids are stable: `clear-layer-{OutputLayerKind}` (e.g. `clear-layer-Slide`) or the support clear-group id. Items implement `INotifyPropertyChanged`. Refresh MUST update properties on existing button/view-model objects; it MUST NOT recreate buttons when only live status changed.
- **REQ-WIN-006**: `ProgramRenderService` is a DI singleton for app lifetime. It owns one canonical compositor per logical screen at that screen’s topology render size. Audience/stage windows mirror `GetScreenSurface`. `audienceEnabled` / `stageEnabled` gate windows, not whether the compositor runs.
- **REQ-WIN-007**: Operator preview uses the same runtime player identity as the audience slot for that screen/layer. If the platform cannot attach one `MediaPlayer` to multiple surfaces, the adapter fans out decoded frames/textures while keeping one transport state. Preview MUST NOT construct a second muted player for the same slot.
- **REQ-WIN-008**: Local output windows use `Window` + `AppWindow` with `FullScreenPresenter` and `DisplayAreaWatcher` (plus idempotent display poll). Unchanged `(ScreenId, EndpointId, bounds, presenter)` MUST skip reattach, presenter reset, and media rebind. Opaque outputs keep a black root fallback behind layers so clears never reveal the desktop.
- **REQ-WIN-009**: Per logical screen, create XAML + `SpriteVisual` (or slot `ContainerVisual`) once per `OutputLayerKind` slot and reuse them. Diff applies per slot; unaffected slots do not re-render or restart playback.
- **REQ-WIN-010**: Media slots use `MediaPlayer` + `MediaPlaybackList` with `AutoRepeatEnabled = true` and `MaxPlayedItemsToKeepOpen > 0`. Looping MUST NOT seek to zero. First-frame swap waits for `MediaPlaybackItem.OpenOperationCompleted` and `PlaybackState == Playing`; until then the prior payload stays visible. Video players use the frame-server composition surface. Audio-only and announcement-media players without video frames SHALL attach a host clock surface (`MediaPlayerElement` on the same player identity) so `MediaPlaybackSession.Position` advances. A second semantic player is prohibited (REQ-RND-009).
- **REQ-WIN-011**: Mask applies as `CompositionMaskBrush` (or visual-surface mask) constraining the composed tree, not as a stacked content visual.
- **REQ-WIN-012**: Vector text/shapes rasterize with Win2D into a composition surface whose **pixel** size is the slot `ContentPixelSize` (document scene fitted or drawn at matching Win2D DPI). Live static batches record a `CanvasCommandList` and replay it with the presentation-fit transform ([REQ-RND-034](spec-architecture-rendering.md)). Editor artboard rasters the **visible tile** at on-screen DIP × DPI with a DPI-aware Win2D session, not a Viewbox-scaled document bitmap ([REQ-RND-037](spec-architecture-rendering.md), [REQ-RND-038](spec-architecture-rendering.md)). Do not bitmap-upscale presentation-sized rasters onto 4K outputs. Do not full-frame 2× supersample then downsample audience/stage/preview slots ([REQ-RND-016](spec-architecture-rendering.md)). Slot brushes map 1:1 when surface pixels equal the visual ([REQ-RND-032](spec-architecture-rendering.md)).
- **REQ-WIN-013**: Live commands enqueue on `Channel<LiveCommand>`. The executor runs off the UI thread. Host apply of frames/players marshals to `DispatcherQueue` for apply only. Cue preparation runs on the thread pool and writes `IMemoryCache` prepared-cue entries with size costs.
- **REQ-WIN-014**: Media drawer cards materialize immediately from catalog/manifest read models (id, name, kind, availability, duration when known, type fallback artwork). Thumbnails are progressive property updates. Closing the drawer MUST NOT unload hot prepared cues, retained players, or thumbnail cache entries still in budget.
- **REQ-WIN-015**: Startup enumerates the managed media catalog, resolves stamps, schedules thumbnails, and warms likely cues independently of drawer visibility.
- **REQ-WIN-016**: Place operator UI in feature folders: `Features/Show/...`, `Features/Editor/...`, and the same pattern for Reflow, Themes, Output Setup, Settings. Adapters stay under `Adapters/` (rendering, media, display, files).
- **REQ-WIN-017**: View models hold host state only: selection, filters, pane sizes, dialogs, viewport, optimistic validation display. They MUST NOT own authoritative live layers, player position, Look matrices, or relink truth.
- **REQ-WIN-018**: Application DTOs and read models MUST be free of `ImageSource`, `Brush`, and `Visibility`. Host view models map those to XAML.
- **REQ-WIN-019**: Ship as packaged MSIX. Portable content and `MachineState/` live outside the install directory and survive app updates.
- **REQ-WIN-020**: Keyboard operation for Show deck, clears, transport, and take-live. Narrator-accessible names on clear actions, transport controls, and take-live (including Editor Show). Built-in WinUI controls preferred; custom cards need automation names/roles.
- **REQ-WIN-021**: Operator UI strings live in resource files / `.resw`. Portable documents are culture-invariant (JSON, ids, invariant numbers). Generated date/time display uses the runtime UI culture.
- **REQ-WIN-022**: Operator preview is an in-tree composition island on `ProgramOutputSurface`: a layout-participating `MirrorSurfaceView` painted with `XamlCompositionBrushBase` (`ScreenMirrorBrush`) bound to `GetScreenSurface(selectedScreenId)`. The card is sized to the selected screen’s `RenderSize` aspect and the composed frame fills the paint host (no shell `Canvas` overlay, no second letterbox inset inside the card). Preview-target switching changes which screen is mirrored, not which player is live. Audience/stage windows may still letterbox when the monitor aspect differs. Canonical compositor stays on the shell `ProgramRenderAnchor`. Leaving Show detaches the card fill without disposing `LayerStackHost`.
- **REQ-WIN-023**: Settings pages SHALL use Windows Community Toolkit `SettingsCard` / `SettingsExpander` and the Windows App SDK `FolderPicker`/`FileOpenPicker` (`Microsoft.Windows.Storage.Pickers` with `AppWindow.Id`). Folder pickers live in the host only (CON-WIN-001). Layout follows [REQ-ADM-078](spec-design-administration.md).
- **CON-WIN-001**: `ChurchPresenter.Application` MUST NOT reference `Microsoft.UI.*` (including Xaml, Windowing, Composition, Win2D host types).
- **CON-WIN-002**: No license, activation, or reporting chrome. No vendor-specific integrations.
- **CON-WIN-003**: Output windows MUST NOT read `.cpres` files, crawl the content root, compute Looks, or clear layers locally.
- **GUD-WIN-001**: Prefer stock WinUI + Fluent theme resources over custom chrome.
- **GUD-WIN-002**: Sibling shell routes use `SlideNavigationTransitionInfo` with `IsNavigationStackEnabled = false`.
- **PAT-WIN-001**: Native intent → `ICueDispatcher` or document service → runtime snapshot → host adapter apply.
- **PAT-WIN-002**: Thumbnail raster for the Show deck is orchestrated by application/host thumbnail services; `ItemsRepeater` getters MUST NOT start GPU raster.
- **SEC-WIN-001**: Packaged capabilities stay minimal. Prefer pickers for import/relink. Do not store secrets in portable packages.

## 4. Interfaces & Data Contracts

### 4.1 Command and query

```csharp
public interface ICueDispatcher
{
    Task DispatchAsync(LiveCommand command, CancellationToken cancellationToken = default);
}

public interface ILiveSessionQueryService
{
    LiveSessionQuerySnapshot Current { get; }
    event EventHandler<LiveSessionQuerySnapshot>? SnapshotChanged;
}

public sealed class ClearActionReadModel
{
    public required string Id { get; init; } // clear-layer-{OutputLayerKind} or group id
    public required string Label { get; init; }
    public required IReadOnlyList<OutputLayerKind> TargetLayers { get; init; }
    public bool IsActive { get; set; } // INPC on the host wrapper, not a new control
}
```

`LiveSessionQueryService` compares snapshots by live-content occupancy (looks, layer payload ids, clear groups). Equivalent occupancy snapshots are not raised. Transport position/duration for the three lanes (presentation/media files, audio files, announcements) is read from `IMediaTransportService` against the active `IMediaSlotBinding` clocks, not from the query snapshot.

### 4.2 Program render

```csharp
public interface IProgramRenderService
{
    void EnsureScreen(string screenId, Size renderSize);
    ICompositionSurface GetScreenSurface(string screenId);
    void SetPreviewScreen(string screenId); // brush swap, not re-compose
}
```

One compositor per `screenId` for process lifetime unless the logical screen is removed from topology.

### 4.3 Command bus

```csharp
public sealed class LiveCommandBus
{
    // Channel<LiveCommand> writer for all sources (Show, Editor Show, macros, shortcuts)
    // Single executor; DispatcherQueue.TryEnqueue only for HostAdapter.Apply
}
```

### 4.4 Feature layout (host)

```text
ChurchPresenter/
  Features/Show/
  Features/Editor/
  Features/Reflow/
  Features/Themes/
  Features/OutputSetup/
  Features/Settings/
  Adapters/Rendering/
  Adapters/Media/
  Adapters/Display/
  Hosting/          # navigation, ProgramRenderService, DI
```

### 4.5 Layer stack (apply order)

Host surfaces exist for every `OutputLayerKind` in `OutputLayerStack.BottomToTop`. Audio may be a non-visual slot (diagnostics only). Mask is a mask brush, not a sixth content card in the operator preview clear row unless a Look routes it as a clear target — default Show preview clears Slide and Media independently via `clear-layer-Slide` / `clear-layer-Media`.

### 4.6 Startup and shutdown

1. Initialize Windows App SDK for the packaged identity.
2. Build the host DI container and logging.
3. Create and activate `MainWindow` before long content audits so the operator always sees a window.
4. Bootstrap content root, registries, and runtime **asynchronously** after the shell exists. Do not enumerate displays, cameras, or the media catalog inside `MainWindow` constructors.
5. `ProgramRenderService.EnsureScreen` for each configured logical screen.
6. Start managed media catalog warmup (REQ-WIN-015) independent of the media drawer.
7. On `Window.Closed`: persist host layout to `MachineState/`, flush authoring if dirty, release native players, stop the command-bus executor.

### 4.7 Show host subsystems

| Subsystem | Host owns | Runtime owns |
|---|---|---|
| Sidebar | Tree, search, rename, drag/drop | Library/playlist registries |
| Slide deck | Cards, selection chrome vs live ring | Take-live via `ICueDispatcher`; live ring from query |
| Browse stack | Multi-presentation headers | Active presentation id |
| Media drawer | Card list from catalog DTO | Warmup, take-live, stamps |
| Preview / clears | In-tree preview card + clear chrome | Canonical surface + clear read models |
| Transport | Lane tabs and buttons | Per-lane transport snapshots |
| Show Controls | Timers/messages/props chrome | Support records + commands |

Selection chrome and live chrome are independent: a click that takes live MUST NOT be required to select the card.

### 4.8 Media catalog DTO (Application)

```csharp
public sealed class MediaCatalogCardDto
{
    public required string CueId { get; init; }
    public required string DisplayName { get; init; }
    public required string MediaKind { get; init; }
    public bool IsAvailable { get; init; }
    public TimeSpan? Duration { get; init; }
    public string? ThumbnailCacheKey { get; init; } // not ImageSource
}
```

The host view model maps `ThumbnailCacheKey` to an `ImageSource` on the UI thread after cache completion. Closing the drawer does not dispose DTOs or hot players.

### 4.9 Accessibility names

| Control | AutomationName |
|---|---|
| Take live | `Take live {slide or cue label}` |
| Editor Show | `Take live {slide label}` |
| Clear layer | `Clear {OutputLayerKind}` |
| Clear group | `Clear {group name}` |
| Transport play/pause | `{lane} play` / `{lane} pause` |

Keyboard: Tab/arrows through deck, sidebar, clears, and transport; Enter/Space invoke the focused command through `ICueDispatcher`.

### 4.10 Localization

Operator strings live in `Strings/en-US/Resources.resw` (additional cultures as added). Portable `.cpres` and support JSON are culture-invariant (invariant numbers, ISO timestamps in files). Generated date/time shown in the shell uses `CultureInfo.CurrentUICulture`.

### 4.11 Output window identity

```csharp
public sealed record OutputWindowBinding
{
    public required string ScreenId { get; init; }
    public required string EndpointId { get; init; }
    public RectInt32 BoundsPx { get; init; }
    public bool FullScreen { get; init; }
}
```

Display poll and `DisplayAreaWatcher` compare this tuple. Equal tuples skip `SetPresenter`, `Content` reattach, and `SetMediaPlayer`.

## 5. Acceptance Criteria

- **AC-WIN-001**: Given Show is open, When the operator switches to Editor and back, Then the same `ShowPage` instance is restored (`NavigationCacheMode.Required`) and live media continues on the canonical compositor.
- **AC-WIN-002**: Given a Show slide click, When take-live runs, Then the call stack goes through `ICueDispatcher` and never references `CuePipelineRuntime` from the page or view model.
- **AC-WIN-003**: Given a live Slide layer, When an equivalent snapshot is produced, Then clear buttons are not recreated and Narrator still sees the same automation identity.
- **AC-WIN-004**: Given fullscreen output on a mapped display, When the display poll fires with unchanged bounds, Then no `SetPresenter`, content reattach, or `SetMediaPlayer` occurs.
- **AC-WIN-005**: Given a looping media cue, When playback crosses the loop point, Then `MaxPlayedItemsToKeepOpen > 0` is set and the host does not seek to zero; gap matches a normal frame interval.
- **AC-WIN-006**: Given a media file in the catalog, When the drawer is closed at startup, Then a card still appears immediately when the drawer opens (manifest first, thumbnail later).
- **AC-WIN-007**: Given Application DTOs, When the Application project is compiled, Then it has no `Microsoft.UI` reference and no `ImageSource`/`Brush`/`Visibility` on contracts.
- **AC-WIN-008**: Given an opaque audience window with all layers cleared, When the operator looks at the output, Then the surface is black, not the Windows desktop.
- **AC-WIN-009**: Given take-live on a warm cue, When the command is dispatched, Then first composed frame on the active surface is targeted under ~50 ms (see [spec-architecture-file-access.md](spec-architecture-file-access.md)).
- **AC-WIN-010**: Given keyboard-only Show, When the operator tabs to a clear control and invokes it, Then the matching `ICueDispatcher` clear command runs and the automation name includes the layer or group label.
- **AC-WIN-011**: Given two logical screens, When the app is running, Then `ProgramRenderService` holds two compositors for process lifetime even if output windows are hidden.
- **AC-WIN-012**: Given a media-layer cue live on house, When operator preview is shown, Then pause/seek on transport moves both views (one player identity or frame fan-out).
- **AC-WIN-015**: Given video, audio, or announcement media playing, When `LiveSessionQueryService` occupancy is unchanged, Then the transport scrubber and time labels still advance from the selected lane’s player clock.
- **AC-WIN-013**: Given mask routed on a Look, When the audience frame applies, Then the mask is a `CompositionMaskBrush` on the composed tree, not a separate stacked content sprite treated as a take-live layer.
- **AC-WIN-014**: Given Feature folders, When an agent locates Show UI, Then it lives under `Features/Show/` and Editor UI under `Features/Editor/`.
- **AC-WIN-016**: Given Show is open with Show Controls visible, When operator preview is attached, Then the preview is a layout child of the output column card (not a shell overlay) and does not cover Show Controls. Switching the preview-target dropdown remirrors that screen’s `GetScreenSurface` into the same card.

## 6. Test Automation Strategy

- **Test levels**: Application unit tests for snapshot dedupe, clear-action ids, command shaping; host adapter tests with Moq for `DispatcherQueue`/player facades where possible; packaged UI via winapp CLI.
- **Frameworks**: xUnit, FluentAssertions, Moq. Never MSTest as the primary runner.
- **Host verification**: `pwsh -File scripts/windows/Stop-ChurchPresenter.ps1` then packaged build and `winapp run` (`Invoke-AgentE2EVerification.ps1`). Agents do not use F5, MCP `launch_app`, or a raw unpackaged exe; see [spec-process-verification.md](spec-process-verification.md).
- **WinApp MCP**: attach only for functional/crash flows after a fresh packaged launch; not for routine layout.
- **Named tests**: `LiveSessionQueryDedupeTests`, `ClearActionIdTests`, `CueDispatcherBoundaryTests`, `OutputWindowIdempotencyTests`, `MediaPlaybackListLoopTests`, `MediaCatalogCardDtoTests`, `ApplicationUiTypeHygieneTests`.
- **Coverage**: dispatcher-only live entry; query dedupe; idempotent display poll; first-frame gate; drawer cards without thumbnails; Application reference graph forbids `Microsoft.UI`; `MediaCatalogCardDto` has no `ImageSource`.
- **CI**: `dotnet test` on Core and App test projects; packaged build as the WinUI compile gate.

## 7. Rationale & Context

A three-project split keeps production semantics testable without spinning XAML. Caching Show preserves compositor and selection during tab switches; authoring pages stay transient so compositor CPU work can tear down. Stable clear-action ids and INPC avoid flicker that operators read as a false clear. One compositor per screen plus player-identity fan-out keeps preview and house aligned. MSIX with external content roots matches church machines that update the app without moving libraries.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: None. No streaming vendor, planning, or license services.

### Third-Party Services

- **SVC-001**: None.

### Infrastructure Dependencies

- **INF-001**: Windows 10 17763+; Windows App SDK / WinUI 3; MSIX identity for `winapp run`.
- **INF-002**: Displays enumerated via `DisplayArea` / `DisplayAreaWatcher`.

### Data Dependencies

- **DAT-001**: Live session snapshots and `OutputLayerKind` from Application.
- **DAT-002**: Media catalog read models from content services.

### Technology Platform Dependencies

- **PLT-001**: .NET 10 (`net10.0-windows` host TFM).
- **PLT-002**: WinUI 3, `Microsoft.UI.Windowing`, Windows.Media.Playback, Win2D, `System.Threading.Channels`, `Microsoft.Extensions.Caching.Memory`.

### Compliance Dependencies

- **COM-001**: Accessibility: programmatic name/role/state, keyboard, contrast via theme resources.

## 9. Examples & Edge Cases

```text
clear-layer-Slide
clear-layer-Media
clear-layer-Announcements
clear-layer-Messages
clear-layer-Props
clear-layer-LiveVideo
clear-layer-Audio
{clear-group-id}    // e.g. house "Clear All"
```

```csharp
// Forbidden in Features/Show/ShowPage.xaml.cs
_pipeline.TakeLive(slideId);

// Required
await _cueDispatcher.DispatchAsync(LiveCommand.TakeSlide(slideId, correlationId));
```

**Edge cases**

- Monitor unplug: keep logical screen; mark endpoint missing; do not delete portable Looks.
- Same-media retrigger: reuse player identity; still wait for first-frame gate if the source stamp changed.
- High-DPI preview: slide-only sharpen may re-raster at preview size; mixed media still mirrors canonical surface.
- Transient Editor leave: `NavigationTeardown` releases editor compositor; `ProgramRenderService` stays alive.
- Resource language change: UI strings update; `.cpres` JSON remains invariant.

## 10. Validation Criteria

1. Solution path and three-project split match REQ-WIN-001.
2. `dotnet list ChurchPresenter.Application.csproj reference` (and project file) shows no `Microsoft.UI`.
3. Navigation modes match REQ-WIN-003.
4. Static review / tests: no `CuePipelineRuntime` usage under `Features/`.
5. Clear ids follow `clear-layer-{OutputLayerKind}` or group id.
6. Packaged launch via winapp CLI succeeds; F5 is not used as the agent path.
7. Automation names exist on clear, transport, and take-live controls.

## 11. Related Specifications / Further Reading

- [spec-architecture-product-model.md](spec-architecture-product-model.md)
- [spec-architecture-runtime.md](spec-architecture-runtime.md)
- [spec-architecture-content.md](spec-architecture-content.md)
- [spec-architecture-file-access.md](spec-architecture-file-access.md)
- [spec-architecture-editor.md](spec-architecture-editor.md)
- [spec-design-authoring.md](spec-design-authoring.md)
- [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)
- [spec-design-import.md](spec-design-import.md)
