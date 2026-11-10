---
title: ChurchPresenter native support package (.cpsupport) v1
version: 1.0
date_created: 2026-08-30
last_updated: 2026-08-30
owner: ChurchPresenter
tags: [schema, data, cpsupport, support, configuration, package]
---

# Introduction

This specification defines the **native** ChurchPresenter support package: a ZIP (deflate) file with the `.cpsupport` extension. It is the fully featured portable configuration archive for Looks, logical screens, stage layouts, clear groups, timers, messages, props, macros, labels, show defaults, and media import presets. Native write/read only. Foreign preference-folder conversion belongs to [spec-design-import.md](spec-design-import.md). Runtime types for Looks, screens, and overlays are defined in [spec-schema-domain-models.md](spec-schema-domain-models.md).

## 1. Purpose & Scope

**Audience:** agents implementing `SupportPackageService` and post-import screen reconciliation.

**In scope:** `.cpsupport` layout; `manifest.json` inventory (`path` + `sha256`); `Configurations/*.json`; portable vs forbidden machine-local data; preview kinds; `AllowDestructiveReplace`; zip-slip; atomic replace; semver + one write path.

**Out of scope:** presentations, libraries, playlists; embedding `MachineState/`; storing credentials or monitor ids; mutating live session clocks (timer **definitions** are portable; live `TimerSnapshot` is not).

**Assumption:** JSON property names are **camelCase**. Archive paths use **forward slashes**.

## 2. Definitions

| Term | Definition |
|------|------------|
| Support package | ZIP `.cpsupport` of portable `Configurations/` JSON. |
| Logical screen | Portable audience/stage screen identity (`OutputScreen`) without a bound monitor. |
| Endpoint | Local delivery target (`OutputEndpoint`); bound **after** import. |
| Reconciliation | Post-import step that maps logical screens to local endpoints. |
| Inventory | `manifest.files[]` listing each packaged JSON path and SHA-256. |
| Destructive replace | Import that overwrites a differing local `Configurations/` file. |

## 3. Requirements, Constraints & Guidelines

- **REQ-001**: `packageType` MUST always be `"support"`.
- **REQ-002**: Required: `manifest.json`. Portable JSON lives under `Configurations/`. Empty configuration set is valid (`files: []`).
- **REQ-003**: `files[]` MUST list every packaged configuration file with `path` (package-relative) and `sha256` (hex, lowercase).
- **REQ-004**: Packages MUST NEVER include `MachineState/`, credentials, tokens, activation state, caches, recent-file lists, or monitor/display/SDI/NDI **instance** ids.
- **REQ-005**: Portable content MAY include: logical screens, Looks (layer routing matrix), stage layouts, clear groups, timers (definitions), messages, props, macros, labels/groups, show defaults, media import presets.
- **REQ-006**: After import, the host MUST run reconciliation to bind logical screens to local endpoints. Unbound screens remain placeholders (`OutputEndpointKind.Placeholder`); they MUST NOT invent monitor ids.
- **REQ-007**: Preview MUST classify each file as `add` \| `replace` \| `unchanged` \| `conflict` \| `warning`.
- **REQ-008**: Applying `replace` (or any destructive change) MUST require `AllowDestructiveReplace` (or equivalent confirm). Preview-only MUST NOT write.
- **REQ-009**: Import writes **only** into `Configurations/`. It MUST NOT modify presentations, libraries, or playlists.
- **REQ-010**: Atomic zip replace on export (temp + move). Zip-slip prevention on import; forward slashes only.
- **REQ-011**: `formatVersion` semver `"1.0.0"`; readers migrate older configuration shapes into canonical JSON; **one write path**.
- **SEC-001**: SHA-256 in the inventory MUST match extracted bytes or import fails that file (conflict/warning, not silent accept).
- **CON-001**: Looks store routing by **logical screen id** and `OutputLayerKind`, never by HWND or adapter GUID.
- **GUD-001**: Timer JSON stores configuration and defaults, not the current running clock, unless a file is explicitly a show-session snapshot (not part of this portable package).
- **PAT-001**: Compare inventory hashes to local files to produce `unchanged` vs `replace` vs `conflict` (both changed).

## 4. Interfaces & Data Contracts

### 4.1 Archive layout

| Path | Allowed | Description |
|------|---------|-------------|
| `manifest.json` | required | Package type, timestamp, inventory |
| `Configurations/<file>.json` | portable JSON | One file per support document |
| `MachineState/**` | **forbidden** | Must not appear |

Typical configuration files (names are conventional, not an exclusive enum): `Screens.json`, `Looks.json`, `StageLayouts.json`, `ClearGroups.json`, `Timers.json`, `Messages.json`, `Props.json`, `Macros.json`, `Labels.json`, `Show.json`, `MediaImportPresets.json`.

### 4.2 `manifest.json`

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `formatVersion` | string | yes | Semver |
| `packageType` | string | yes | Always `"support"` |
| `exportedAt` | string | yes | ISO-8601 UTC |
| `replaceMissingFiles` | boolean | no | Default import behavior when local file is missing (`add`) |
| `files` | array | yes | Inventory |
| `provenance` | object | no | Generic `ContentProvenance` |

Inventory element:

| Field | Type | Notes |
|-------|------|-------|
| `path` | string | e.g. `Configurations/Looks.json` |
| `sha256` | string | SHA-256 of uncompressed entry bytes |

### 4.3 Portable document contracts (inside Configurations)

Agents MUST serialize these as JSON camelCase objects consistent with domain records:

| File role | Key fields |
|-----------|------------|
| Logical screens | `id`, `name`, `kind` (`audience` \| `stage`), `renderSize` |
| Looks | `id`, `name`, `screenRoutes[]` (`screenId`, `layers[]` with `layerKind`, `isEnabled`, `themeVariantId`, `maskId`), `clearGroups[]` |
| Stage layouts | `id`, `name`, `elements[]` (`kind`, `sourceId`, `properties`) |
| Clear groups | `id`, `name`, `layers[]` (`OutputLayerKind`) |
| Timers | `id`, `name`, `kind`, `duration`, `targetTime`, `allowsOverrun` |
| Messages / props | overlay template records (`id`, `name`, `kind`, `text`, tokens) — not live visibility |
| Macros | `id`, `name`, action batch descriptors (no secrets) |
| Labels | operator grouping/color labels |
| Show defaults | shared transition defaults, group label defaults, saved transition presets (`savedTransitions`: `id`, `name`, `type`, `duration`, `easing`, `parameters`) |
| Media import presets | scaling/crop/playback defaults |

Screen `kind` JSON: `audience` \| `stage`. Layer names match `OutputLayerKind` camelCase (`slide`, `media`, `announcements`, …).

### 4.4 Preview and import options

Preview change: `{ "kind", "path", "message", "isDestructive", "requiresConfirmation" }` where `kind` is `add` \| `replace` \| `unchanged` \| `conflict` \| `warning`.

`SupportPackageImportOptions.AllowDestructiveReplace` MUST be true to apply `replace` / destructive `conflict` resolutions.

### 4.5 Reconciliation

1. Load imported logical screens.
2. Match to local endpoints by operator-stable hints (name, `OutputScreenKind`) **without** copying packaged monitor ids (there must be none).
3. Unmatched screens get placeholder endpoints.
4. Looks continue to route by logical `screenId`.
5. Capture/NDI/SDI endpoints are created locally; packaged JSON may name logical capture screens but MUST NOT include device instance ids.

`Configurations/Screens.json` shape:

| Field | Notes |
|-------|-------|
| `screens[].id` | Stable logical id |
| `screens[].name` | Operator label |
| `screens[].kind` | `audience` \| `stage` |
| `screens[].renderSize` | `{ "width", "height" }` |
| `mappings[].screenId` | Logical screen |
| `mappings[].endpointIds` | Local ids **rewritten on import**; export MUST write `[]` or omit runtime ids |

### 4.6 Zip-slip and hashing

Reject an entry when any of these is true after normalizing `\` → `/`: the path is empty; it is absolute (`/` or `X:`); any segment is `..`; the combined extract path is not under the intended `Configurations/` root; the path is not `manifest.json` and does not start with `Configurations/`. SHA-256 is computed over uncompressed entry bytes (UTF-8 JSON as stored). Writers MUST emit deflate ZIP, UTF-8, no encryption.

### 4.7 Implementation types

`SupportPackageService`, `SupportPackageModels` (`SupportPackagePreview`, `SupportPackageImportOptions`), tests `SupportPackageServiceTests`.

## 5. Acceptance Criteria

- **AC-001**: Given a package whose zip contains `MachineState/Local.json`, when validated, then export/import **rejects** or strips it; local machine state is unchanged.
- **AC-002**: Given `files[].sha256` that does not match the entry, when imported, then that file is `conflict` or hard-fail, never applied as `unchanged`.
- **AC-003**: Given local `Looks.json` with a different hash, when previewed, then kind is `replace` or `conflict` and no write occurs until `AllowDestructiveReplace`.
- **AC-004**: Given missing local `Timers.json` and `replaceMissingFiles: true`, when imported with confirm, then the file is `add`ed under `Configurations/`.
- **AC-005**: Given successful import of screens, when reconciliation runs, then no monitor id from the package exists (none were packed) and screens bind to local or placeholder endpoints.
- **AC-006**: Given zip entry `Configurations/../../secrets.json`, when imported, then zip-slip rejection occurs.
- **AC-007**: Given export, when a file write fails after temp zip creation, then the destination `.cpsupport` is unchanged.
- **AC-008**: Given import, when complete, then library/playlist/presentation files are untouched.

## 6. Test Automation Strategy

- **Test levels**: unit (inventory hashing, forbidden-path rejection, preview classification, zip-slip); integration (export Configurations temp tree → import into isolated root + reconciliation stubs).
- **Frameworks**: xUnit + FluentAssertions.
- **Test data**: synthetic JSON files; never real credentials.
- **CI**: `ChurchPresenter.App.Tests/Services/Support/` on every PR.
- **Coverage**: all five preview kinds; hash mismatch; `AllowDestructiveReplace` gate; forbidden `MachineState/`; placeholder endpoint binding; atomic export.
- **Performance**: hash files as streams; do not load unrelated media.

## 7. Rationale & Context

Support configuration is what makes a second operator booth behave the same without cloning GPU and monitor topology. Looks are matrices of logical screens × layers; baking HWND would make packages non-portable. Inventory hashes make preview honest. Forbidding `MachineState/` and credentials is a hard security and portability boundary. Reconciliation is mandatory so import cannot “fail open” onto the wrong physical display.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: None for the zip. Local display/NDI/SDI enumeration is a **host** dependency used only during reconciliation.

### Third-Party Services

- **SVC-001**: None.

### Infrastructure Dependencies

- **INF-001**: Writable `Configurations/` directory; atomic zip replace.

### Data Dependencies

- **DAT-001**: Domain records in [spec-schema-domain-models.md](spec-schema-domain-models.md): `OutputScreen`, `OutputEndpoint`, `ScreenMapping`, `LookPreset`, `ClearGroup`, `StageLayout`, `TimerDefinition`/`TimerSnapshot` (snapshot not packaged), `OverlayContentState`.
- **DAT-002**: Must not depend on `.cpres` / library / playlist packages.

### Technology Platform Dependencies

- **PLT-001**: .NET ZIP + SHA-256 + camelCase JSON.

### Compliance Dependencies

- **COM-001**: Credentials and activation state MUST stay off portable media.

## 9. Examples & Edge Cases

```json
{
  "formatVersion": "1.0.0",
  "packageType": "support",
  "exportedAt": "2026-08-30T08:00:00.0000000Z",
  "replaceMissingFiles": false,
  "files": [
    {
      "path": "Configurations/Screens.json",
      "sha256": "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
    },
    {
      "path": "Configurations/Looks.json",
      "sha256": "6b86b273ff34fce19d6b804eff5a3f5747ada4eaa22f1d49c01e52ddb7875b4b"
    }
  ],
  "provenance": {
    "kind": "packageImport",
    "sourceSystem": "package",
    "sourceId": "support-export-2026-08-30",
    "canRefreshFromSource": false,
    "preserveLocalEdits": true
  }
}
```

`Configurations/Looks.json` (matrix sketch):

```json
{
  "looks": [
    {
      "id": "look-default",
      "name": "Default",
      "screenRoutes": [
        {
          "screenId": "screen-audience-main",
          "layers": [
            { "layerKind": "liveVideo", "isEnabled": true },
            { "layerKind": "media", "isEnabled": true },
            { "layerKind": "slide", "isEnabled": true },
            { "layerKind": "announcements", "isEnabled": false },
            { "layerKind": "props", "isEnabled": true },
            { "layerKind": "messages", "isEnabled": true },
            { "layerKind": "mask", "isEnabled": false }
          ]
        }
      ],
      "clearGroups": [
        { "id": "clear-all", "name": "Clear All", "layers": ["slide", "media", "announcements", "messages", "props", "liveVideo", "audio"] }
      ]
    }
  ]
}
```

Preview example: `{ "kind": "replace", "path": "Configurations/Looks.json", "message": "Local Looks.json differs.", "isDestructive": true, "requiresConfirmation": true }`.

**Edge cases:** empty `files` still a valid package. Extra unknown `Configurations/Foo.json` is imported as opaque JSON if listed in inventory. File in zip but missing from `files[]` is a `warning`. `nativeId` on endpoints MUST be stripped on export. Timer `displayValue` / running status MUST NOT be exported.

## 10. Validation Criteria

1. `packageType` is `support`; every `files[].path` is under `Configurations/` and zip-slip-safe.
2. No `MachineState/` entries; no credential-shaped fields in packaged JSON.
3. Inventory SHA-256 matches bytes.
4. Preview kinds limited to add/replace/unchanged/conflict/warning; replace gated by `AllowDestructiveReplace`.
5. Import does not write outside `Configurations/`.
6. Reconciliation produces placeholder or local bindings without packaged monitor ids.
7. Atomic export; one canonical write shape after migration.

## 11. Related Specifications / Further Reading

- [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)
- [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md)
- [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md)
- [spec-schema-domain-models.md](spec-schema-domain-models.md)
- [spec-design-import.md](spec-design-import.md)
