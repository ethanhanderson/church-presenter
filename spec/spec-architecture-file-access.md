---
title: File Access, Resource Stamps, Caches, and Recovery
version: 1.1
date_created: 2026-08-30
last_updated: 2026-09-17
owner: ChurchPresenter
tags:
  - architecture
  - files
  - cache
  - recovery
  - security
---

# Introduction

This specification defines target file-access and cache rules for ChurchPresenter on WinUI 3 / .NET 10. Portable files under the content root are the source of truth. Caches are accelerators. Resource stamps — not path strings — drive invalidation. Live payload resources stay pinned until the slot is cleared or replaced. Coding agents implement stamps, tiers, pinning, missing-asset isolation, cleanup, security, performance budgets, failure taxonomy, and recovery commands in Application services with WinUI pickers as adapters only.

## 1. Purpose & Scope

**Audience:** coding agents implementing storage adapters, caches, relink, cleanup, and package extract.

**In scope:** resource stamps; hot/warm/cold tiers; live pinning; future-vs-current missing assets; stamp invalidation; managed vs referenced storage; relink search paths; cleanup preview and Recycle Bin; untrusted ZIP rules; take-live and loop budgets; failure categories; recovery commands.

**Out of scope:** content graph ownership ([spec-architecture-content.md](spec-architecture-content.md)); WinUI windowing ([spec-architecture-winui-host.md](spec-architecture-winui-host.md)); Editor dirty/autosave ([spec-architecture-editor.md](spec-architecture-editor.md)); Look routing.

**Assumptions:** one content root; MSIX host with portable data outside install dir; no credentials in packages; no licensing stores; live payloads frozen until retake.

## 2. Definitions

| Term | Definition |
|---|---|
| Portable file | Canonical document, theme, support JSON, managed media, or package on disk. |
| Cache | Rebuildable accelerator (thumbnail, scene snapshot, extracted bundle file, prepared cue, decoded handle). |
| Resource stamp | Tuple: document id/version, asset id, resolved path or provider ref, content hash, size, missing/relink state, plus theme/override hashes when they affected decode. |
| Hot tier | In-memory decoded surfaces, opened `MediaPlaybackItem`s, prepared cues, scene graphs. |
| Warm tier | Disk thumbnails, posters, preroll, scene caches, compiled fonts. |
| Cold origin | Original portable path or referenced file. Always authoritative. |
| Managed storage | Bytes copied into content-root `Media/` (or bundle `media/`) and owned by the app. |
| Referenced storage | External file the operator pointed at; search paths used for relink. |
| Live payload resource | Decoded/opened handle backing the frozen `PreparedCue` in a layer slot. |
| Zip-slip | Archive entry whose decoded path would write outside the extract directory. |

## 3. Requirements, Constraints & Guidelines

- **REQ-FIL-001**: Portable files are authoritative. Thumbnails, extracted bundle files, posters, bookmarks, and `IMemoryCache` entries MUST NOT become write-back sources for documents or media bytes.
- **REQ-FIL-002**: Every content resource SHALL have a stamp including document id and version, asset id, original source identity, resolved path, storage policy (managed vs referenced), last known hash, size, and missing/relink state. Prepared cues, thumbnails, scene compiles, relink, packages, and audits consume this stamp.
- **REQ-FIL-003**: Three tiers: Hot (memory, size-cost eviction, never evict live or high-confidence lookahead), Warm (disk quota, LRU, key = stamp + cache schema version), Cold (origin). Misses cascade cold → warm → hot off the frame-composer thread.
- **REQ-FIL-004**: Resources backing a live slot’s frozen `PreparedCue` stay pinned until that slot is cleared or replaced by a live command, even if the document stamp is newer.
- **REQ-FIL-005**: A missing or inaccessible **future** asset degrades that cue, its thumbnails, and diagnostics only. It MUST NOT tear down the current live frame or other slots.
- **REQ-FIL-006**: A missing **currently live** asset reports layer/player diagnostics and offers recovery. It MUST NOT mutate selection or delete content references.
- **REQ-FIL-007**: Invalidation compares resource stamps (and `ContentChangeBus` events from [spec-architecture-content.md](spec-architecture-content.md)). Path-string equality MUST NOT be the invalidation key. Presentation folder stamps SHALL derive from `manifest.json` last-write time (or equivalent atomic folder metadata); leftover `.cpres` archives use file last-write until startup migration unpacks them.
- **REQ-FIL-008**: Managed copies live under the content root (or inside `.cpres` bundles). Referenced files keep operator paths plus a list of relink search directories in `MachineState/`. Relink updates the stamp and publishes `MediaAssetChanged`; live players keep the opened item until retrigger or clear.
- **REQ-FIL-009**: Cleanup preview MUST walk the full reference graph (presentations, slide objects, themes, media/audio cues and bins, playlists, props, messages, macros, masks, announcements, stage layouts, package manifests). Each unused candidate explains why it is unused and what would break if kept vs removed.
- **REQ-FIL-010**: Confirmed cleanup moves files to the Windows Recycle Bin. There is no in-app undo stack for cleanup. Recover via Recycle Bin or content backups.
- **REQ-FIL-011**: Warm take-live (prepared cue already hot) targets under ~50 ms from command enqueue to first composed frame on the active surface. Loop-boundary gap MUST be indistinguishable from a normal frame interval (`MediaPlaybackList` repeat; never seek-to-zero).
- **REQ-FIL-012**: Cold take-live may be slower; the host keeps the prior payload visible until first-frame gate (`OpenOperationCompleted` + `Playing`) per [spec-architecture-winui-host.md](spec-architecture-winui-host.md).
- **REQ-FIL-013**: Classify failures as `missing`, `inaccessible` (permission, locked, moved, disconnected), `corrupt`, `unsupported codec`, `permission`. Diagnostics state whether truth, preview, live playback, export, or only cache is affected.
- **REQ-FIL-014**: Recovery commands: `relink`, `reset player`, `rebuild cache`, `remap endpoint`. Hosts supply pickers and permission UX; Application decides which graph ids are repaired.
- **REQ-FIL-015**: Record `prepareTimeMs`, `routeTimeMs`, `composeTimeMs`, `applyTimeMs`, `mediaReadyTimeMs`, `loopGapMs`, and cache hit tier per take for tests and diagnostics.
- **REQ-FIL-016**: Cloud **online-only** placeholders (unpinned / `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS`) SHALL classify as `inaccessible`, not as a successful stamp. Settings SHALL surface this on the Library page (REQ-ADM-016). Search-folder relink SHALL skip placeholders until the file is local.
- **CON-FIL-001**: `ChurchPresenter.Application` MUST NOT reference `Microsoft.UI.*`. File pickers wrap WinRT in the host and return paths/stamps to Application.
- **CON-FIL-002**: Portable packages MUST NOT contain credentials, tokens, or license material.
- **CON-FIL-003**: Imported ZIP (`.cpres`, `.cplibrary`, `.cpplaylist`, `.cpsupport`, foreign zips via [spec-design-import.md](spec-design-import.md)) is untrusted: reject zip-slip, absolute paths, and oversized entries/archives (configurable max total bytes and entry count).
- **CON-FIL-004**: Do not implement remote providers that would require stored API credentials.
- **GUD-FIL-001**: Coalesce thumbnail/prepare work for the same stamp so startup, drawer, and visible cards share one decode.
- **GUD-FIL-002**: Cache schema version bumps force warm rebuild without deleting origin files.
- **PAT-FIL-001**: Host adapter translates WinRT/IO exceptions into the failure categories in REQ-FIL-013; Application stores stamps and recovery actions.
- **PAT-FIL-002**: Source-cache eviction may drop superseded stamps once no live slot or lookahead references them; live-pinned entries are exempt.
- **SEC-FIL-001**: Extract only after normalizing paths with `Path.GetFullPath` against the destination root; deny `..` segments that escape. Do not follow unexpected reparse points during extract.
- **SEC-FIL-002**: Enforce size limits before and during extract. Abort and delete the incomplete extract directory on violation.

## 4. Interfaces & Data Contracts

### 4.1 Stamp

```csharp
public sealed record ContentResourceStamp
{
    public string? DocumentId { get; init; }
    public string? DocumentVersion { get; init; }
    public string? AssetId { get; init; }
    public string? ResolvedPath { get; init; }
    public string? ContentHash { get; init; }
    public long? ByteSize { get; init; }
    public bool IsMissing { get; init; }
    public RelinkState Relink { get; init; }
    public StoragePolicy Storage { get; init; } // Managed | Referenced
}

public enum RelinkState { Ok, Missing, Relinked, SearchPending }
public enum StoragePolicy { Managed, Referenced }
public enum ResourceFailureKind
{
    Missing, Inaccessible, Corrupt, UnsupportedCodec, Permission
}

public enum RecoveryCommandKind
{
    Relink, ResetPlayer, RebuildCache, RemapEndpoint
}
```

### 4.2 Cache and pinning

```csharp
public interface IPreparedCueCache
{
    bool TryGet(ContentRef content, OutputLayerKind layer, ContentResourceStamp stamp, out PreparedCue cue);
    void Set(PreparedCue cue, long sizeCost);
    void InvalidateSource(ContentRef content, ContentResourceStamp newStamp); // not live slots
}

public interface ILiveResourcePin
{
    void Pin(string slotId, ContentResourceStamp stamp);
    void Release(string slotId); // clear or replace
}
```

Cache keys for source cues: `(ContentRef, OutputLayerKind, ResourceStamp)`. Do not use `LayerKind`.

### 4.3 Cleanup

```csharp
public sealed class CleanupCandidate
{
    public required string Path { get; init; }
    public required string ReasonUnused { get; init; }
    public IReadOnlyList<string> WouldAffect { get; init; } = [];
}

public interface IContentCleanupService
{
    Task<IReadOnlyList<CleanupCandidate>> PreviewUnusedAsync(CancellationToken ct);
    Task MoveToRecycleBinAsync(IReadOnlyList<string> paths, CancellationToken ct);
}
```

### 4.4 Relink

```csharp
public interface IMediaRelinkService
{
    IReadOnlyList<string> SearchPaths { get; } // MachineState
    Task<ContentResourceStamp> RelinkAsync(string assetId, string operatorChosenPath, CancellationToken ct);
    Task<ContentResourceStamp?> TrySearchAsync(string assetId, CancellationToken ct);
}
```

### 4.5 Untrusted extract

```csharp
public sealed class ZipExtractLimits
{
    public long MaxTotalUncompressedBytes { get; init; }
    public int MaxEntryCount { get; init; }
    public long MaxSingleEntryBytes { get; init; }
}
```

Core extract helpers live beside `ChurchPresenter.Core/Cpres` writers/readers.

### 4.6 Stamp computation

1. If the origin file exists and is readable, compute SHA-256 of the bytes used for playback/compile (not of a thumbnail).
2. Record `ByteSize` from the same read.
3. If the file is missing, set `IsMissing = true`, leave hash null, keep last known path.
4. If access is denied or the file is locked, classify `inaccessible` / `permission` and do not pretend the stamp is current.
5. Theme version and cue-override hashes that affected decode are appended to the stamp used for cache keys.

Path-only comparison is not a stamp. Two files at the same path with different hashes are different resources.

### 4.7 Eviction

- **Hot:** among entries that are not live-pinned and not in the lookahead set, evict the largest `sizeCost` first.
- **Warm:** LRU by last access within the disk quota; key = stamp + cache schema version.
- **Cold:** never evicted by the cache (the operator or cleanup deletes origin files).
- Re-population MUST run off the frame-composer / UI apply thread.

### 4.8 Relink search order

1. Directory of the last resolved path.
2. Operator search folders listed in `MachineState/` relink roots.
3. Content-root `Media/` managed store.
4. `media/` inside the owning `.cpres` bundle (same relative name).
5. Operator `relink` command with a host file picker.

A successful search updates the stamp, publishes `MediaAssetChanged`, and schedules future prepares. Live-pinned handles stay until clear/retrigger.

### 4.9 Recycle Bin adapter

```csharp
public interface IRecycleBinAdapter
{
    Task MoveAsync(string fullPath, CancellationToken ct);
}
```

Implemented in the WinUI host (shell file operation). `IContentCleanupService` depends on this interface defined in Application. Application MUST NOT reference `Microsoft.UI.*` to call it.

### 4.10 Failure to recovery map

| Failure | Default recovery command |
|---|---|
| `missing` | `relink` (search then picker) |
| `inaccessible` / `permission` | `relink` or retry after permission |
| `corrupt` | `rebuild cache` then `relink` if origin still bad |
| `unsupported codec` | `relink` to a supported file; `reset player` after |
| live player wedged | `reset player` |
| display gone | `remap endpoint` |

## 5. Acceptance Criteria

- **AC-FIL-001**: Given a warm prepared slide cue, When take-live is dispatched, Then first composed frame is targeted under ~50 ms and diagnostics record cache hit tier Hot.
- **AC-FIL-002**: Given a looping media payload, When the list repeats, Then the host does not seek to zero and `loopGapMs` is on the order of a frame interval.
- **AC-FIL-003**: Given slide A live and slide B’s media file missing, When the operator inspects B, Then A continues playing and B is marked missing for future cues only.
- **AC-FIL-004**: Given a document save that changes hash but not path, When invalidation runs, Then caches keyed by the old stamp rebuild; path-only listeners are insufficient.
- **AC-FIL-005**: Given a live media item whose source file is then overwritten on disk, When `MediaAssetChanged` publishes a new stamp, Then the live player keeps the pinned open item until clear/retrigger.
- **AC-FIL-006**: Given cleanup preview, When an asset is still referenced by a hidden prop, Then it is not listed as unused (or is listed with `WouldAffect` including that prop).
- **AC-FIL-007**: Given confirmed cleanup, When files are removed, Then they appear in Recycle Bin and there is no Editor-style Discard to restore them inside the app.
- **AC-FIL-008**: Given a ZIP entry `../../Windows/bad.dll`, When extract runs, Then it fails closed with no write outside the extract root.
- **AC-FIL-009**: Given `permission` failure on a referenced file, When recovery is offered, Then `relink` and not silent path rewrite is the operator command.
- **AC-FIL-010**: Given remap of a missing display endpoint, When `remap endpoint` succeeds, Then portable logical screens are unchanged and only `MachineState/` bindings update.
- **AC-FIL-011**: Given two cache entries with the same path and different hashes, When invalidation runs, Then only the stale hash’s warm/hot entries drop.
- **AC-FIL-012**: Given a ZIP that claims a 10 GB single entry, When extract runs against default limits, Then extract aborts and the incomplete directory is deleted.
- **AC-FIL-013**: Given hot eviction under memory pressure, When a cue is live, Then that cue’s decoded handles are not disposed.
- **AC-FIL-014**: Given a missing media file whose name exists under a configured search root, When search relink runs, Then the asset path updates and `MediaAssetChanged` publishes (REQ-FIL-008, REQ-FIL-016).
- **AC-FIL-015**: Given an online-only placeholder at the resolved path, When stamp/availability is computed, Then the asset is `inaccessible` until the file is fully on disk.

## 6. Test Automation Strategy

- **Test levels**: Core extract (zip-slip, size limits, hash); Application (stamps, tier keys, pin vs source invalidation, cleanup graph, relink search); Host (picker/permission) via winapp CLI when UX is required.
- **Frameworks**: xUnit, FluentAssertions, Moq (`ILiveResourcePin`, recycle-bin adapter, file system).
- **Test data**: temp directories; crafted ZIPs (slip, bomb-sized claimed sizes); temp content graphs with dangling vs referenced media.
- **Host UI**: packaged `Invoke-AgentE2EVerification.ps1` for relink picker and cleanup confirm. Never F5 or `dotnet run` on the WinUI project.
- **Performance**: unit/integration tests assert first-frame gate ordering; timing budgets are recorded; flaky wall-clock 50 ms asserts are diagnostics-based, not CI-hard unless run on dedicated hardware.
- **Named tests**: `ResourceStampEqualityTests`, `PreparedCueCacheInvalidationTests`, `LiveResourcePinTests`, `CleanupGraphTests`, `ZipSlipExtractTests`, `ZipExtractLimitTests`, `RelinkSearchOrderTests`, `RecoveryCommandMappingTests`.
- **Coverage**: each `ResourceFailureKind`; each `RecoveryCommandKind`; pin survives source stamp change; Recycle Bin adapter invoked; no credentials serialized in package tests.

## 7. Rationale & Context

Church media lives on USB drives, network shares, and bundles. Path strings churn; hashes and ids do not. Pinning live resources prevents a mid-service save or relink from dropping house video. Cleanup is irreversible in-app because graph deletes are easy to get wrong; Recycle Bin is the operator safety net. Treating every import ZIP as untrusted prevents a malicious or malformed ProPresenter/package archive from writing outside the content root.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: Windows Recycle Bin (`IFileOperation` / shell) via host adapter.

### Third-Party Services

- **SVC-001**: None. No cloud media providers in this spec.

### Infrastructure Dependencies

- **INF-001**: Writable content root, `%LocalAppData%` (or packaged equivalent) for warm caches and logs.
- **INF-002**: MSIX: broad filesystem access only when required; prefer pickers.

### Data Dependencies

- **DAT-001**: Content graph ids from [spec-architecture-content.md](spec-architecture-content.md).
- **DAT-002**: `OutputLayerKind` on cache keys.

### Technology Platform Dependencies

- **PLT-001**: .NET 10; `IMemoryCache`; `System.IO.Compression`; Windows.Storage pickers in the host only.

### Compliance Dependencies

- **COM-001**: No secret storage in portable files. Machine-local tokens (if ever added) stay in `MachineState/` and are out of scope for packages.

## 9. Examples & Edge Cases

```csharp
// Source invalidation — legal
preparedCueCache.InvalidateSource(slideRef, newStamp);

// Forbidden
layerRouter.ReplaceLayerPayload(OutputLayerKind.Slide, newCue); // only ICueDispatcher commands
```

```text
Extract root: C:\Church\Packages\tmp\
Denied:  ..\..\..\Users\Public\evil.txt
Allowed: media/clip.mp4  ->  C:\Church\Packages\tmp\media\clip.mp4
```

**Edge cases**

- OneDrive placeholder: treat as `inaccessible` until hydrated; do not mark the asset permanently missing on a single timeout.
- Hash collision on size-only compare: always prefer content hash when present.
- Live audio + missing next slide image: audio slot stays pinned; slide deck shows broken thumbnail for the future slide.
- Rebuild cache while live: warm/hot source entries rebuild; pinned live handles untouched.
- Unsupported codec: card remains; take-live fails with `unsupported codec` and `reset player` after relink to a supported file.

## 10. Validation Criteria

1. Tests prove caches are not written back into `.cpres`.
2. Cache keys include `OutputLayerKind` and stamp, not path-only.
3. Live pin tests: document change does not dispose the live `MediaPlaybackItem`.
4. Zip-slip and size-limit tests in Core.
5. Cleanup preview includes hidden support references.
6. Application has no `Microsoft.UI.*` references.
7. Recovery command set matches REQ-FIL-014 (no extra “refresh provider” for removed integrations).

## 11. Related Specifications / Further Reading

- [spec-architecture-product-model.md](spec-architecture-product-model.md)
- [spec-architecture-runtime.md](spec-architecture-runtime.md)
- [spec-architecture-content.md](spec-architecture-content.md)
- [spec-architecture-winui-host.md](spec-architecture-winui-host.md)
- [spec-architecture-editor.md](spec-architecture-editor.md)
- [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)
- [spec-design-import.md](spec-design-import.md)
- [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)
