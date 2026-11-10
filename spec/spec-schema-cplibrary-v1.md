---
title: ChurchPresenter native library package (.cplibrary) v1
version: 1.0
date_created: 2026-08-30
last_updated: 2026-08-30
owner: ChurchPresenter
tags: [schema, data, cplibrary, library, package]
---

# Introduction

This specification defines the **native** ChurchPresenter library package: a ZIP (deflate) file with the `.cplibrary` extension. A library package is a fully featured product export of **one** library catalog record plus every presentation the library owns. It is native write/read only. One-way import from foreign library dumps belongs to [spec-design-import.md](spec-design-import.md). Embedded presentations MUST conform to [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md).

## 1. Purpose & Scope

**Audience:** agents implementing `CollectionPackageService` library export/import and catalog remapping.

**In scope:** `.cplibrary` archive layout; `manifest.json`; `library.json`; `presentations/*.cpres`; includeMedia/includeFonts defaults; import id remapping; preview-before-write; destructive replace confirmation; on-disk `Libraries/{Name}/` naming; zip-slip; atomic replace.

**Out of scope:** playlists, media bin, support configuration, machine bindings, credentials; converting third-party libraries.

**Assumption:** JSON property names are **camelCase**. Archive paths use **forward slashes**. Stable ids live in JSON, never in file or folder names.

## 2. Definitions

| Term | Definition |
|------|------------|
| Library package | ZIP `.cplibrary` containing one portable library and owned `.cpres` files. |
| Library id | Stable UUID in `library.json`; import MUST assign a **new** local id. |
| Owned presentation | A `.cpres` listed in `library.json` `presentations[]`. |
| Package-relative path | Path inside the zip, e.g. `presentations/welcome.cpres`. |
| On-disk library folder | `Libraries/{Name}/` under the content root (collision suffix `_2`, `_3`, …). |
| Destructive replace | Import that overwrites an existing local `.cpres` or library folder. |
| Deduplicate | Multiple catalog refs to the same source bundle become **one** zip entry. |

## 3. Requirements, Constraints & Guidelines

- **REQ-001**: `packageType` MUST always be `"library"`.
- **REQ-002**: Required entries: `manifest.json`, `library.json`, and one `presentations/<file>.cpres` per **distinct** owned presentation. A library with zero presentations MAY omit `presentations/` .
- **REQ-003**: `formatVersion` is semver; v1 writers emit `"1.0.0"`. Readers reject unsupported majors (fail closed) and migrate older JSON to the canonical `library.json` graph; **one write path**.
- **REQ-004**: If `includeMedia` is omitted, readers MUST treat it as `true`. If `includeFonts` is omitted, readers MUST treat it as `true`.
- **REQ-005**: `presentationBundleMode` is `"document"` or `"bundle"` and MUST be applied uniformly to every embedded `.cpres` on export.
- **REQ-006**: `library.json` presentation `path` values MUST be package-relative (`presentations/...`), never absolute host paths.
- **REQ-007**: Export MUST deduplicate identical source bundles to a single archive entry while preserving every catalog row.
- **REQ-008**: Import MUST assign a **new** library id, remap presentation paths to the local content root, and MUST NOT reuse the exported id.
- **REQ-009**: Import MUST preview (add/replace/unchanged/conflict/warning plus copy requirements) and wait for confirm before any write.
- **REQ-010**: Destructive replace of existing bundles or library records MUST require explicit confirm (`AllowDestructiveReplace`).
- **REQ-011**: Writers MUST use atomic zip replace (temp + move). Readers MUST prevent zip-slip and normalize entry names to forward slashes.
- **REQ-012**: Packages MUST NOT include playlists, media-bin catalogs, `.cpsupport` payloads, `MachineState/`, credentials, or monitor ids.
- **CON-001**: Import does not merge into an existing library id; it creates a new library record (operators may later merge in the UI).
- **GUD-001**: Prefer human-readable `.cpres` file names derived from title with `_2`, `_3` collision suffixes; identity remains `presentationId` inside the bundle.
- **PAT-001**: Rewrite each embedded `.cpres` through the native `.cpres` writer (document vs bundle flags) rather than byte-copying when flags require stripping binaries.

## 4. Interfaces & Data Contracts

### 4.1 Archive layout

| Path | Required | Description |
|------|----------|-------------|
| `manifest.json` | yes | Package metadata and export flags |
| `library.json` | yes | Portable library catalog |
| `presentations/<name>.cpres` | per distinct presentation | Native presentation archives |

### 4.2 `manifest.json`

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `formatVersion` | string | yes | Semver `"1.0.0"` |
| `packageType` | string | yes | Always `"library"` |
| `name` | string | yes | Display name at export |
| `exportedAt` | string | yes | ISO-8601 UTC |
| `presentationBundleMode` | string | no | `document` \| `bundle`; default `bundle` when omitted and include flags are true |
| `includeMedia` | boolean | no | Default **true** if omitted |
| `includeFonts` | boolean | no | Default **true** if omitted |
| `includeEmbeddedThemes` | boolean | no | Default `true`; when `false`, strip `themes/` from embedded `.cpres` (theme ids remain) |
| `provenance` | object | no | Optional package-level `ContentProvenance` (`kind`: typically `packageImport`) |

### 4.3 `library.json`

| Field | Type | Notes |
|-------|------|-------|
| `id` | string | Source id; **ignored as local id** on import |
| `name` | string | |
| `description` | string \| null | |
| `createdAt` | string \| null | ISO-8601 |
| `updatedAt` | string \| null | ISO-8601 |
| `defaultFolder` | string \| null | Hint only; import MUST NOT trust it as an absolute path |
| `presentations` | array | Ordered `PresentationRef` objects |
| `defaultThemeId` | string \| null | Optional library default theme |

Each presentation ref:

| Field | Type | Notes |
|-------|------|-------|
| `path` | string | Package-relative `.cpres` path |
| `title` | string | Cached title |
| `updatedAt` | string | Last known bundle timestamp |
| `arrangementId` | string \| null | Default arrangement when opened from the library |
| `destinationLayerId` | string \| null | `Slide` \| `Announcements` (see `OutputLayerKind`) |
| `thumbnailData` | string \| null | Optional base64 navigation thumbnail |

Library refs are always presentations (no playlist `kind` discriminator).

### 4.4 Export algorithm

1. Load the library from the catalog.
2. Resolve each owned `.cpres` on disk; skip missing with an export diagnostic (do not write a partial silent package unless the operator confirmed skip).
3. Deduplicate by source file identity (path or content hash); one zip entry per distinct bundle.
4. Rewrite each bundle to document or bundle mode per `includeMedia` / `includeFonts` / `includeEmbeddedThemes`.
5. Rewrite `presentations[].path` to `presentations/<uniqueFileName>.cpres`.
6. Write `manifest.json` + `library.json` + entries via atomic zip replace.

### 4.5 Import algorithm

1. Validate zip-slip-safe entries; require `manifest.json` (`packageType === "library"`) and `library.json`.
2. Preview: catalog add; per-presentation add/conflict/unchanged; media/font copy requirements.
3. On confirm: extract each `.cpres` into `Presentations/` using title-based names with `_2`, `_3` collisions.
4. Assign **new** library `id`; remap all `path` values to local relative paths.
5. Allocate on-disk folder `Libraries/{Name}/` with `_2`, `_3` if `{Name}` exists; persist library JSON using the **new** id inside the file, not the folder name.
6. Append to local catalog; publish a package-import content change.

### 4.6 On-disk library folders

| Item | On-disk name | Collision |
|------|----------------|-----------|
| Library folder | `Libraries/{Name}/` | `Libraries/{Name}_2/`, `_3`, … |
| Library manifest | `Libraries/{Name}/Library.json` | Same folder suffix |
| Presentation files | `Presentations/{Title}.cpres` | `Welcome_2.cpres`, … |

`DomainIndexEntry.folderName` (or equivalent) records the allocated directory. Stable library id remains in JSON. Sanitization strips path separators from `{Name}` / `{Title}` before allocation.

### 4.7 Preview contract

Import preview (`CollectionPackagePreview`) lists `packageType: "library"`, display `name`, `changes[]`, and `copyRequirements[]`. Change `kind` values: `add` \| `replace` \| `unchanged` \| `conflict` \| `warning`. Copy requirement kinds: `copyPresentationBundle`, `copyEmbeddedMediaPayload`, `copyEmbeddedFontPayload`. `HasDestructiveChanges` is true when any change is a replace of differing bytes. Confirm uses `CollectionPackageImportOptions.AllowDestructiveReplace`.

### 4.8 Zip-slip

Normalize entry names to forward slashes. Reject empty, absolute, `..` segments, and any path that would extract outside the package-relative `presentations/` or root JSON files. Allowed roots: `manifest.json`, `library.json`, `presentations/*.cpres`.

### 4.9 Implementation types

`CollectionPackageService` (export/import), catalog `LibraryDto` / portable `library.json`, tests in `CollectionPackageServiceTests`. Embedded I/O MUST go through `CpresBundleReader` / `CpresBundleWriter`. Collision naming: `IContentDirectoryService.GeneratePresentationPath(string title)` (or equivalent) and library folder allocation with `_2`, `_3`.

## 5. Acceptance Criteria

- **AC-001**: Given a library with three refs to the same source `.cpres`, when exported, then the zip contains **one** `presentations/` entry and three `library.json` rows pointing at it.
- **AC-002**: Given omitted `includeMedia` and `includeFonts`, when imported, then readers treat both as `true` and expect binaries inside embedded bundles when those bundles are `bundle` mode.
- **AC-003**: Given import, when completed, then the local library `id` differs from `library.json`’s source `id` and all paths are local-relative.
- **AC-004**: Given a conflicting local `Presentations/Welcome.cpres`, when preview reports replace, then import writes nothing until `AllowDestructiveReplace` is true.
- **AC-005**: Given `includeMedia: false`, when exported, then each embedded `.cpres` has `bundleMode: "document"` and no `media/` bytes.
- **AC-006**: Given an entry `presentations/../../catalog.json`, when opened, then import fails (zip-slip).
- **AC-007**: Given export of library `"Seasonal"` while `Libraries/Seasonal/` exists on the destination machine at import, then the new folder is `Libraries/Seasonal_2/` (or next suffix) and JSON id is new.
- **AC-008**: Given a package that also contains `playlists/` or `MachineState/`, when validated, then those entries are ignored or the package is rejected; they MUST NOT be applied.

## 6. Test Automation Strategy

- **Test levels**: unit (manifest defaults, path rewrite, dedupe, zip-slip); integration (export temp library → import into isolated content root).
- **Frameworks**: xUnit + FluentAssertions.
- **Test data**: synthetic `.cpres` via `CpresBundleWriter`; unique temp content roots per test.
- **CI**: `ChurchPresenter.App.Tests` collection-package tests on every PR.
- **Coverage**: omitted include-flags defaulting to true; new id on import; dedupe; destructive-replace blocked; collision `_2` folder; document-mode strip.
- **Performance**: dedupe MUST not copy the same source bytes twice into the zip.

## 7. Rationale & Context

Libraries own presentations; packages copy those files without transferring identity. New ids on import prevent catalog collisions when the same USB package is imported twice. Deduplication keeps zips small when a library lists the same song in multiple folders or aliases. Defaulting omitted media/font flags to true preserves full-bundle handoff. Preview-before-write and `AllowDestructiveReplace` protect Sunday-ready disks from silent overwrite. Folder names are operator-facing; ids in JSON are the API.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: None.

### Third-Party Services

- **SVC-001**: None. Do not require catalog vendor APIs to open `.cplibrary`.

### Infrastructure Dependencies

- **INF-001**: Content root with `Libraries/` and `Presentations/` writable; same-volume atomic move.

### Data Dependencies

- **DAT-001**: Each `presentations/*.cpres` MUST satisfy [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md).
- **DAT-002**: Local catalog store for appending the new library.

### Technology Platform Dependencies

- **PLT-001**: .NET ZIP + camelCase JSON; `CollectionPackageService`.
- **PLT-002**: `ContentProvenanceKind` from [spec-schema-domain-models.md](spec-schema-domain-models.md).

### Compliance Dependencies

- **COM-001**: Packages MUST NOT carry credentials.

## 9. Examples & Edge Cases

```json
{
  "formatVersion": "1.0.0",
  "packageType": "library",
  "name": "Seasonal",
  "exportedAt": "2026-08-30T08:00:00.0000000Z",
  "presentationBundleMode": "bundle",
  "includeMedia": true,
  "includeFonts": true,
  "includeEmbeddedThemes": true,
  "provenance": {
    "kind": "packageImport",
    "sourceSystem": "package",
    "sourceId": "export-seasonal-2026-08-30",
    "canRefreshFromSource": false,
    "preserveLocalEdits": true
  }
}
```

```json
{
  "id": "lib-source-aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
  "name": "Seasonal",
  "description": "Advent and Easter",
  "createdAt": "2026-01-01T00:00:00.0000000Z",
  "updatedAt": "2026-08-30T08:00:00.0000000Z",
  "defaultFolder": null,
  "presentations": [
    {
      "path": "presentations/how-great-thou-art.cpres",
      "title": "How Great Thou Art",
      "updatedAt": "2026-08-30T00:00:00.0000000Z",
      "arrangementId": "arr-natural",
      "destinationLayerId": "Slide"
    },
    {
      "path": "presentations/how-great-thou-art.cpres",
      "title": "How Great Thou Art",
      "updatedAt": "2026-08-30T00:00:00.0000000Z",
      "arrangementId": "arr-double-chorus",
      "destinationLayerId": "Slide"
    }
  ]
}
```

The zip contains a single `presentations/how-great-thou-art.cpres` even though two refs exist.

**Edge cases:** empty library (manifest + `presentations: []`) is valid. `includeMedia: false` with `presentationBundleMode: "bundle"` is inconsistent; writers MUST coerce embedded archives to `document`. Unknown `packageType` fails closed. Duplicate `presentations/` file names after sanitizing titles MUST get `_2` suffixes inside the zip. Preview `conflict` when local `presentationId` matches but bytes differ.

## 10. Validation Criteria

1. `packageType` is `library`; semver present; paths forward-slash and zip-slip-safe.
2. Every `presentations[].path` resolves to a zip entry (or library is empty).
3. Distinct source bundles map to distinct entries; identical sources map to one.
4. Import assigns a new library id and remaps paths before catalog append.
5. No write occurs when preview requires confirm and `AllowDestructiveReplace` is false.
6. Excluded categories (playlists, support, machine state) are not applied.
7. Atomic replace: failed export leaves no truncated `.cplibrary`.

## 11. Related Specifications / Further Reading

- [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)
- [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md)
- [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md)
- [spec-schema-domain-models.md](spec-schema-domain-models.md)
- [spec-design-import.md](spec-design-import.md)
