---
title: ChurchPresenter application domain models (runtime contract)
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-15
owner: ChurchPresenter
tags: [schema, data, domain, runtime, application]
---

# Introduction

This specification is the **shared in-memory/runtime contract** for ChurchPresenter. It is **not** a zip format. Agents MUST implement these enums and records in `ChurchPresenter.Application` (namespaces under `ChurchPresenter.Backend.*` unless noted). Native archives in sibling specs serialize a subset of this graph (camelCase JSON). This document is **target-state**: if current code has a smaller `LiveCommandSourceKind` (or other enums), agents MUST extend them to match this spec.

## 1. Purpose & Scope

**Audience:** agents implementing live pipeline, output, media, stage, overlays, and host adapters.

**In scope:** required enums; key fields on listed records; `IHostAdapter` method surface; mapping notes to native files.

**Out of scope:** ZIP layouts ([spec-schema-cpres-v1.md](spec-schema-cpres-v1.md) and siblings); WinUI viewmodels; foreign import ([spec-design-import.md](spec-design-import.md)).

**Assumption:** C# enum names are PascalCase. JSON uses camelCase property names and camelCase enum strings unless a sibling spec lists an explicit literal (`presentation`, `linked`, …).

## 2. Definitions

| Term | Definition |
|------|------------|
| Domain model | Immutable (or init-only) record/enum used across Application, not a DTO unique to one zip. |
| Live command | Operator or automation request that mutates the live session. |
| Prepared cue | Frozen render payload ready to take live on a layer. |
| Layer slot | Per-`OutputLayerKind` pipeline cell holding live vs source-newer state. |
| Look | Named matrix of audience screens × layer routes. |
| Provenance | Generic origin of content (`ContentProvenance`); no required vendor fields. |
| Host adapter | Native surface that applies frames/scenes; Application owns the contract. |

## 3. Requirements, Constraints & Guidelines

- **REQ-001**: Implement every enum in §4.1 with the **full value set** listed. Do not omit values because current code is smaller.
- **REQ-002**: `PlaylistItemKind` MUST be `Presentation`, `Media`, `Header`, `Placeholder`, `Cue`, `VideoStream`, `AudioStream` only. **No** `ExternalPlan`. JSON: `presentation` \| `media` \| `header` \| `placeholder` \| `cue` \| `videoStream` \| `audioStream`.
- **REQ-003**: `ContentProvenanceKind` MUST be `Manual`, `BibleGeneration`, `TextImport`, `PresentationImport`, `ProPresenterImport`, `PackageImport`. Remove vendor-specific required kinds.
- **REQ-004**: `ThemeBindingMode` MUST be `Linked` \| `Detached` (JSON `linked` \| `detached`).
- **REQ-005**: `MediaCueRole` MUST be `Foreground` \| `Background`. `OutputScreenKind` MUST be `Audience` \| `Stage`. `StageAudienceCommandMode` MUST be `StageOnly` \| `StageAndAudience`.
- **REQ-006**: Records in §4.2 MUST expose at least the listed key fields (agents MAY add non-serialized diagnostics).
- **REQ-007**: Host adapters MUST implement the methods in §4.3. Application MUST NOT call platform APIs that bypass these adapters for audience/stage/thumbnail/editor/reflow apply.
- **REQ-008**: `destinationLayerId` on playlist/library refs maps to `OutputLayerKind.Slide` or `Announcements`.
- **CON-001**: Machine-local endpoint `NativeId` is runtime-only; it MUST NOT be required in portable packages ([spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md)).
- **GUD-001**: Prefer records with `init` accessors; treat snapshots as immutable.
- **PAT-001**: Commands expand to `LiveAction` batches; adapters consume frames, not raw commands.

## 4. Interfaces & Data Contracts

### 4.1 Enums (target full sets)

| Enum | Values |
|------|--------|
| `OutputLayerKind` | `Audio`, `Messages`, `Props`, `Announcements`, `Slide`, `Media`, `LiveVideo`, `Mask` |
| `LiveCommandKind` | `SetLayerPayload`, `Clear`, `SetLook`, `SetStageLayout`, `SetOverlayState`, `SetTimerState`, `SetCaptureSessionState` |
| `LiveCommandSourceKind` | `Operator`, `Keyboard`, `HotKey`, `Midi`, `Osc`, `Remote`, `SlideAction`, `Macro`, `Timer`, `Automation`, `Playlist`, `Capture`, `Stage` |
| `LiveCommandTargetKind` | `Global`, `Screen`, `Layer`, `Endpoint` |
| `LiveActionKind` | `SetLayerPayload`, `ClearLayers`, `SetLook`, `SetStageLayout`, `SetOverlayState`, `SetTimerState`, `SetCaptureSessionState` |
| `CueKind` | `Slide`, `Media`, `Audio`, `Announcement`, `Message`, `Prop`, `Mask`, `LiveVideo`, `Overlay` |
| `ContentRefKind` | `Presentation`, `Slide`, `MediaAsset`, `MediaCue`, `AudioCue`, `Message`, `Prop`, `Mask`, `Theme` |
| `RenderIntent` | `Thumbnail`, `Editor`, `Preview`, `AudienceOutput`, `StagePreview`, `Export`, `Benchmark` |
| `RenderAlphaMode` | `Opaque`, `StraightAlpha`, `PremultipliedAlpha` |
| `RenderPayloadKind` | `None`, `Presentation`, `Image`, `Video`, `Audio`, `LiveVideo`, `Overlay`, `Mask` |
| `LayerClearState` | `None`, `Clearing`, `Cleared` |
| `PlaylistItemKind` | `Presentation`, `Media`, `Header`, `Placeholder`, `Cue`, `VideoStream`, `AudioStream` |
| `ContentProvenanceKind` | `Manual`, `BibleGeneration`, `TextImport`, `PresentationImport`, `ProPresenterImport`, `PackageImport` |
| `MediaCueRole` | `Foreground`, `Background` |
| `OutputScreenKind` | `Audience`, `Stage` |
| `OutputEndpointKind` | `LocalDisplay`, `Placeholder`, `Capture`, `Ndi`, `Sdi`, `Mirror` |
| `StageAudienceCommandMode` | `StageOnly`, `StageAndAudience` |
| `ThemeScopeKind` | `Slide`, `Presentation`, `Library`, `BibleGeneration`, `LookVariant` |
| `ThemeBindingMode` | `Linked`, `Detached` |

`LiveCommandSourceKind` **target** includes Keyboard, HotKey, Midi, Osc, Timer, Playlist, Capture, Stage in addition to Operator, SlideAction, Macro, Automation, Remote. Agents MUST extend the enum; do not keep a five-value subset.

### 4.2 Records (key fields)

**LiveCommand:** `Id` (Guid), `Kind`, `Source`, `Target`, `Payload`, `Transition`, `Look`, `Clear`, `StageLayoutId`, `DeliveryMode`, `Overlay`, `Timer`, `CaptureSession`, `CorrelationId`.

**LiveCommandSource:** `Kind`, `Id`, `Actor`.

**LiveCommandTarget:** `Kind`, `Id`, `LayerKind`.

**CueRequest:** `CueKind`, `Layer`, `ContentRef`, `RoutingHash`, `Overrides`.

**PreparedCue** (pipeline; aka prepared cue record): `Layer`, `ContentRef`, `ResourceStamp`, `Payload`, `Transition`, `RetainedResources`, `SizeCostBytes`, `PreparedAt`.

**LayerSlot:** `Kind`, `PreparedCue`, `SourceLineage`, `IsSourceNewerThanLive`, `State`, `EnterTimestamp`, `Transition`, `ClearOverride`, `PriorPayload`.

**LiveSessionSnapshot:** `SessionState`, `LayerSlots` (all `OutputLayerKind` keys), `Version`, `ActiveLookId`.

**OutputScreen:** `Id`, `Name`, `Kind`, `RenderSize`, `AlphaMode`.

**OutputEndpoint:** `Id`, `Name`, `Kind`, `Capabilities`, `Health`, `NativeId` (runtime-only).

**ScreenMapping:** `ScreenId`, `EndpointIds`.

**LookPreset:** `Id`, `Name`, `ScreenRoutes` (matrix: per screen, per-layer `LayerRoute`), `ClearGroups`.

**MediaAsset:** `AssetId`, `DisplayName`, `Kind`, `StoragePolicy`, `OriginalSourcePath`, `ResolvedPath`, `Availability`, `DefaultCue`.

**MediaCue:** `CueId`, `AssetId`, `DisplayName`, `OwnerReferenceId`, `Overrides` (includes `Role` Foreground/Background).

**AudioAsset:** `AssetId`, `DisplayName`, `StoragePolicy`, `OriginalSourcePath`, `ResolvedPath`, `Availability`, `DefaultCue`, `Duration`, `SampleRate`, `Channels`.

**AudioCue:** `CueId`, `AssetId`, `DisplayName`, `OwnerReferenceId`, `Overrides` (default role Foreground).

**StageLayout:** `Id`, `Name`, `Elements`.

**StageLayoutElement:** `Id`, `Kind`, `SourceId`, `Label`, `StaticText`, `VisibleWhenActive`, `Properties`.

**StageDataProvider** (`IStageDataProvider`): `CanResolve(StageLayoutElement)`, `Resolve(StageDataRequest) → StageDataResult`.

**ClearGroup:** `Id`, `Name`, `Layers`.

**TimerSnapshot:** `Id`, `Name`, `Kind`, `Status`, `Elapsed`, `Remaining`, `DisplayValue`, `IsOverrun`, `ActiveColor`.

**OverlayContentState:** `Id`, `Name`, `Kind`, `IsVisible`, `Text`, `Payload`, `Tokens` (messages/props and other overlays).

**ContentProvenance:** `Kind`, `SourceSystem`, `SourceId`, `SourceContext`, `CanRefreshFromSource`, `PreserveLocalEdits`.

**RenderProfile:** `Intent`, `TargetPixelSize`, `ContentPixelSize`, `DisplayScale`, `VectorSupersampleFactor` (audience/stage/preview default **1**, clamped; thumbnail MAY be 2), `FitMode`, `ResourceStamp`. Last-mile vector raster is destination `ContentPixelSize` pixels. Editor `TargetPixelSize` is the **visible tile** (artboard ∩ viewport) × rasterization scale ([REQ-RND-037](spec-architecture-rendering.md)). Cache key includes destination density + stamp ([spec-architecture-rendering.md](spec-architecture-rendering.md) REQ-RND-002, REQ-RND-016). `LastMileRasterBudget` locks 4K destination BGRA at 33,177,600 bytes vs prohibited 2× at 132,710,400 bytes.

**SlideScene:** `Id`, `Version`, `PresentationId`, `PresentationPath`, `SlideId`, `ArrangementInstanceKey`, `RenderSize`, `Background`, `Nodes`, `Dependencies`.

**ScenePaintClass:** `StaticVector`, `CachedRaster`, `LiveSurface`, `DynamicGlyphs`.

**SlideSceneNode:** `Id`, `Name`, `Kind`, `SourceReference`, `ZOrder`, `Transform`, `IsVisible`, `IsLocked`, `PaintClass`, `BlendMode` (`BlendModeKind` enum), `Fills`, `Strokes`, `Shadow`, `Feather` (derived kinds: Text, Shape, RasterImage, Media, LiveVideo, Web, Vector, Group, DynamicText). Paint contracts: [spec-architecture-slide-objects.md](spec-architecture-slide-objects.md).

### 4.3 HostAdapter methods

```
IHostAdapter:
  event HostHealthRaised
  EnsureSurfacesAsync(ScreenConfiguration, CancellationToken)
  ShutdownAsync(string reason, CancellationToken)

IAudienceHostAdapter : IHostAdapter
  ApplyFrameAsync(AudienceRenderFrame, CancellationToken)
  BindMediaSlotAsync(LayerSlotId, RenderPayloadDescriptor, CancellationToken) → IMediaSlotBinding?

IStageHostAdapter : IHostAdapter
  ApplyFrameAsync(StageRenderFrame, CancellationToken)

IThumbnailHostAdapter : IHostAdapter
  ApplySceneAsync(SlideScene, CancellationToken)

IEditorHostAdapter : IHostAdapter
  ApplySceneAsync(SlideScene, EditorHostOptions, CancellationToken)

IReflowPreviewHostAdapter : IHostAdapter
  ApplySceneAsync(SlideScene, CancellationToken)
```

`LayerSlotId` is `(ScreenId, OutputLayerKind)`.

## 5. Acceptance Criteria

- **AC-001**: Given compilation of `LiveCommandSourceKind`, when inspected, then all thirteen target values exist and existing sources (`Operator`, `SlideAction`, `Macro`, `Automation`, `Remote`) remain.
- **AC-002**: Given `PlaylistItemKind`, when serialized to playlist JSON, then `kind` is one of `presentation|media|header|placeholder|cue|videoStream|audioStream` and `ExternalPlan` does not compile.
- **AC-003**: Given `ContentProvenanceKind`, when a document is saved, then JSON `provenance.kind` is one of the six camelCase values in [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md).
- **AC-004**: Given `LiveSessionSnapshot.CreateEmpty()`, then `LayerSlots` contains every `OutputLayerKind`.
- **AC-005**: Given a `LookPreset` with two audience screens, when `ResolveRoute` is called, then the matrix returns per-layer enablement without requiring `NativeId`.
- **AC-006**: Given `StageAudienceCommandMode.StageOnly`, when a stage layout command is executed, then audience layer payloads are not mutated.
- **AC-007**: Given `IAudienceHostAdapter`, when a media payload is applied, then `BindMediaSlotAsync` is used rather than constructing players in the viewmodel.
- **AC-008**: Given `ThemeBindingMode.Detached`, when the theme library updates, then linked presentations refresh and detached ones do not.

## 6. Test Automation Strategy

- **Test levels**: unit tests per enum/record invariant; pipeline tests for command → slot → snapshot; host adapter tests with fakes.
- **Frameworks**: xUnit + FluentAssertions. No MSTest.
- **Test data**: in-memory records; do not require zip I/O except when asserting archive mapping in sibling-spec tests.
- **CI**: `ChurchPresenter.App.Tests` for Application/Backend types.
- **Coverage**: every enum in §4.1 referenced by at least one test; playlist discriminator tests; provenance kind tests; empty snapshot layer completeness; StageOnly vs StageAndAudience.
- **Performance**: snapshot updates MUST copy dictionaries immutably (no live mutation of published snapshots).

## 7. Rationale & Context

Zip specs describe bytes on disk; this spec describes the graph the app runs. A complete `LiveCommandSourceKind` lets audit, remote, MIDI, and timers share one executor. Playlist kinds without `externalPlan` keep native operational playlists independent of vendor plan APIs. Generic provenance replaces required vendor fields so documents remain valid offline. Host adapters isolate WinUI/composition from cue preparation.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: None for the in-memory contract. Hosts bind screens to local displays at runtime.

### Third-Party Services

- **SVC-001**: None required. `ProPresenterImport` provenance is a **kind label** only.

### Infrastructure Dependencies

- **INF-001**: Application project `ChurchPresenter.Application`; Core used only when persisting `.cpres`.

### Data Dependencies

- **DAT-001**: Persistence mapping: presentations → [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md); libraries → [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md); playlists → [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md); Looks/screens → [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md).

### Technology Platform Dependencies

- **PLT-001**: .NET records/enums; JSON camelCase when crossing the file boundary.

### Compliance Dependencies

- **COM-001**: `Actor` / correlation ids support audit; do not store credentials on these records.

## 9. Examples & Edge Cases

```csharp
public enum LiveCommandSourceKind
{
    Operator, Keyboard, HotKey, Midi, Osc, Remote,
    SlideAction, Macro, Timer, Automation, Playlist, Capture, Stage,
}

public enum PlaylistItemKind { Presentation, Media, Header, Placeholder, Cue, VideoStream, AudioStream }

public enum ContentProvenanceKind
{
    Manual, BibleGeneration, TextImport, PresentationImport, ProPresenterImport, PackageImport,
}

public sealed record ContentProvenance
{
    public ContentProvenanceKind Kind { get; init; } = ContentProvenanceKind.Manual;
    public string SourceSystem { get; init; } = "manual";
    public string? SourceId { get; init; }
    public string? SourceContext { get; init; }
    public bool CanRefreshFromSource { get; init; }
    public bool PreserveLocalEdits { get; init; } = true;
}

public sealed record LiveCommand
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public LiveCommandKind Kind { get; init; }
    public LiveCommandSource Source { get; init; } = new();
    public LiveCommandTarget Target { get; init; } = new();
    public RenderPayloadDescriptor? Payload { get; init; }
    public LookPreset? Look { get; init; }
    public ClearCommand? Clear { get; init; }
    public string? StageLayoutId { get; init; }
    public StageAudienceCommandMode DeliveryMode { get; init; } = StageAudienceCommandMode.StageAndAudience;
    public OverlayContentState? Overlay { get; init; }
    public TimerSnapshot? Timer { get; init; }
    public string? CorrelationId { get; init; }
}

public sealed record LookPreset
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public IReadOnlyList<ScreenLayerRouting> ScreenRoutes { get; init; } = [];
    public IReadOnlyList<ClearGroup> ClearGroups { get; init; } = [];
}
```

JSON fragment mapping playlist + provenance:

```json
{
  "kind": "presentation",
  "destinationLayerId": "Slide",
  "arrangementId": "arr-double-chorus",
  "provenance": {
    "kind": "bibleGeneration",
    "sourceSystem": "bible",
    "sourceId": "John.3.16",
    "canRefreshFromSource": true,
    "preserveLocalEdits": true
  }
}
```

**Edge cases:** unknown JSON `kind` on playlist items fails closed. Legacy `SongSelectImport` provenance values migrate to `packageImport` or `textImport` on read, then save as canonical kinds. `OutputEndpoint.NativeId` null is valid (placeholder). `LayerClearState.Clearing` is transient; snapshots published to UI SHOULD already be `Cleared` or `None` after the command completes. `RenderIntent.Benchmark` MUST NOT be persisted in `.cpres`. Empty `LookPreset.ScreenRoutes` means all layers enabled for a requested screen.

## 10. Validation Criteria

1. All §4.1 enums exist with the listed values; `PlaylistItemKind` and `ContentProvenanceKind` match sibling zip specs.
2. `LiveSessionSnapshot` always has a slot per `OutputLayerKind`.
3. Host adapter interfaces include every method in §4.3.
4. No required vendor-specific fields on `ContentProvenance`.
5. `ThemeBindingMode` has exactly Linked and Detached.
6. Unit tests use xUnit + FluentAssertions and fail if `ExternalPlan` is reintroduced.
7. Portable packages never require `NativeId` to load Looks or screens.

## 11. Related Specifications / Further Reading

- [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)
- [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md)
- [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md)
- [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md)
- [spec-design-import.md](spec-design-import.md)
