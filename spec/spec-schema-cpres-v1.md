---
title: ChurchPresenter native presentation archive (.cpres) v1
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-23
owner: ChurchPresenter
tags: [schema, data, cpres, presentation, bundle]
---

# Introduction

This specification defines the **native** ChurchPresenter presentation document. The daily store is an unpacked folder with `manifest.json`, `slides.json`, and `arrangement.json`. The `.cpres` extension names a ZIP (deflate) **package** used for export, import, and embedding in library/playlist archives. Both shapes share the same JSON graph. One-way conversion from text, PowerPoint, or third-party presentation files is **out of scope** and belongs to [spec-design-import.md](spec-design-import.md). This schema defines native write and read only.

## 1. Purpose & Scope

**Audience:** agents implementing `ChurchPresenter.Core/Cpres`, `CpresDocumentService`, and `PresentationProjectService`.

**In scope:** archive layout; `manifest.json`, `slides.json`, `arrangement.json`; optional `themes/`, `media/`, `fonts/`; document vs bundle mode; provenance; theme binding; atomic writers; zip-slip-safe readers; semver migration to one canonical graph.

**Out of scope:** import adapters; playlist/library/support package shells (sibling specs); live command runtime (see [spec-schema-domain-models.md](spec-schema-domain-models.md)).

**Assumption:** JSON property names are **camelCase**. Writers emit UTF-8 without BOM. Archive entry paths use **forward slashes** only.

## 2. Definitions

| Term | Definition |
|------|------------|
| `.cpres` | ZIP archive containing one presentation document (and optionally binaries). |
| `bundleMode` | `"document"` (inventory without binaries) or `"bundle"` (binaries required). |
| Presentation id | Stable UUID in `manifest.presentationId`; not encoded in the file name. |
| Theme binding | `linked` refreshes from the theme library or embedded snapshot; `detached` is slide-local materialization. |
| Provenance | Generic origin record (`provenance`); never vendor-specific required fields. |
| Canonical graph | Single in-memory presentation model writers always serialize. |
| Zip-slip | Archive entry whose path would escape the intended extract root (`..`, absolute paths). |
| Relink diagnostic | Operator-visible missing-asset record; not a silent empty layer. |

## 3. Requirements, Constraints & Guidelines

- **REQ-001**: Every `.cpres` MUST contain `manifest.json`, `slides.json`, and `arrangement.json` at the archive root.
- **REQ-002**: `manifest.formatVersion` MUST be semver. v1 writers emit `"1.0.0"`. Readers MUST reject unsupported major versions (fail closed).
- **REQ-003**: `manifest.presentationId` MUST be a non-empty stable id. Title changes MUST NOT change the id.
- **REQ-004**: `manifest.bundleMode` MUST be `"document"` or `"bundle"`.
- **REQ-005**: In **bundle** mode, every `media[].path` and `fonts[].path` MUST exist as a zip entry. Missing entries MUST fail the open as a bundle error.
- **REQ-006**: In **document** mode, `media[]` / `fonts[]` MAY list logical refs without binaries. Open MUST emit relink diagnostics; MUST NOT fail-open as if assets were present.
- **REQ-007**: `provenance` MUST use `ContentProvenanceKind` values from [spec-schema-domain-models.md](spec-schema-domain-models.md): `manual`, `bibleGeneration`, `textImport`, `presentationImport`, `proPresenterImport`, `packageImport`. Vendor-specific fields MUST NOT be required.
- **REQ-008**: `themeBinding.mode` MUST be `"linked"` or `"detached"`.
- **REQ-009**: `slides.json` MUST be a JSON array of slide objects with stable `id`. Layers MUST declare `type`: `text` \| `shape` \| `media` \| `web` \| `vector` \| `live-input` \| `group`. Array order is z-order (index 0 = back). Dynamic text is a `text` layer with `textBinding`; writers MUST NOT emit a separate `dynamic-text` type.
- **REQ-010**: `arrangement.json` `order[]` lists slide ids for default playback. `sections[]` / groups use stable `id`. Named `arrangements[]` reference group ids and occurrences; they MUST NOT copy slide objects.
- **REQ-011**: Folder writers MUST use atomic directory swap: write a sibling `.{name}.{guid}.saving` directory, then replace the destination folder. ZIP writers MUST use atomic zip replace: temp file in the destination directory, then move/replace the final `.cpres`.
- **REQ-012**: Readers and extractors MUST prevent zip-slip: reject `..`, absolute paths, backslashes as separators, and resolved paths outside the intended root. Writers MUST emit forward-slash relative paths.
- **REQ-013**: Readers MUST migrate older shapes into the canonical graph. There is **one write path**; writers MUST NOT persist legacy shapes (`externalSong`, nested-only text, `animations.buildIn` / `animations.buildOut` without `buildSteps`).
- **REQ-014**: Shared layer paint fields MUST use the contracts in [spec-architecture-slide-objects.md](spec-architecture-slide-objects.md): `fills[]` discriminated by `kind`, `strokes[]`, `shadows[]` (legacy singular `shadow` reads as one item), `feather`, `blendMode` (closed enum), `transform`, `editorHidden`, `outputVisibility`. Writers MUST NOT persist fill as color-only when `kind` is gradient or media.
- **REQ-015**: `text` layers MUST persist glyph paint independently of object paint: `style` (font, alignment, outline, text shadow, scale behavior) plus optional `textBinding` (runtime data link) and/or `themeTextBinding` (theme → `textBlocks[]`). Those two bindings MUST NOT use the same JSON object. Object `fills` on a text layer paint the box path, not the glyphs, unless glyph fill is also set.
- **REQ-016**: Builds MUST persist only as slide-root `buildSteps[]`. Readers MUST migrate `animations.buildIn` / `animations.buildOut` into `buildSteps` (id, layerId, preset, trigger, delay, duration, direction). After save, `animations` MUST be absent.
- **SEC-001**: Archives MUST NOT contain credentials, tokens, or machine-local monitor ids.
- **CON-001**: Import of foreign files MUST NOT write through an alternate `.cpres` schema; converters produce this canonical graph then use the native writer.
- **GUD-001**: Prefer `textBlocks[]` for lyric/body copy; layers render, text blocks edit.
- **PAT-001**: Round-trip binaries via `bundle:<archivePath>` when replacing an existing archive so bytes are not duplicated on disk first.

## 4. Interfaces & Data Contracts

### 4.1 Archive layout

| Path | Required | Description |
|------|----------|-------------|
| `manifest.json` | yes | Identity, canvas, provenance, inventories, theme binding |
| `slides.json` | yes | Slide array (scene graph, text, actions) |
| `arrangement.json` | yes | Order, sections/groups, named arrangements |
| `themes/*.json` | no | Embedded `ThemeTemplate` snapshots |
| `media/*` | bundle-conditional | Binaries named by `media[].path` |
| `fonts/*` | bundle-conditional | Font files named by `fonts[].path` |

Compression: ZIP deflate. Optional theme files are discovered as `themes/**/*.json`.

### 4.2 `manifest.json` fields

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `formatVersion` | string | yes | Semver |
| `presentationId` | string | yes | Stable UUID |
| `title` | string | yes | Display title |
| `author` | string \| null | no | |
| `createdAt` | string | yes | ISO-8601 UTC |
| `updatedAt` | string | yes | ISO-8601 UTC |
| `bundleMode` | string | yes | `document` \| `bundle` |
| `aspectRatio` | string | yes | e.g. `"16:9"` |
| `outputScaleMode` | string | yes | `fit` \| `fill` \| `stretch` |
| `slideSize` | object | yes | `{ "width": number, "height": number }` pixels |
| `themeId` | string \| null | no | Primary theme id |
| `themeBinding` | object \| null | no | See 4.3 |
| `provenance` | object | yes | See 4.4 |
| `media` | array | yes | May be `[]` |
| `fonts` | array | yes | May be `[]` |
| `copyright` | object \| null | no | `{ "title", "authors": string[], "year", "licenseText" }` — AUTH-007. Optional `ccliNumber` MAY round-trip as opaque display metadata; writers MUST NOT require it and MUST NOT call a licensing network |
| `background` | object \| null | no | Presentation default background. Same discriminator as slide `background` (`solid` \| `gradient` \| `image` \| `video` \| `transparent`). Stored for Presentation info. It SHALL NOT paint a slide that has no background fill (AUTH-019). Changing this MUST NOT rewrite per-slide `background` values |
| `sync` | object \| null | no | Generic `{ "status", "lastSyncAttempt", "error" }` |

### 4.3 `themeBinding`

| Field | Type | Notes |
|-------|------|-------|
| `mode` | string | `linked` \| `detached` |
| `themeId` | string \| null | |
| `themeVersion` | string \| null | |
| `themeSlideId` | string \| null | |
| `embeddedSnapshotId` | string \| null | Matches `themes/<id>.json` |
| `roleMappings` | array | `{ "slideRole", "themeSlideId" }` |

### 4.4 `provenance`

| Field | Type | Notes |
|-------|------|-------|
| `kind` | string | camelCase `ContentProvenanceKind` |
| `sourceSystem` | string | Free-form label (`manual`, `bible`, `package`, …) |
| `sourceId` | string \| null | |
| `sourceContext` | string \| null | |
| `canRefreshFromSource` | boolean | |
| `preserveLocalEdits` | boolean | Default `true` |

### 4.5 `media[]` / `fonts[]`

**Media:** `id`, `filename`, `path` (e.g. `media/bg.mp4`), `mime`, `sha256` (hex), `byteSize`, `type` (`image` \| `video` \| `audio`), optional `width`, `height`, `duration`.

**Fonts:** `id`, `family`, `fullName`, `postscriptName`, `path` (e.g. `fonts/inter.ttf`), `mime`, `sha256`, `byteSize`, `weight`, `style` (`normal` \| `italic`).

### 4.6 Slide object (`slides.json` element)

| Field | Type | Notes |
|-------|------|-------|
| `id` | string | Stable |
| `type` | string | `lyric` \| `blank` \| `bible` \| `announcement` \| `custom` |
| `disabled` | boolean | Skipped in playback when `true` |
| `hotKey` | string \| null | Operator hot key |
| `layers` | array | Scene graph; `type` discriminator; z-order = array index |
| `textBlocks` | array | `{ "id", "role", "name", "text", "sourceLayerId" }` |
| `themeBinding` | object \| null | Per-slide override |
| `background` | object \| null | Discriminated: `solid`, `transparent`, `gradient`, `image`, `video`. Null or omitted means no fill and SHALL compile as transparent (AUTH-019). It SHALL NOT fall back to the presentation default, a theme background, or opaque black. `transparent` MAY include `color` (last solid color for the inspector visibility toggle; it SHALL NOT paint) |
| `transition` | object \| null | `{ "type", "duration", "easing", "parameters" }` |
| `buildSteps` | array | `{ "id", "layerId", "preset", "trigger": "withSlide"\|"onClick"\|"withPrevious"\|"afterPrevious"\|"afterTransition", "delay", "duration", "direction": "in"\|"out"\|"emphasis", "delivery": "all"\|"byBullet"\|"underline" }` |
| `actions` | array | `{ "id", "type", "label", "value" }` |
| `notes` | string \| null | Plain slide notes. Stage, search, and Reflow read this string |
| `notesRtf` | string \| null | Optional formatted notes for the Editor drawer. Omit when unset. Writers that replace `notes` with plain text SHALL clear `notesRtf` |
| `groupId` | string \| null | Owning section group id |
| `autoAdvanceSeconds` | number \| null | Per-slide Go To Next; `null` inherits arrangement default; `0` disables |
| `loopToBeginning` | boolean | After Go To Next from this slide, wrap to first arrangement slide |

Layer types and extra fields: **text** (`content`, `style`, `textBinding`, `textFit` / scale behavior, `textBoxSizing` `fixed` | `autoHeight` | `autoWidth`, missing reads as `fixed`, `lineFillMask`); **shape** (`shapeType` plus family params: `roundness`, `pointCount`, `innerRadius`, `sideCount`, `arrowControl`); **media** (`mediaId`, `mediaType`, `fit`, `loop`, `muted`, `autoplay`); **web** (`url`, `zoom`, `interactive`, `refreshInterval`); **vector** (`path`, `viewBox`, `fillRule`); **live-input** (`sourceId`, `fit`); **group** (`childIds` or nested `layers`). Shared: `id`, `name`, `locked`, `visible`, `editorHidden`, `outputVisibility`, `blendMode`, `transform`, `fills`, `strokes`, `effects`, `shadows` (legacy drop-shadow projection; singular `shadow`), `feather`.

`fills[]` element: `{ "id", "kind": "solid"|"linearGradient"|"radialGradient"|"angleGradient"|"diamondGradient"|"image"|"video"|"liveInput"|"web"|"objectRef"|"backgroundBlur"|"backgroundInvert", "enabled", "opacity", "color?", "gradient?", "mediaId?", "fit?", "url?", "sourceId?", "objectId?" }`.

`gradient` (fills and strokes): `{ "angle"?: number (degrees), "stops": [{ "color", "position", "opacity"? }] }`. `position` is 0–100. `opacity` is 0–1 per stop (default 1 when omitted). Radial kinds MAY omit `angle`. Linear, angular, and diamond kinds use `angle` (diamond rotates Manhattan-distance iso-lines). Flip-gradient SHALL persist each stop with `position` = 100 − previous `position`. Rotate-gradient SHALL persist `angle` = (`angle` + 90) mod 360. Writers MUST persist `gradient` when `kind` is a gradient kind.

`strokes[]` element: `{ "id", "enabled", "kind": "solid"|"linearGradient"|"radialGradient"|"angleGradient"|"diamondGradient", "color", "opacity", "width", "style": "solid"|"squareDash"|"shortDash"|"longDash", "position": "center"|"inside"|"outside", "join": "miter"|"round"|"bevel", "miterAngle", "widthProfile": "uniform"|"wedge"|"taper"|"quarterTaper"|"eye"|"mirroredTaper", "widthProfileReversed", "dashPattern?", "gradient?" }`. Stroke `kind` SHALL NOT include `image`. Missing `kind` reads as `solid`. Unknown or disallowed stroke `kind` values (including `image`) SHALL compile as `solid`. Missing `join` reads as `round`. Missing `widthProfile` reads as `uniform`. Missing `miterAngle` reads as 28.96.

`effects[]` element, discriminated by `type`: `drop-shadow` and `inner-shadow` `{ "id", "enabled", "color", "opacity", "offsetX", "offsetY", "blur", "spread" }`; `layer-blur` and `background-blur` `{ "id", "enabled", "blurType": "uniform"|"progressive", "radius", "startRadius" }` (`radius` is the uniform amount and the progressive end); `noise` `{ "id", "enabled", "noiseType": "mono"|"duo"|"multi", "sizeX", "sizeY", "density", "color", "opacity", "secondaryColor", "secondaryOpacity" }`; `texture` `{ "id", "enabled", "sizeX", "sizeY", "radius", "clipToShape" }`; `glass` `{ "id", "enabled", "lightAngle", "lightIntensity", "refraction", "depth", "dispersion", "frost", "splay" }`. Index 0 is the top of the stack. Missing `enabled` reads as true. Missing `blurType` reads as `uniform`. Missing `noiseType` reads as `mono`. Caps and paint order are REQ-OBJ-014.

`shadows[]` element: `{ "id", "enabled", "color", "opacity", "angle", "offset", "radius" }` (object drop-shadow projection). Index 0 is the top drop shadow. Legacy `shadow` (same object without `id`) SHALL read as `shadows[0]` when `shadows[]` is absent or empty. When `effects[]` has no `drop-shadow`, those entries SHALL read as drop-shadow effects (REQ-OBJ-014). Text shadow lives under `style.shadow`.

`feather`: `{ "enabled", "radius", "style": "inside"|"center"|"outside" }`.

`blendMode`: `normal` \| `multiply` \| `screen` \| `overlay` \| `darken` \| `lighten` \| `plusLighter`.

`themeTextBinding` (optional, on `text` layers): `{ "textBlockId", "role", "fallbackIndex", "placeholderText" }` — maps theme object to slide `textBlocks[]`. Distinct from `textBinding`.

`textBinding` SHALL store kind + format + fallback, not the resolved value. Kinds: countdown, countdown-to-time, elapsed, system clock, video countdown, media time remaining, scripture reference, copyright, custom field, **named text object**, **current slide text**. Object-to-object and current-slide bindings keep local style (AUTH-042). Additional local providers: group name/color, slide label, playlist item, auto-advance remaining, capture status, playback marker, ticker text ([slide objects](spec-architecture-slide-objects.md) REQ-OBJ-026). Vendor-specific network ids MUST NOT appear.

### 4.7 `arrangement.json`

| Field | Type | Notes |
|-------|------|-------|
| `order` | string[] | Default slide-id sequence |
| `sections` | array | `{ "id", "section", "label", "slideIds" }` |
| `arrangements` | array | `{ "id", "name", "isNatural", "groups": [{ "sectionGroupId" }] }` |
| `activeArrangementId` | string \| null | |
| `autoAdvanceSeconds` | number | Arrangement default; `0` disables. Per-slide override lives on the slide object. |
| `defaultTransition` | object \| null | Presentation-wide default |

Playlist occurrences select an arrangement by `arrangementId` (see [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md)).

### 4.8 Implementation types

| Concern | Location |
|---------|----------|
| ZIP read / zip-slip / required entries | `ChurchPresenter.Core/Cpres/CpresBundleReader` |
| ZIP write / atomic replace | `ChurchPresenter.Core/Cpres/CpresBundleWriter` |
| Application open/save | `CpresDocumentService` |
| Typed project graph | `PresentationProjectService` → `PresentationProject` |

## 5. Acceptance Criteria

- **AC-001**: Given a valid 2-slide lyric bundle, when `CpresBundleReader` opens it, then `formatVersion`, `presentationId`, both slides, and arrangement `order` are present.
- **AC-002**: Given `bundleMode: "bundle"` and a `media[].path` with no zip entry, when opened, then the reader fails with a missing-entry error (not an empty program).
- **AC-003**: Given `bundleMode: "document"` with media inventory and no binaries, when opened, then the project loads and missing-asset diagnostics are returned.
- **AC-004**: Given a zip entry named `../escape.txt` or `C:/Windows/x`, when read or extracted, then the operation is rejected.
- **AC-005**: Given concurrent save, when `CpresBundleWriter.Save` runs, then observers never see a truncated `.cpres` (temp + move).
- **AC-006**: Given a file with `externalSong` and no `provenance`, when opened and saved, then output contains `provenance` and does not require `externalSong`.
- **AC-007**: Given two named arrangements that repeat the same `sectionGroupId`, when played, then slides are not duplicated in `slides.json`.
- **AC-008**: Given `themeBinding.mode: "linked"`, when the theme library has a newer version, then refresh is allowed; `detached` MUST NOT auto-replace slide-local styles.

## 6. Test Automation Strategy

- **Test levels**: unit (reader/writer, zip-slip, migration); integration (`CpresDocumentService` / `PresentationProjectService` round-trip); no UI required for schema tests.
- **Frameworks**: xUnit + FluentAssertions. Temp directories only; no checked-in binary fixtures required.
- **Test data**: build minimal zips in `%TEMP%` / test output dirs; delete after the test.
- **CI**: run `ChurchPresenter.Core.Tests` and document tests in `ChurchPresenter.App.Tests/Services/Documents/` on every PR.
- **Coverage**: every required JSON field in section 4 MUST appear in at least one round-trip test; one document-mode and one bundle-mode test; one zip-slip rejection test; one atomic-replace test (destination unchanged if write throws mid-temp).
- **Performance**: not required for schema correctness. Bundles with large media MAY stream entries rather than buffering the whole zip in tests.

## 7. Rationale & Context

Native `.cpres` is the product document, not an interchange stub. Document mode exists so playlists and libraries can share structure without copying gigabytes; missing binaries are a first-class relink state. Bundle mode exists for USB/email portability and MUST be integrity-checked. Generic `provenance` keeps origin/refresh policy without coupling the file format to a single vendor catalog. Arrangements reference groups so verse/chorus repeats do not clone slide ids. One write path prevents readers from needing a matrix of historical serializers.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: None required to read or write `.cpres`.

### Third-Party Services

- **SVC-001**: None. Provenance MAY name an external system but MUST NOT require live API access to open the file.

### Infrastructure Dependencies

- **INF-001**: Filesystem with atomic replace (same-volume move) for the content root.

### Data Dependencies

- **DAT-001**: Optional global theme library (`Themes/{themeId}.json`) when `themeBinding.mode` is `linked` and no embedded snapshot exists.
- **DAT-002**: Sibling packages embed `.cpres` as opaque entries ([spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md), [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md)).

### Technology Platform Dependencies

- **PLT-001**: .NET ZIP APIs (`System.IO.Compression`) with deflate; JSON camelCase serialization.
- **PLT-002**: Domain enums in `ChurchPresenter.Application` ([spec-schema-domain-models.md](spec-schema-domain-models.md)).

### Compliance Dependencies

- **COM-001**: Optional copyright text may be stored for operator display; this spec does not define license reporting APIs.

## 9. Examples & Edge Cases

```json
{
  "formatVersion": "1.0.0",
  "presentationId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
  "title": "How Great Thou Art",
  "author": "Media Team",
  "createdAt": "2026-08-30T00:00:00.0000000Z",
  "updatedAt": "2026-08-30T00:00:00.0000000Z",
  "bundleMode": "document",
  "aspectRatio": "16:9",
  "outputScaleMode": "fit",
  "slideSize": { "width": 1920, "height": 1080 },
  "themeId": "theme-lyrics-default",
  "themeBinding": { "mode": "linked", "themeId": "theme-lyrics-default" },
  "provenance": {
    "kind": "manual",
    "sourceSystem": "manual",
    "sourceId": null,
    "sourceContext": null,
    "canRefreshFromSource": false,
    "preserveLocalEdits": true
  },
  "media": [],
  "fonts": []
}
```

`slides.json` (two lyric slides) and `arrangement.json`:

```json
[
  {
    "id": "slide-verse-1",
    "type": "lyric",
    "disabled": false,
    "hotKey": "1",
    "groupId": "grp-verse",
    "notes": "Soft intro",
    "textBlocks": [{ "id": "tb-body", "role": "body", "text": "O Lord my God", "sourceLayerId": "layer-text" }],
    "layers": [{
      "type": "text", "id": "layer-text", "name": "Body", "locked": false, "visible": true,
      "content": "O Lord my God",
      "transform": { "x": 120, "y": 400, "width": 1680, "height": 280, "opacity": 1 }
    }],
    "themeBinding": { "mode": "linked", "themeId": "theme-lyrics-default" },
    "background": { "type": "solid", "color": "#000000" },
    "transition": { "type": "fade", "duration": 300 },
    "buildSteps": [],
    "actions": []
  },
  {
    "id": "slide-chorus-1",
    "type": "lyric",
    "disabled": false,
    "hotKey": null,
    "groupId": "grp-chorus",
    "notes": null,
    "textBlocks": [{ "id": "tb-body", "role": "body", "text": "Then sings my soul", "sourceLayerId": "layer-text" }],
    "layers": [{
      "type": "text", "id": "layer-text", "name": "Body", "locked": false, "visible": true,
      "content": "Then sings my soul",
      "transform": { "x": 120, "y": 400, "width": 1680, "height": 280, "opacity": 1 }
    }],
    "background": { "type": "solid", "color": "#000000" },
    "transition": { "type": "fade", "duration": 300 },
    "buildSteps": [],
    "actions": []
  }
]
```

```json
{
  "order": ["slide-verse-1", "slide-chorus-1"],
  "sections": [
    { "id": "grp-verse", "section": "verse", "label": "Verse 1", "slideIds": ["slide-verse-1"] },
    { "id": "grp-chorus", "section": "chorus", "label": "Chorus", "slideIds": ["slide-chorus-1"] }
  ],
  "arrangements": [
    {
      "id": "arr-natural",
      "name": "Master",
      "isNatural": true,
      "groups": [{ "sectionGroupId": "grp-verse" }, { "sectionGroupId": "grp-chorus" }]
    },
    {
      "id": "arr-double-chorus",
      "name": "Double chorus",
      "isNatural": false,
      "groups": [
        { "sectionGroupId": "grp-verse" },
        { "sectionGroupId": "grp-chorus" },
        { "sectionGroupId": "grp-chorus" }
      ]
    }
  ],
  "activeArrangementId": "arr-natural",
  "autoAdvanceSeconds": 0
}
```

**Edge cases:** empty `slides` + empty `order` is valid (new document). Duplicate `id` in `slides.json` is invalid. `bundleMode: "bundle"` with empty `media`/`fonts` is valid. Disabled slides remain in `order` but playback skips them. Unknown layer `type` fails the slide parse (fail closed). Legacy `externalSong` is ignored after migration to `provenance.kind = "packageImport"` only when `sourceSystem` was recorded; otherwise `manual`.

## 10. Validation Criteria

1. Required entries exist; JSON parses; `formatVersion` and `presentationId` present.
2. `bundleMode` is one of the two literals; bundle/document binary rules hold.
3. All `order[]` and `section.slideIds` reference existing slide ids; all `sectionGroupId` values exist in `sections`.
4. Archive paths are relative, forward-slash, and zip-slip-safe.
5. SHA-256 in inventories matches embedded bytes when the entry exists.
6. Re-save of a migrated document equals canonical shape (stable field set, no `externalSong`).
7. `CpresBundleWriter` never leaves a partial destination file after a failed save.

## 11. Related Specifications / Further Reading

- [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md)
- [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md)
- [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md)
- [spec-schema-domain-models.md](spec-schema-domain-models.md)
- [spec-design-import.md](spec-design-import.md) — one-way foreign import into this graph
