---
title: ChurchPresenter native playlist package (.cpplaylist) v1
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-01
owner: ChurchPresenter
tags: [schema, data, cpplaylist, playlist, package]
---

# Introduction

This specification defines the **native** ChurchPresenter playlist package: a ZIP (deflate) file with the `.cpplaylist` extension. A playlist package is a fully featured product export of **one** playlist: ordered items (including duplicate presentation occurrences), per-item arrangement and destination layer, and embedded `.cpres` files for referenced presentations. Native write/read only. Foreign playlist conversion belongs to [spec-design-import.md](spec-design-import.md). Embedded presentations MUST conform to [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md).

## 1. Purpose & Scope

**Audience:** agents implementing `CollectionPackageService` playlist export/import.

**In scope:** `.cpplaylist` layout; discriminated `items[]`; duplicate occurrences; `arrangementId` / `destinationLayerId`; headers and placeholders (optional `presentations/`); import without library ownership; zip-slip; atomic replace; semver + one write path.

**Out of scope:** `externalPlan` item kind; required external-set fields; transferring library ownership; media-bin export.

**Assumption:** JSON property names are **camelCase**. Item `kind` literals are camelCase: `presentation` \| `media` \| `header` \| `placeholder` \| `cue` \| `videoStream` \| `audioStream`.

## 2. Definitions

| Term | Definition |
|------|------------|
| Playlist package | ZIP `.cpplaylist` with `manifest.json`, `playlist.json`, and optional `presentations/*.cpres`. |
| Occurrence | One `items[]` row. The same presentation MAY appear many times. |
| Placement id | Stable `id` on each item; distinguishes duplicates. |
| Destination layer | `destinationLayerId`: `Slide` or `Announcements` (`OutputLayerKind`). |
| Structural item | `header` or `placeholder`. Headers do not occupy layer slots; they MAY carry timer/macro actions. Placeholders are not executable. |
| Library ownership | Catalog membership in a library. Playlist import MUST NOT create it. |

## 3. Requirements, Constraints & Guidelines

- **REQ-001**: `packageType` MUST always be `"playlist"`.
- **REQ-002**: Required entries: `manifest.json`, `playlist.json`. `presentations/` is required only when at least one item is `kind: "presentation"` with a path.
- **REQ-003**: Every item MUST serialize `kind`: `presentation` \| `media` \| `header` \| `placeholder` \| `cue` \| `videoStream` \| `audioStream`. **No** `externalPlan` kind. Unknown kinds fail closed.
- **REQ-003a**: Every item MAY serialize `hidden` (boolean, default `false`; writers omit `false`). `header` items MAY serialize `color` (`#RRGGBB`). Stream items MUST serialize `url` with scheme `http`, `https`, `rtsp`, `rtmp`, or `srt`; any other scheme fails validation. On export, the writer MUST strip user-info (credentials) from stream URLs.
- **REQ-004**: Duplicate presentation occurrences MUST be preserved (order and count). Operations target a placement `id` unless the operator explicitly applies to all matching paths.
- **REQ-005**: Per-item `arrangementId` and `destinationLayerId` MUST round-trip independently for each occurrence.
- **REQ-006**: `includeMedia` / `includeFonts` default to **true** if omitted. `presentationBundleMode` is `document` \| `bundle`.
- **REQ-007**: Import MUST assign a **new** playlist id, remap presentation paths, and MUST NOT imply library ownership. Imported `.cpres` files land under `Presentations/` as files referenced by the new playlist.
- **REQ-008**: Import MUST preview and confirm; destructive replace of existing bundles requires `AllowDestructiveReplace`.
- **REQ-009**: Headers/placeholders-only packages MAY omit `presentations/` entirely.
- **REQ-010**: Optional playlist-level `provenance` is allowed. `externalSet` / vendor plan links MUST NOT be required. Writers SHOULD omit them.
- **REQ-011**: Deduplicate identical source `.cpres` bytes to one archive entry; keep separate item rows.
- **REQ-012**: Atomic zip replace (temp + move). Zip-slip prevention; forward slashes in archive paths.
- **REQ-013**: `formatVersion` semver; readers migrate items missing `kind` to `presentation` if `path` is present; **one write path** always emits `kind`.
- **CON-001**: Playlist packages MUST NOT include full libraries, support packages, `MachineState/`, or credentials.
- **GUD-001**: Media items reference `assetId` / `cueId`; they do not embed arbitrary unmanaged files unless a future media-package spec says so.
- **PAT-001**: Resolve `arrangementId` against the embedded presentation’s named arrangements (group refs, not copied slides).

## 4. Interfaces & Data Contracts

### 4.1 Archive layout

| Path | Required | Description |
|------|----------|-------------|
| `manifest.json` | yes | Package metadata |
| `playlist.json` | yes | Playlist + discriminated items |
| `presentations/<name>.cpres` | when presentation items exist | Distinct referenced presentations |

### 4.2 `manifest.json`

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `formatVersion` | string | yes | `"1.0.0"` |
| `packageType` | string | yes | Always `"playlist"` |
| `name` | string | yes | Playlist name at export |
| `exportedAt` | string | yes | ISO-8601 UTC |
| `includeMedia` | boolean | no | Default **true** |
| `includeFonts` | boolean | no | Default **true** |
| `presentationBundleMode` | string | no | `document` \| `bundle` |
| `includeEmbeddedThemes` | boolean | no | Default `true` |
| `provenance` | object | no | Generic `ContentProvenance` |

### 4.3 `playlist.json`

| Field | Type | Notes |
|-------|------|-------|
| `id` | string | Source id; import assigns a new local id |
| `name` | string | |
| `description` | string \| null | |
| `createdAt` / `updatedAt` | string \| null | ISO-8601 |
| `items` | array | Discriminated playlist items (ordered) |
| `folderPath` | array of string \| null | Folder names from the root to the playlist's folder at export. Import recreates missing folders by name; `null` or empty means the root. Folder ids are not exported. |
| `provenance` | object \| null | Optional |

Do **not** require `externalSet` or vendor `sync` objects.

### 4.4 Item discriminator

Shared fields: `id` (placement), `kind`, `label` (optional display).

**`kind: "presentation"`**

| Field | Type | Notes |
|-------|------|-------|
| `path` | string | Package-relative `.cpres` |
| `title` | string | Cached title |
| `updatedAt` | string \| null | |
| `arrangementId` | string \| null | Occurrence-specific |
| `destinationLayerId` | string \| null | `Slide` \| `Announcements` |
| `thumbnailData` | string \| null | |

**`kind: "media"`**

| Field | Type | Notes |
|-------|------|-------|
| `assetId` | string | Media asset id |
| `cueId` | string \| null | Cue placement id |
| `path` | string \| null | Optional package-relative media or presentation-adjacent ref |
| `destinationLayerId` | string \| null | Typically `Media` or `Audio` |
| `label` | string \| null | |

**`kind: "header"`**: `label` (required), optional `color` (`#RRGGBB`), optional `notes`, optional `actions` (timer start/stop/reset/reconfigure and/or macro ids). Headers SHALL NOT require a `.cpres`.

**`kind: "placeholder"`**: `label` (required), optional `hint`, optional `expectedKind` (`presentation` \| `media` only).

**`kind: "cue"`**: `label` (required), `actions` (ordered array, MAY be empty; the same action records as header actions plus clear group, stage layout, Look, message, prop). A cue requires no `.cpres` and no asset.

**`kind: "videoStream"`** / **`kind: "audioStream"`**: `label` (required), `url` (required), optional `durationMs` (known length of a finite stream), optional `destinationLayerId` (`Media` for video, `Audio` for audio; default by kind).

Shared optional field on every kind: `hidden` (boolean).

C# mapping: `PlaylistItemKind` = `Presentation` \| `Media` \| `Header` \| `Placeholder` \| `Cue` \| `VideoStream` \| `AudioStream` (JSON camelCase literals above). Do **not** implement `ExternalPlan`.

### 4.5 Export / import

**Export:** collect presentation paths from `presentation` items; skip structural and media-only rows for `.cpres` embedding; dedupe bundles; preserve item order and per-row arrangement/destination; apply include flags via native `.cpres` writer; atomic zip replace.

**Import:** validate; preview; new playlist id; extract referenced `.cpres` to `Presentations/`; remap item `path`s; append playlist to catalog **without** adding a `LibraryDto` membership. Operators may add files to a library later through content-management.

### 4.6 Implementation types

`CollectionPackageService` playlist methods; portable `playlist.json`; tests `CollectionPackageServiceTests.ExportPlaylistAsync_*` / import counterparts. Runtime item records: [spec-schema-domain-models.md](spec-schema-domain-models.md).

## 5. Acceptance Criteria

- **AC-001**: Given items `[presentation A, header, presentation A, placeholder]`, when exported and imported, then four rows remain in that order with two occurrences of A and distinct placement ids.
- **AC-002**: Given two occurrences of A with different `arrangementId` and `destinationLayerId` (`Slide` vs `Announcements`), when round-tripped, then both pairs are preserved.
- **AC-003**: Given only headers and placeholders, when exported, then the zip has no `presentations/` directory (or an empty one) and import succeeds.
- **AC-004**: Given import, when finished, then no new library record exists solely because of this package.
- **AC-005**: Given an item `{ "kind": "externalPlan" }`, when read, then validation fails.
- **AC-006**: Given a legacy item with `path` and no `kind`, when read, then it migrates to `kind: "presentation"`; the next write includes `kind`.
- **AC-007**: Given omitted `includeMedia`, when read, then the value is `true`.
- **AC-008**: Given zip-slip entry paths, when imported, then the operation is rejected.
- **AC-009**: Given destructive bundle conflict, when `AllowDestructiveReplace` is false, then no files are written.

## 6. Test Automation Strategy

- **Test levels**: unit (discriminator, defaults, duplicate preservation, migration); integration (export/import isolated content root).
- **Frameworks**: xUnit + FluentAssertions.
- **Test data**: inline `.cpres` via `CpresBundleWriter`; playlists with duplicate paths.
- **CI**: `ChurchPresenter.App.Tests` collection-package playlist tests on every PR.
- **Coverage**: all seven kinds; `hidden`, header `color`, stream URL scheme validation and credential strip; `folderPath` round-trip; duplicate occurrences; arrangement/destination round-trip; no library created; headers-only package; reject `externalPlan`; zip-slip; atomic write.
- **Performance**: one zip entry per distinct presentation path.

## 7. Rationale & Context

A playlist is an ordered show flow, not a library. Duplicate songs with different arrangements are normal worship sequencing; collapsing them would destroy operator intent. Discriminated `kind` makes headers and placeholders first-class instead of fake empty presentations. Omitting vendor plan objects keeps the native format portable. Import without library ownership avoids silently claiming files that another library may already own.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: None required to read/write `.cpplaylist`.

### Third-Party Services

- **SVC-001**: None. Optional `provenance` MUST NOT require a live plan API.

### Infrastructure Dependencies

- **INF-001**: Content root `Presentations/` and playlist catalog; atomic same-volume replace.

### Data Dependencies

- **DAT-001**: Embedded `.cpres` per [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md).
- **DAT-002**: `PlaylistItemKind`, `OutputLayerKind`, `ContentProvenance` in [spec-schema-domain-models.md](spec-schema-domain-models.md).

### Technology Platform Dependencies

- **PLT-001**: .NET ZIP + camelCase JSON; polymorphic item converter on `kind`.

### Compliance Dependencies

- **COM-001**: No credentials in the archive.

## 9. Examples & Edge Cases

```json
{
  "formatVersion": "1.0.0",
  "packageType": "playlist",
  "name": "Sunday Morning",
  "exportedAt": "2026-08-30T08:00:00.0000000Z",
  "includeMedia": true,
  "includeFonts": true,
  "presentationBundleMode": "bundle",
  "provenance": {
    "kind": "manual",
    "sourceSystem": "manual",
    "canRefreshFromSource": false,
    "preserveLocalEdits": true
  }
}
```

```json
{
  "id": "pl-source-11111111-2222-3333-4444-555555555555",
  "name": "Sunday Morning",
  "description": null,
  "createdAt": "2026-08-30T00:00:00.0000000Z",
  "updatedAt": "2026-08-30T08:00:00.0000000Z",
  "items": [
    { "id": "occ-h1", "kind": "header", "label": "Worship", "notes": "Lights down" },
    {
      "id": "occ-p1",
      "kind": "presentation",
      "path": "presentations/how-great-thou-art.cpres",
      "title": "How Great Thou Art",
      "updatedAt": "2026-08-30T00:00:00.0000000Z",
      "arrangementId": "arr-natural",
      "destinationLayerId": "Slide"
    },
    {
      "id": "occ-p2",
      "kind": "presentation",
      "path": "presentations/how-great-thou-art.cpres",
      "title": "How Great Thou Art",
      "updatedAt": "2026-08-30T00:00:00.0000000Z",
      "arrangementId": "arr-double-chorus",
      "destinationLayerId": "Announcements"
    },
    {
      "id": "occ-m1",
      "kind": "media",
      "assetId": "asset-welcome-loop",
      "cueId": "cue-welcome",
      "label": "Welcome loop",
      "destinationLayerId": "Media"
    },
    { "id": "occ-ph1", "kind": "placeholder", "label": "Sermon", "hint": "Add sermon slides", "expectedKind": "presentation" }
  ]
}
```

**Edge cases:** empty `items` is valid. `destinationLayerId` other than `Slide`/`Announcements` on presentation items fails validation. Media items do not require `presentations/`. Two items may share `path` but never share `id`. Removing one duplicate MUST NOT remove the other. Playlist folder on disk: `Playlists/{Name}/` with `_2`, `_3` collisions; id stays in JSON.

## 10. Validation Criteria

1. `packageType` is `playlist`; every item has a valid `kind`; placement ids unique.
2. Every `presentation` `path` resolves to a zip entry; structural-only packages have no presentation path requirement.
3. Duplicate paths preserved; arrangement and destination per occurrence preserved.
4. Import creates a new playlist id and no library membership.
5. `externalPlan` rejected; missing `kind` migrated once then written canonically.
6. Zip-slip rejected; atomic replace on export.
7. Omitted include flags default to true.

## 11. Related Specifications / Further Reading

- [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)
- [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md)
- [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md)
- [spec-schema-domain-models.md](spec-schema-domain-models.md)
- [spec-design-import.md](spec-design-import.md)
