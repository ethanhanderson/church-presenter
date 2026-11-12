---
title: Content, Media, Support, and Package Architecture
version: 1.3
date_created: 2026-08-30
last_updated: 2026-09-17
owner: ChurchPresenter
tags:
  - architecture
  - content
  - packages
  - media
---

# Introduction

This specification defines the target content graph for ChurchPresenter: portable church records versus machine-local bindings, library ownership of presentations, playlist occurrences, media/audio cue libraries, production support records, native packages, previewable sync/migration, and graph-safe mutation. Coding agents implement these contracts in `ChurchPresenter.Core` and `ChurchPresenter.Application` for the WinUI 3 / .NET 10 host. Native `.cpres`, `.cplibrary`, `.cpplaylist`, and `.cpsupport` formats are fully featured product documents. Third-party files (plain text, PowerPoint, ProPresenter) are one-way imports only; conversion rules live in [spec-design-import.md](spec-design-import.md).

## 1. Purpose & Scope

**Audience:** coding agents implementing persistence, catalogs, packages, and invalidation.

**In scope:** content-root layout; library/playlist/presentation/theme/media/support graphs; `ContentChangeBus`; package export/import preview; sync/migration preview; graph-safe deletes; autosave invalidation without live-slot replacement.

**Out of scope:** WinUI chrome ([spec-architecture-winui-host.md](spec-architecture-winui-host.md)); cache tiers and relink ([spec-architecture-file-access.md](spec-architecture-file-access.md)); Editor mutations ([spec-architecture-editor.md](spec-architecture-editor.md)); live routing (runtime); one-way import parsers ([spec-design-import.md](spec-design-import.md)).

**Assumptions:** one content root per operator workspace; live payloads stay frozen until an explicit retake, clear, or refresh; no licensing.

## 2. Definitions

| Term | Definition |
|---|---|
| Content root | Operator-chosen directory that holds `Libraries/`, `Playlists/`, `Presentations/`, `Themes/`, `Media/`, `Support/`, `Configurations/`, `Packages/`, `Audits/`, and `MachineState/`. |
| Portable content | Records that describe how a church runs services and that travel in packages/sync. |
| Machine-local binding | Per-computer realization: display ids, endpoints, caches, relink roots, recents. Stored under `MachineState/` and never packaged by default. |
| Library-owned presentation | A `.cpres` whose catalog owner is exactly one library. |
| Playlist occurrence | One playlist row referencing a presentation or media cue. Occurrences are independent; duplicates are valid. |
| MediaAsset / AudioAsset | Durable file identity, hash, path, storage policy, missing/relink state. |
| MediaCue / AudioCue | Usage of an asset: in/out, rate, loop, crop, volume, routing, role. The same asset may back many cues. |
| Media Bin / Audio Bin | Cue libraries (folders, order, trigger metadata), not file-system browsers. |
| Resource stamp | Identity tuple used for invalidation; see [spec-architecture-file-access.md](spec-architecture-file-access.md). |
| `OutputLayerKind` | Fixed output-layer identity (Slide, Media, Audio, …). Never named `LayerKind`. |
| `PackageCopyRequirement` | Preview row describing a copy that import will perform before any write. |
| Provenance | `ContentProvenanceKind` answering origin and whether regeneration is allowed. |

## 3. Requirements, Constraints & Guidelines

- **REQ-CNT-001**: Separate portable content from machine-local bindings in storage, packages, sync, settings, diagnostics, and recovery. `MachineState/` MUST NOT appear in portable exports unless the operator explicitly requests a machine-binding export.
- **REQ-CNT-002**: Layout the content root as `Libraries/`, `Playlists/`, `Presentations/`, `Themes/`, `Media/`, `Support/`, `Configurations/`, `Packages/`, `Audits/`, `MachineState/`. Themes persist as `Themes/{themeId}.json` plus `Themes/Index.json` (never under Documents/Themes).
- **REQ-CNT-003**: A presentation is owned by exactly one library. Copying SHALL create a new `presentationId` and a new presentation folder (new ownership). Moving SHALL transfer ownership without changing `presentationId`. Deleting a library-owned presentation is destructive.
- **REQ-CNT-004**: Playlist items SHALL be only `PresentationReference`, `MediaReference`, `Header`, `Placeholder`. Duplicate occurrences of the same presentation are valid. Deleting a playlist item MUST NOT delete the presentation file.
- **REQ-CNT-005**: Playlist templates expand into a new playlist whose items receive new occurrence identities. Template item ids MUST NOT be reused on the expanded playlist.
- **REQ-CNT-006**: Destructive library-presentation delete MUST be graph-safe: update library catalogs, playlist occurrences (convert dangling refs to `Placeholder` retaining display title, or remove the occurrence per operator choice in the confirm preview), prepared-cue keys, thumbnails, render caches, recents, selection/live-state references, package manifests, and audit indexes. Deleting a library SHALL delete owned presentations through the same process.
- **REQ-CNT-007**: `IContentChangeBus` SHALL publish typed events `PresentationChanged(presentationId, version, scope)`, `ThemeChanged(themeId, version)`, `MediaAssetChanged(assetId, stamp, reason)`, `MediaCueChanged(cueId, version)`, `SupportRecordChanged(kind, id, version)`, and `LookOrScreenConfigChanged(id, version)`. Consumers compare stamps and drop stale work. Events MUST NEVER auto-replace live layer slots.
- **REQ-CNT-008**: Prepared-cue source cache keys SHALL include `(ContentRef, OutputLayerKind, ResourceStamp)`. Invalidation refreshes source cues, thumbnails, and previews only. `ReplaceLayerPayload` is command-driven, never emitted by the content coordinator.
- **REQ-CNT-009**: Distinguish `MediaAsset`/`AudioAsset` from `MediaCue`/`AudioCue`. Media Bin and Audio Bin are cue systems: folders, playlists, cue order, availability, and thumbnails. Native UI MUST NOT present them as raw folder listings.
- **REQ-CNT-010**: Support records are first-class portable items: Looks, logical screens, stage layouts, clear groups, timers, messages, props, macros, masks, labels. `Clear All` is a configured clear group (id, name, target layers, timeline-stop), not a hardcoded command.
- **REQ-CNT-011**: Native packages: `.cpres` `bundleMode: document` (metadata, no binaries) and `bundleMode: bundle` (embedded `media/`, `fonts/`, optional `themes/`); `.cplibrary` (catalog + owned presentations); `.cpplaylist` (structure + referenced presentations; `includeMedia` controls binaries); `.cpsupport` (Looks, screens, stage layouts, clear groups, timers, messages, props, macros, shared defaults). Library import creates a new library id and remaps into `Presentations/`. Playlist import creates a new playlist; presentations copy to `Presentations/` without automatic library membership.
- **REQ-CNT-012**: Import preview MUST list every `PackageCopyRequirement` (`CopyPresentationBundle`, `CopyEmbeddedMediaPayload`, `CopyEmbeddedFontPayload`, `CopyReferencedMediaPayload`) before writing. Destructive replace (`AllowDestructiveReplace`) MUST require operator confirmation. Preview states: add, replace, merge, newer, older, unchanged, conflict, missing-dependency.
- **REQ-CNT-013**: Sync and migration MUST offer previewable **replace** and **merge**. Apply last-write-wins on confirmed apply unless a later spec defines three-way merge. Silent delete is forbidden; every delete/replace row needs operator confirm.
- **REQ-CNT-014**: `ContentProvenanceKind` SHALL be exactly `Manual`, `BibleGeneration`, `TextImport`, `PresentationImport`, `ProPresenterImport`, `PackageImport`. Provenance records `SourceSystem`, `SourceId`, `CanRefreshFromSource` (true only for `BibleGeneration` regeneration), and `PreserveLocalEdits`.
- **REQ-CNT-015**: Native formats are the write formats. Text, `.pptx`, and ProPresenter files are imported once into `.cpres` (see [spec-design-import.md](spec-design-import.md)). The app MUST NOT preserve those shapes as a second write path.
- **REQ-CNT-016**: Successful document/theme/support saves publish the matching change-bus event and MUST NOT replace live payloads.
- **REQ-CNT-017**: Implement format I/O in `ChurchPresenter.Core/Cpres` and `CpresDocumentService`; presentation project load/save in `PresentationProjectService`; library/playlist packages in `CollectionPackageService`; support packages in `SupportPackageService`. Daily presentation writes SHALL target unpacked JSON folders; `.cpres` ZIP is produced only for export/import packages.
- **REQ-CNT-020**: `IContentRootWatcher` SHALL watch the portable content root (`Presentations/`, `Playlists/`, `Themes/`, `Media/Index.json`, `Configurations/`, `ChurchPresenter.Content.json`) and publish matching `IContentChangeBus` events for external edits. Watcher events MUST NOT auto-replace live layer slots. In-app saves MAY suppress duplicate watcher notifications for the same path. Editor reload from disk MUST respect dirty state. External catalog reloads MUST read registries without rewriting them and MUST NOT re-enter a `CatalogRefreshed` feedback loop.
- **REQ-CNT-018**: Default content-root resolution SHALL survive Windows Documents Known Folder redirect (OneDrive). When `ContentRootBinding` is unset, the host SHALL compare the Known Folder `Documents\Church Presenter` with `%USERPROFILE%\Documents\Church Presenter` when those paths differ. It SHALL open the root whose `Libraries/Index.json` and `Playlists/Index.json` have more entries, persist that path as `MachineState/ContentRootBinding.json` when it is not the Known Folder default, and SHALL NOT leave Show on an empty sibling root that bootstrap just created.
- **REQ-CNT-019**: The operator SHALL be able to choose the content root with the Windows folder picker. The chosen path MAY be a local disk, USB, SMB share, or a cloud client folder already on the PC. Binding persists in `MachineState/ContentRootBinding.json` as that path even when it equals the first-install Documents starter. ChurchPresenter SHALL NOT offer a revert-to-starter control. ChurchPresenter SHALL NOT implement a vendor cloud SDK or a git remote.
- **CON-CNT-001**: `ChurchPresenter.Application` MUST NOT reference `Microsoft.UI.*`.
- **CON-CNT-002**: Do not add `ExternalPlanReference` or license/activation records.
- **CON-CNT-003**: Packages MUST NOT embed credentials, tokens, or machine display ids.
- **CON-CNT-004**: Treat imported ZIP archives as untrusted (zip-slip prevention, max entry count/size). Details in [spec-architecture-file-access.md](spec-architecture-file-access.md).
- **GUD-CNT-001**: On-disk folder names may be human titles; stable ids live in JSON manifests, not file names.
- **GUD-CNT-002**: Cleanup unused-media previews MUST traverse the full graph (presentations, cues, bins, props, messages, macros, masks, packages) and explain why each candidate is unused.
- **PAT-CNT-001**: Hosts collect intent; document/package services mutate the graph; the change bus notifies caches; only `ICueDispatcher` mutates live slots.
- **SEC-CNT-001**: Reject package entries whose decoded path escapes the extract root. Do not execute or deserialize unexpected entry types from import ZIPs.

## 4. Interfaces & Data Contracts

### 4.1 Content-root folders

| Folder | Portable? | Contents |
|---|---|---|
| `Libraries/` | Yes | `{Name}/Library.json` catalogs of owned presentation paths |
| `Playlists/` | Yes | `{Name}/Playlist.json` occurrence lists |
| `Presentations/` | Yes | `{Title}/` folder with `manifest.json`, `slides.json`, `arrangement.json` (daily store). `.cpres` ZIP is the portable package only. |
| `Themes/` | Yes | `{themeId}.json`, `Index.json` |
| `Media/` | Mixed | Managed media payloads + cue manifests; referenced files may live outside |
| `Support/` | Yes | Looks, screens, stage, clears, timers, messages, props, macros, masks, labels |
| `Configurations/` | Yes (shared) | `Editor.json` and other operator-shared defaults |
| `Packages/` | Staging | Export/import working copies |
| `Audits/` | Portable diagnostics | Content-health reports (no secrets) |
| `MachineState/` | No | Endpoint bindings, caches, relink roots, recents |

### 4.2 Enums (canonical)

```csharp
public enum ContentProvenanceKind
{
    Manual, BibleGeneration, TextImport,
    PresentationImport, ProPresenterImport, PackageImport
}

public enum PlaylistItemKind
{
    PresentationReference, MediaReference, Header, Placeholder, Cue, VideoStream, AudioStream
}

public enum PackageCopyRequirementKind
{
    None, CopyPresentationBundle, CopyEmbeddedMediaPayload,
    CopyEmbeddedFontPayload, CopyReferencedMediaPayload
}
```

### 4.3 Change bus

```csharp
public interface IContentChangeBus
{
    event EventHandler<ContentChangeEvent>? Changed;
    void Publish(ContentChangeEvent change);
}

public sealed record ContentChangeEvent
{
    public ContentChangeKind Kind { get; init; } // the six kinds in REQ-CNT-007
    public string? SubjectId { get; init; }
    public string? Scope { get; init; }
    public ContentResourceStamp? Stamp { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
}
```

### 4.4 Package preview

```csharp
public sealed class PackageCopyRequirement
{
    public PackageCopyRequirementKind Kind { get; init; }
    public string SourcePath { get; init; }
    public string DestinationPath { get; init; }
    public long? ByteSize { get; init; }
    public string Message { get; init; }
}

public interface ICollectionPackageService
{
    Task<CollectionPackagePreview> PreviewImportAsync(string packagePath, CancellationToken ct);
    Task ImportAsync(string packagePath, CollectionPackageImportOptions options, CancellationToken ct);
    Task ExportLibraryAsync(string libraryId, string destinationPath, CollectionPackageExportOptions options, CancellationToken ct);
    Task ExportPlaylistAsync(string playlistId, string destinationPath, CollectionPackageExportOptions options, CancellationToken ct);
}

public interface ISupportPackageService
{
    Task<SupportPackagePreview> PreviewImportAsync(string packagePath, CancellationToken ct);
    Task ImportAsync(string packagePath, SupportPackageImportOptions options, CancellationToken ct);
}
```

`CollectionPackageImportOptions.AllowDestructiveReplace` defaults to `false`. Import MUST throw or return a cancelled result if destructive rows exist and confirmation was not granted.

### 4.5 Contained presentation (any package)

A contained `.cpres` MUST include stable `presentationId`, title, timestamps, provenance, full slide scene graph, arrangement/group graph, transitions, actions, notes, theme bindings, `manifest.media[]` / `manifest.fonts[]` with hashes, and binaries when `bundleMode` is `bundle`.

### 4.6 Playlist occurrence contract

```csharp
public abstract record PlaylistItem
{
    public required string OccurrenceId { get; init; }
    public abstract PlaylistItemKind Kind { get; }
    public bool IsStructural => Kind is PlaylistItemKind.Header or PlaylistItemKind.Placeholder;
    public bool IsExecutable => Kind is PlaylistItemKind.PresentationReference or PlaylistItemKind.MediaReference
        or PlaylistItemKind.Cue or PlaylistItemKind.VideoStream or PlaylistItemKind.AudioStream;
}

public sealed record PresentationReferenceItem : PlaylistItem
{
    public override PlaylistItemKind Kind => PlaylistItemKind.PresentationReference;
    public required string PresentationId { get; init; }
    public string? ArrangementId { get; init; }
    public OutputLayerKind? DestinationLayer { get; init; }
}

public sealed record MediaReferenceItem : PlaylistItem
{
    public override PlaylistItemKind Kind => PlaylistItemKind.MediaReference;
    public required string CueId { get; init; }
}
```

There is no `ExternalPlanReference` type. Headers and placeholders are non-executable. Duplicate `PresentationReference` rows MUST use distinct `OccurrenceId` values.

### 4.7 Graph-safe delete sequence

1. Build a preview: owned `.cpres` path, playlist occurrences, recents, thumbnail/prepared-cue keys, package membership.
2. Require operator confirmation for destructive rows.
3. Remove the presentation from the owning library catalog.
4. Rewrite playlist occurrences: convert to `Placeholder` (keep display title) or delete the row per the confirmed preview.
5. Delete the `.cpres` file. Do not delete shared managed media unless a separate cleanup preview listed those assets as unused.
6. Publish `PresentationChanged` with `Scope = Deleted`.
7. Drop source cache keys. Do not clear or replace live layer slots.

Deleting a library runs this sequence for every owned presentation, then removes the library folder.

### 4.8 Support records and Clear All

```csharp
public enum SupportRecordKind
{
    Look, LogicalScreen, StageLayout, ClearGroup,
    Timer, Message, Prop, Macro, Mask, Label
}

public sealed class ClearGroupRecord
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public IReadOnlyList<OutputLayerKind> TargetLayers { get; init; } = [];
    public bool StopTimelines { get; init; }
    public bool IsDefaultClearAll { get; init; }
}
```

House **Clear All** is the clear group with `IsDefaultClearAll`. Runtime clear commands target that id, not a hardcoded layer list in WinUI.

### 4.9 Media Bin and Audio Bin on disk

```text
Media/Index.json              # folders, cue order, bin kind
Media/Cues/{cueId}.json       # MediaCue / AudioCue overrides
Media/Assets/{assetId}/       # managed payload or pointer JSON for referenced files
```

The Show media drawer and Audio Bin UI query this graph. They MUST NOT list arbitrary files from a user folder as if the folder were the bin.

### 4.10 Sync and migration preview

```csharp
public enum SyncPreviewRowKind
{
    Add, Replace, Merge, Newer, Older, Unchanged, Conflict, MissingDependency, Delete
}

public interface IContentSyncService
{
    Task<SyncPreview> PreviewReplaceAsync(string incomingRoot, CancellationToken ct);
    Task<SyncPreview> PreviewMergeAsync(string incomingRoot, CancellationToken ct);
    Task ApplyAsync(SyncPreview preview, bool operatorConfirmed, CancellationToken ct);
}
```

Confirmed apply uses last-write-wins for conflicting documents unless a later spec defines three-way merge. `Delete` rows never apply without `operatorConfirmed == true`. MachineState is excluded from portable sync snapshots.

## 5. Acceptance Criteria

- **AC-CNT-001**: Given a library-owned presentation referenced twice in a playlist, When the operator deletes one playlist item, Then the `.cpres` and the other occurrence remain.
- **AC-CNT-002**: Given a library-owned presentation on disk, When the operator copies it, Then a new `presentationId` and new file exist, and the source library still owns the original.
- **AC-CNT-003**: Given a presentation referenced by playlists, When the operator deletes it from the library and confirms, Then playlist refs are updated, thumbnails/caches for that id are dropped, and live slots that still show the old payload are unchanged until retake/clear.
- **AC-CNT-004**: Given a playlist template, When the operator instantiates it, Then every expanded item has a new occurrence id.
- **AC-CNT-005**: Given an edit to a live slide's text, When autosave commits, Then `PresentationChanged` fires, deck thumbnails refresh, and the Slide layer keeps the frozen payload.
- **AC-CNT-006**: Given a `.cplibrary` import, When preview runs, Then every presentation bundle and embedded media/font copy appears as `PackageCopyRequirement` before any write.
- **AC-CNT-007**: Given a destructive replace preview, When the operator does not confirm, Then no destination file is replaced or deleted.
- **AC-CNT-008**: Given `Clear All`, When support config is read, Then it resolves to a clear-group record, not a special-cased command name in the runtime.
- **AC-CNT-009**: Given a media asset used by two cues with different in/out points, When one cue is edited, Then `MediaCueChanged` fires for that cue only and the other cue's overrides remain.
- **AC-CNT-010**: Given a ZIP whose entry path contains `../`, When import preview or extract runs, Then the package is rejected and no file is written outside the extract root.
- **AC-CNT-011**: Given a playlist JSON that contains `ExternalPlanReference`, When the document is loaded, Then the reader rejects or strips that item and never persists the kind on save.
- **AC-CNT-012**: Given a theme save, When `ThemeLibraryService.SaveAsync` completes, Then `{contentRoot}/Themes/{themeId}.json` and `Themes/Index.json` exist and `ThemeChanged` is published.
- **AC-CNT-013**: Given sync preview with a delete row, When apply runs without confirmation, Then the destination file still exists.
- **AC-CNT-014**: Given two cues sharing one `MediaAsset`, When the asset is relinked, Then `MediaAssetChanged` fires once and both cues resolve the new stamp for **future** prepares.
- **AC-CNT-015**: Given `%USERPROFILE%\Documents\Church Presenter` with library/playlist index entries and an empty Known Folder `Documents\Church Presenter`, When the app starts with no `ContentRootBinding`, Then Show loads the populated root and persists that binding (REQ-CNT-018).
- **AC-CNT-016**: Given Settings → Library, When the operator picks a folder and confirms, Then `ContentRootBinding` stores that path (including when it is the Documents starter) and Show catalogs load from it. Settings SHALL NOT show a Default or Reset control (REQ-CNT-019).

## 6. Test Automation Strategy

- **Test levels**: Core (ZIP/document round-trip, zip-slip); Application (ownership, graph-safe delete, package preview, change-bus isolation from live slots); Host UI (confirm dialogs) via winapp CLI only.
- **Frameworks**: xUnit, FluentAssertions, Moq. Test projects: `tests/ChurchPresenter.Core.Tests`, `tests/ChurchPresenter.App.Tests`.
- **Host UI**: `pwsh -File scripts/windows/Invoke-AgentE2EVerification.ps1`. Never Visual Studio F5, `dotnet run` on the WinUI project, or unpackaged `ChurchPresenter.exe`.
- **Test data**: temp content roots; fixture `.cpres` documents and packages; no real credentials.
- **Named tests (Application)**: `LibraryOwnershipTests`, `GraphSafeDeleteTests`, `PlaylistOccurrenceTests`, `PlaylistTemplateExpansionTests`, `ContentChangeBusLiveIsolationTests`, `CollectionPackagePreviewTests`, `SupportClearGroupTests`, `ContentSyncPreviewTests`, `ProvenanceKindTests`.
- **Named tests (Core)**: `CpresRoundTripTests`, `ZipSlipExtractTests`.
- **Coverage**: ownership copy/move/delete; duplicate playlist occurrences; template expansion; each change-bus kind does not call a live-slot writer; package preview lists copy requirements; destructive import without confirm is a no-op; zip-slip rejected; theme path under content-root `Themes/`.
- **Moq**: mock `IContentChangeBus` subscribers and live-slot writers to prove content services never invoke them.

## 7. Rationale & Context

Church services move between machines. Portable files must round-trip without monitor ids or tokens. Playlists are show order, not ownership, so duplicate occurrences and non-destructive item delete match operator expectation. Live output must not flicker when a document autosaves mid-service; invalidation is a source-side signal. Native packages are the product interchange format; foreign files are imported once so there is a single write schema. Clear All as a group lets churches match house convention without a second command path.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: None required. Bible generation is in-process.

### Third-Party Services

- **SVC-001**: None. No license servers.

### Infrastructure Dependencies

- **INF-001**: Operator-writable content root outside the MSIX install directory.
- **INF-002**: Windows Recycle Bin for cleanup moves ([spec-architecture-file-access.md](spec-architecture-file-access.md)).

### Data Dependencies

- **DAT-001**: Canonical `.cpres` / collection / support schemas (format specs). Readers normalize older native schema versions into the current graph.

### Technology Platform Dependencies

- **PLT-001**: .NET 10; `System.IO.Compression` for packages; no `Microsoft.UI.*` in Application/Core.

### Compliance Dependencies

- **COM-001**: No license activation. Copyright/attribution text on presentations is document metadata, not a reporting pipeline.

## 9. Examples & Edge Cases

```text
Copy:  Libraries/A/Welcome.cpres  ->  Libraries/A/Welcome_2.cpres (new id)
Move:  Libraries/A/Welcome.cpres  ->  Libraries/B/Welcome.cpres (same id, A catalog drops, B gains)
Delete item in playlist: Welcome.cpres unchanged
Delete library presentation: Welcome.cpres removed; playlist rows -> Placeholder "Welcome" or removed per confirm
```

```csharp
// Invalid: content save must not replace live slots
bus.Publish(new ContentChangeEvent { Kind = ContentChangeKind.PresentationChanged, ... });
// LayerRouter.ReplaceLayerPayload is NOT called here.

// Valid live update
cueDispatcher.DispatchTakeLive(slideRef); // copies current source PreparedCue into the slot
```

**Edge cases**

- Empty library: catalog exists; no presentations; delete library still graph-safe.
- Playlist with two identical presentation refs: distinct occurrence ids; take-live targets the selected occurrence's arrangement/destination.
- Bundle missing a hashed media file: preview lists missing dependency; import may complete with relink-required assets; live frame of a different cue stays up.
- Theme JSON edited while a slide using that theme is live: `ThemeChanged` refreshes future prepares; program slide stays frozen.
- Merge sync where destination is newer: preview marks conflict/older; apply last-write-wins only after confirm.

## 10. Validation Criteria

1. Content-root folders and theme paths match REQ-CNT-002.
2. Provenance and playlist enums match REQ-CNT-004 and REQ-CNT-014 with no extra kinds.
3. Application project has zero `Microsoft.UI.*` references.
4. Package import without confirm never writes destructive rows (tests + winapp confirm dialog).
5. Change-bus tests assert no live-slot mutation.
6. Zip-slip and size-limit tests pass on Core extract helpers.
7. Graph-safe delete updates playlist refs and cache keys in Application tests.

## 11. Related Specifications / Further Reading

- [spec-architecture-product-model.md](spec-architecture-product-model.md)
- [spec-architecture-runtime.md](spec-architecture-runtime.md)
- [spec-architecture-winui-host.md](spec-architecture-winui-host.md)
- [spec-architecture-file-access.md](spec-architecture-file-access.md)
- [spec-architecture-editor.md](spec-architecture-editor.md)
- [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)
- [spec-design-authoring.md](spec-design-authoring.md)
- [spec-design-import.md](spec-design-import.md)
- [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)
