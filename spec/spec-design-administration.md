---
title: Administration, Portability, Diagnostics, and Offline Operation
version: 1.4
date_created: 2026-08-30
last_updated: 2026-09-17
owner: ChurchPresenter
tags:
  - design
  - administration
  - portability
  - winui
---

# Introduction

This specification defines the **target-state** administration model for ChurchPresenter on Windows (WinUI 3 / .NET): what is portable vs machine-local, preferences categories, `.cpsupport` and related packages, folder-repository sync with preview, diagnostics UI, recovery commands, UI localization, copyright **display** from local metadata, team use as **multiple libraries on one install**, and Offline Sunday. The product is unlocked; administration is configuration, not entitlement.

## 1. Purpose & Scope

**Purpose.** Keep church content movable between sanctuary PCs without dragging monitor ids, caches, or secrets — and keep a volunteer able to run a service with no WAN.

**Audience.** Agents implementing Settings, support packages, diagnostics, recovery, localization resources, and preference storage in Core/Application/WinUI.

**In scope.**

- Portable vs machine-local taxonomy.
- Preference categories: shared show config, user UI, machine binding, cache. **No** service-credential category for external services is required.
- Support import/export `.cpsupport`.
- Sync/migration via packages and an optional **folder repository** with preview (no required cloud vendor).
- Diagnostics UI (layers, selected vs live, Look, stage layout, endpoints, missing media, players, timers, capture, command log).
- Recovery commands.
- UI localization.
- Copyright display from **local** metadata + theme placement.
- Team operation = multiple libraries on one install (not multi-tenant cloud).
- Offline Sunday: all local features work without network; NDI/network APIs degrade with diagnostics.

**Out of scope.** Seats, activation, licensing, account clouds. External service credentials. macOS. Implementing a hosted sync service.

**Assumptions.** One Windows install can hold many libraries and playlists. Network is optional. RTMP/API secrets, when present, are machine-local.

## 2. Definitions

| Term | Definition |
|------|------------|
| **Portable content** | Documents and support records safe to copy: presentations (`.cpres`), libraries (`.cplibrary`), playlists (`.cpplaylist`), themes, support (`.cpsupport`), media **files** the operator chooses to include. |
| **Machine-local binding** | Display ids, window placement, SDI/NDI instance ids, audio device ids, capture devices, API bind address, RTMP keys, caches, recents. |
| **Support file** | Shared production config: logical screens, Looks, stage layouts, clear groups, timers, messages, props, macros, masks, labels, show defaults, import presets. |
| **`.cpsupport`** | ZIP (deflate) of `manifest.json` + `Configurations/*.json`. Never contains `MachineState/`. |
| **Folder repository** | Operator-chosen directory (local disk, USB, SMB, or a consumer cloud client folder such as OneDrive, Dropbox, or Google Drive) used as the content root or as a USB/SMB mailbox. Not a ChurchPresenter cloud and not a git repository. |
| **Cloud client folder** | A directory already synchronized by a vendor client on this PC. ChurchPresenter talks only to the filesystem; the client performs upload/download. |
| **Online-only file** | A cloud placeholder that is not fully present on disk. Treat as inaccessible until hydrated. |
| **Reconciliation** | After import, bind portable screens/devices to local endpoints; report unresolved bindings. |
| **Diagnostics UI** | Operator-facing health and live-truth surface (not only log files). |
| **Recovery command** | `LiveCommand` that restores prior payloads, remaps endpoints, relinks media, or resets a host/player. |
| **Offline Sunday** | Full local show (content, output to local displays, timers, overlays, macros, capture-to-disk) with network unplugged. |
| **Team on one install** | Multiple libraries (and playlists) in one user profile — e.g. Worship + Kids — not SaaS tenants. |

## 3. Requirements, Constraints & Guidelines

### Licensing

- **CON-ADM-001**: Do not implement licensing, seats, activation, or entitlement gates.

### Taxonomy

- **REQ-ADM-001**: Every persisted setting declares a portability class: `PortableShow`, `UserUi`, `MachineBinding`, or `Cache`.
- **REQ-ADM-002**: Portable show: logical screens (not display ids), Looks, stage layouts, clear groups, timers, message templates, props, macros, masks, labels, shared transition defaults, media import **presets** (future imports only).
- **REQ-ADM-003**: User UI: Show Controls feature **order**, editor density, preview which-screen, window layout, personal shortcuts, language override.
- **REQ-ADM-004**: Machine binding: `DisplayArea` ids, output window bounds, Blackmagic port ids, NDI sender/receiver names that are ephemeral, audio devices, capture devices, HTTP/TCP bind (localhost vs LAN), RTMP URLs/keys, MIDI/DMX maps.
- **REQ-ADM-005**: Cache: thumbnails, scene caches, prepared-cue disk tier, search indexes. Caches are never source of truth and never required in packages.
- **REQ-ADM-006**: Do **not** add a “service credentials” preference family for external services. Generic RTMP keys remain `MachineBinding` secrets.

### Packages and sync

- **REQ-ADM-010**: Export/import `.cpsupport` per [cpsupport v1](spec-schema-cpsupport-v1.md). Import writes only `Configurations/`; it does not overwrite presentations unless the operator also imports library/playlist packages.
- **REQ-ADM-011**: Import **preview** classifies each file: add, replace, unchanged, conflict, warning. Destructive replace requires an explicit option (`AllowDestructiveReplace`).
- **REQ-ADM-012**: After support import, run **reconciliation**: list logical screens with missing local endpoints, Looks that reference missing screens, layouts that reference missing timer ids, etc.
- **REQ-ADM-013**: Library/playlist/presentation packages (`.cplibrary`, `.cpplaylist`, `.cpres`) are the content migration path. Optional **folder repository**: operator selects a folder with the Windows folder picker. When that folder **is** the content root, the cloud or network client on the PC is the sync engine — ChurchPresenter SHALL NOT show a “Sync now” copy and SHALL NOT treat the folder as a git remote. Optional copy-preview (direction: into library / from library; categories: Libraries, Media, Playlists, Themes, Support Files) SHALL be available for a USB, SMB, or cloud-client mailbox that is **not** the live content root, with a dry-run report (names, replace behavior, missing-media risk, online-only placeholders skipped). The **Libraries** category SHALL include `Presentations/` because documents live there. Cloud folders may be used **as a folder**; ChurchPresenter must not depend on their APIs.
- **REQ-ADM-014**: `Replace My Files` / replace-in-repository behaviors must show a summary of deletions before execute.
- **REQ-ADM-015**: Settings **Library** SHALL let the operator pick the content root with the Windows folder picker (`Microsoft.Windows.Storage.Pickers.FolderPicker` with the host `WindowId`). Suggested start: Documents. On first install, with no `ContentRootBinding` path, the app SHALL use the starter Documents folder (REQ-CNT-018). After the operator picks a folder, persist that path in `ContentRootBinding` even when it equals the starter Documents folder, and use it on later launches. Settings SHALL offer **Choose** and **Open** (Explorer). Settings SHALL NOT offer Default, Reset, or any control that reverts to the starter folder. After a successful pick, the host SHALL add the folder to `FutureAccessList` (token `content-root`).
- **REQ-ADM-016**: When the content root sits under a detected cloud client folder, the **Library folder** card Description SHALL name the provider (OneDrive, Dropbox, Google Drive, iCloud, or other) on a second line under the path. ChurchPresenter SHALL NOT show “Sync now” and SHALL NOT claim it is syncing. If sampled files are online-only placeholders, that same Description SHALL say to keep files on this device. Do not add a second status card or instructional paragraph.
- **REQ-ADM-017**: Settings **Library** Media group SHALL use: **Copy imports** expander (`ManageMediaAutomatically` toggle on the header; copy-referenced as an inner card), **Missing media** expander (Relink file picker per row; Relink-all from search folders in the footer), **Search folders** expander (folder picker adding `MachineState` media search roots; auto-relink toggle on the header). Auto-relink on SHALL run search-folder relink at startup and when a search folder is added. Copy imports on SHALL copy new imports into `Media/Files/`; off SHALL store the original path. Turning Copy imports on MAY copy existing referenced files.

### Diagnostics UI

- **REQ-ADM-020**: A Diagnostics (or Support) surface must show at least:
  - Per layer: live vs cleared, payload identity, source-newer-than-live, source command/correlation.
  - **Selected vs live** (occurrence/slide id and resource stamp).
  - Active Look id and per-screen routing summary.
  - Per stage screen: layout assignment.
  - Endpoints: kind, health, missing driver/network.
  - Missing/unlinked media.
  - Players per transport lane (name, position, health).
  - Timers (state, overrun).
  - Capture (green/yellow/red, elapsed, destination).
  - Command log (recent `LiveCommand`s with source metadata).
- **REQ-ADM-021**: Health categories: render, endpoint, network, driver, media, command-rejected. Operator copy must suggest a next action (relink, remap, disable NDI, etc.).

### Recovery

- **REQ-ADM-030**: Recovery commands (all `LiveCommand`, `source: Recovery` or UI): restore `PriorPayload` for a layer where kept; relink media; remap screen to a different local display; reconnect NDI/SDI; reset a media/audio player; stop capture; clear a stuck overlay.
- **REQ-ADM-031**: Recovery must not require a debugger or log file. It may **open** Diagnostics.

### Localization

- **REQ-ADM-040**: UI strings (XAML/resources) are localizable. Documents store invariant ids and operator-authored text as authored.
- **REQ-ADM-041**: Timers/clocks honor 12/24-hour and culture for **system clock** providers; timer **duration entry** stays unambiguous h:m:s.
- **REQ-ADM-042**: Bible/theme generated text uses content language metadata when present; UI language is independent.

### Copyright display

- **REQ-ADM-050**: Presentations may store local copyright/author/publisher/year (and Bible translation credit) as **metadata**. Operators edit those fields in **Presentation info** ([spec-design-authoring.md](spec-design-authoring.md) AUTH-025, [spec-design-libraries-playlists.md](spec-design-libraries-playlists.md) LIB-051), not the empty Editor Inspector. Themes place copyright/reference fields. The renderer shows those fields when the theme includes them.
- **REQ-ADM-051**: There is **no** external reporting pipeline, auto-upload, or license-number validation service.

### Team and offline

- **REQ-ADM-060**: One install supports **multiple libraries** (and many playlists). This is the team model — not cloud tenants, not seats.
- **REQ-ADM-061**: **Offline Sunday:** with network disconnected, the operator can browse libraries, take slides/media/audio, run Looks on **local displays**, run stage layouts, timers, messages, props, macros, keyboard, capture **to disk**, and edit/save documents.
- **REQ-ADM-062**: When network is absent: NDI discovery/send, RTMP, HTTP LAN, TCP LAN, Network Link, and remote Control-over-LAN mark endpoints/sessions **Unhealthy** with diagnostics. The rest of the show continues. Localhost API may still work if bound to loopback.

- **GUD-ADM-001**: Settings must not be one flat JSON blob; split by portability class.
- **GUD-ADM-002**: Changing import presets does not rewrite existing cues.
- **PAT-ADM-001**: Packages + reconciliation, never “copy AppData blindly.”
- **PAT-ADM-002**: Diagnostics are product UI; logs are for agents after fail-fast.

### WinUI Settings and storage split

- **REQ-ADM-070**: Settings navigation groups pages by operator task, not by dump-all JSON. Hub sections (BodyStrong, sentence case): **Library**, **Show**, **App**. Library detail groups (BodyStrong): **Location**, **Media**, **Copy**, **Audit**. About on the hub SHALL match Windows settings: app name as Header, copyright as Description, version as expander Content. Output, Show, Edit, Reflow, Appearance, Integrations remain separate detail pages. Agents must not dump all settings into one `settings.json`. Do not change hub card layout or the ~1008 px column when editing Library items.
- **REQ-ADM-078**: Settings chrome SHALL follow WinUI Gallery `SettingsPage`: full-page scroll, content max width about 1000–1100 px, **centered in the window**, `SettingsCard` / `SettingsExpander`. Stack cards with **4 px** spacing. Section headers SHALL use BodyStrong with margin `1,30,0,6`. Each card SHALL have a **HeaderIcon**, a **Header** that names the setting (e.g. App theme, not Theme), and a short **Description** line under the header. Do not add page-intro paragraphs or extra section labels that only repeat the card header. Theme combo options SHALL be Light, Dark, and Use system setting. Toggles sit in the card content with the default Off/On labels and MUST NOT repeat the card header as `OnContent`/`OffContent`.
- **REQ-ADM-071**: `.cpsupport` export/import UI lives in Settings / Support. Preview is mandatory before apply. `SupportPackageService` is the only ZIP writer.
- **REQ-ADM-072**: Diagnostics may be a Show overlay (`Ctrl+,` or Help) **and/or** a Settings detail. It binds to a diagnostics **query**, not to private fields of `ProgramRenderService`.
- **REQ-ADM-073**: Recovery buttons on Diagnostics enqueue `LiveCommand` with `source: Recovery`. They must not call `MediaPlayer.Dispose` from XAML except through the host adapter invoked by the executor.
- **REQ-ADM-074**: Language is UserUi (`Windows.Globalization` / `.resw`). Restart may be required if WinUI cannot hot-swap; if so, the UI must say so. Slide text is not translated by this setting.
- **REQ-ADM-075**: Content root (libraries, presentations) is operator-configurable path (portable-friendly). Machine caches stay under packaged local state.
- **REQ-ADM-076**: Error codes: `PackageCorrupt`, `ManifestMismatch`, `DestructiveReplaceBlocked`, `UnresolvedBinding`, `RepositoryNotFound`, `OfflineNetworkFeature`.
- **REQ-ADM-077**: Logging for agents: `.agent-logs/debug-output-*.log` when launched with `--debug-output`. Diagnostics UI is for operators; both must not be the only place a failure exists.

### Offline Sunday feature matrix

| Feature | Offline |
|---------|---------|
| Libraries, playlists, editor, take-live local displays | Works |
| Looks, stage, timers, messages, props, macros, keyboard | Works |
| Capture to disk | Works |
| NDI, RTMP, LAN HTTP/TCP, Network Link, LAN Control | Degraded + diagnostic |
| Localhost API if bound to loopback | Works |
| Bible generate from local files | Works |
| External sign-in | None required |

## 4. Interfaces & Data Contracts

### Settings categories (storage)

| Class | Examples | Travels in `.cpsupport` |
|-------|----------|-------------------------|
| PortableShow | Looks, logical screens, layouts, macros, … | Yes |
| UserUi | Feature order, language | No (optional user roaming file later; not required) |
| MachineBinding | Display ids, bind address, RTMP key | No |
| Cache | Thumbnails | No |

### `.cpsupport` manifest (normative with format doc)

```json
{
  "formatVersion": "1.0.0",
  "packageType": "support",
  "exportedAt": "2026-08-30T12:00:00.0000000Z",
  "replaceMissingFiles": false,
  "files": [{ "path": "Configurations/Looks.json", "sha256": "…" }]
}
```

Forbidden archive entries: `MachineState/**`, credentials, display ids.

### Import preview row

```json
{
  "path": "Configurations/Looks.json",
  "classification": "Replace",
  "warnings": ["Look look_stream references missing screen scr_old"]
}
```

### Folder repository dry-run

```json
{
  "categories": ["Libraries", "SupportFiles"],
  "actions": [{ "op": "Add", "name": "Easter.cpres" }, { "op": "DeleteLocal", "name": "Old.theme", "requiresConfirm": true }],
  "missingMedia": 3
}
```

### Diagnostics snapshot (query)

```json
{
  "selection": { "presentationId": "p1", "slideId": "s2", "isLive": false },
  "layers": [{ "kind": "Slide", "cleared": false, "sourceNewerThanLive": true, "correlationId": "…" }],
  "activeLookId": "look_sunday",
  "stage": { "scr_confidence": "layout_band" },
  "endpoints": [{ "id": "ep_ndi", "health": "Unhealthy", "reason": "NoNetwork" }],
  "missingMedia": [{ "assetId": "a1", "displayName": "walkin.mp4" }],
  "capture": { "status": "Green", "elapsedMs": 120000 },
  "commandLog": [{ "kind": "ClearLayer", "source": "Keyboard", "correlationId": "…" }]
}
```

### Recovery kinds (illustrative)

`RestorePriorPayload`, `RelinkMediaAsset`, `RemapEndpoint`, `ReconnectNdi`, `ReconnectSdi`, `ResetPlayer`, `StopCapture`.

WinUI: Settings pages under `Views/Settings/`; diagnostics may be a Settings detail or Show overlay. Application: `SupportPackageService`, settings services split by class.

### Copyright block (display only)

Align with authoring: optional `title`, `authors[]`, `year`, `licenseText` on the presentation (and translation credit on generated Bible slides). Theme tokens bind these fields. No reporting file, no network post.

### Repository category enum

`Libraries`, `Media`, `Playlists`, `Themes`, `SupportFiles`. Media copy follows managed vs referenced policy: referenced files may be skipped with warnings (missing-media risk in dry-run).

### Diagnostics command log item

```json
{
  "sequenceId": 1842,
  "kind": "ClearGroup",
  "source": { "type": "Remote", "detail": "tablet-2" },
  "correlationId": "…",
  "result": "Accepted",
  "intentTimestamp": "2026-08-30T18:01:02.000Z"
}
```

## 5. Acceptance Criteria

- **AC-ADM-001**: Given a `.cpsupport` export, When inspected as ZIP, Then no monitor ids, RTMP keys, or `MachineState` entries exist.
- **AC-ADM-002**: Given import preview with conflicts, When the operator proceeds without `AllowDestructiveReplace`, Then conflicting files are not overwritten.
- **AC-ADM-003**: Given imported Looks for “Main Room” and no matching HDMI, When reconciliation runs, Then Diagnostics lists an unbound screen and local preview still works via placeholder.
- **AC-ADM-004**: Given two libraries “Worship” and “Kids” on one install, When the operator switches libraries, Then both remain on disk and neither requires an account.
- **AC-ADM-005**: Given network adapter disabled, When the operator takes slides live to a local display, Then output works; NDI endpoint is Unhealthy; capture to disk still starts.
- **AC-ADM-006**: Given Diagnostics open, When a slide is selected but a different slide is live, Then the UI shows selected ≠ live.
- **AC-ADM-007**: Given Clear Slide with prior payload kept, When RestorePriorPayload runs, Then the previous slide payload returns without changing playlist selection.
- **AC-ADM-008**: Given a theme with a copyright field and local metadata on the presentation, When the slide is live, Then the copyright string appears at the theme placement. No report file is generated.
- **AC-ADM-009**: Given UI language set to a supported locale, When Settings and Show Controls labels render, Then they use resource strings, not hardcoded English (operator-authored slide text unchanged).
- **AC-ADM-010**: Given a folder repository dry-run that would delete local unique files, When `Replace My Files` is unchecked, Then unique locals remain; when checked and confirmed, Then the summary listed deletions occur.
- **AC-ADM-011**: Given HTTP LAN bind off (default localhost), When the network is up, Then LAN Control does not bind; Diagnostics does not claim an external-service “signed out” state (no external-service row exists).
- **AC-ADM-012**: Given a content root under `OneDrive\Documents`, When Settings → Library opens, Then the Folder card Description names OneDrive under the path and does not show a ChurchPresenter “Sync now” control. Folder copy SHALL stay disabled while the mailbox path equals the content root.
- **AC-ADM-013**: Given online-only placeholder files in the content root, When Settings → Library opens, Then the page reports that some library files are not fully on this PC.
- **AC-ADM-014**: Given missing media in the library, When the operator adds a search folder that contains the file, Then the asset relinks and the missing row clears (REQ-ADM-017, REQ-FIL-008).
- **AC-ADM-015**: Given Settings hub, When the page is shown, Then groups are Library / Show / App with SettingsCard rows and no extra description under the hub title.
- **AC-ADM-016**: Given Settings → Library, When the page is shown, Then Location has Choose and Open only — no Default, Reset, or revert-to-Documents control (REQ-ADM-015).

## 6. Test Automation Strategy

- **Test levels**: Unit — portability classification, `.cpsupport` zip membership, import preview taxonomy, reconciliation warnings, diagnostics projection (selected vs live), Offline Sunday feature flags (network-dependent kinds marked degraded). App tests for `SupportPackageService`. Packaged: Settings export/import round-trip without leaking machine ids.
- **Frameworks**: xUnit, FluentAssertions. Temp directories for ZIP tests.
- **Coverage**: Packaging and diagnostics tagged `ADM`. Assert CON-ADM-001 by ensuring no license/activation types in Application public settings surface (architectural test or checklist in reference-area tests).
- **CI**: Core + App tests. Do not require network.

## 7. Rationale & Context

Churches copy a USB stick to a backup PC at 7:55 a.m. If support files include GPU display ids, Looks die. If they omit Looks, the stream lower-third is wrong. The taxonomy exists so agents never dump `%LocalAppData%`.

Licensing is omitted so Offline Sunday is a configuration problem, not an activation problem. Team “seats” in the real building are extra libraries and extra volunteers on the same PC — not tenants.

Diagnostics are how a second operator recovers without an engineer. Command log + selected vs live answers the two classic failures: “I clicked the wrong slide” and “someone’s tablet cleared media.”

Copyright **display** is a theme/layout duty using data already on the document.

Folder repositories cover USB and church file servers without picking a cloud vendor. Preview prevents “Replace My Files” from wiping Kids church accidentally.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-ADM-001**: NTFS/SMB/USB filesystem for packages and optional repositories.

### Third-Party Services

None required. Operators may point a repository at a consumer cloud **folder**; ChurchPresenter talks only to the filesystem.

### Infrastructure Dependencies

- **INF-ADM-001**: `SupportPackageService`, collection package services, split settings stores.
- **INF-ADM-002**: WinUI resource `.resw` (or equivalent) for UI localization.

### Data Dependencies

- **DAT-ADM-001**: Format specs: `.cpres`, `.cplibrary`, `.cpplaylist`, `.cpsupport`.
- **DAT-ADM-002**: Live diagnostics from output, stage, automation, media graph.

### Technology Platform Dependencies

- **PLT-ADM-001**: Windows packaged app local state vs portable content root.

### Compliance Dependencies

- **COM-ADM-001**: Copyright **display** only. No automated reporting integration.

## 9. Examples & Edge Cases

**USB migration.** Export `.cplibrary` (with media) + `.cpsupport` + `.cpplaylist`. On the new PC: import library, import support, reconcile Main Room to the new HDMI, leave NDI unbound until network exists.

**Replace My Files.** Dry-run lists 12 replacements and 2 local-only presentations. Unchecked: local-only kept. Checked: confirm dialog shows the 2 deletions.

**Cache after copy.** Thumbnails miss on first open; cards still appear from manifest (`media` drawer rules). Cache rebuild is background.

**RTMP key.** Stored in machine secret store. `.cpsupport` does not contain it. New machine must re-enter the key.

**Unhealthy NDI on Offline Sunday.** Show page output health yellow/red on the NDI row; Main HDMI green; take-live still < warm budget on local display.

**Multiple libraries.** Switching from Worship to Kids does not unload Looks; Looks are support-scoped, not library-scoped, unless a future spec says otherwise. v1: support is workspace-global; libraries are content partitions.

**Localization vs lyrics.** Spanish UI + English slide text is valid. Bible module language is content metadata.

**No required external rows.** Settings has no Integrations sign-in. Empty Integrations section is preferable to disabled-looking tiles.

**Two PCs USB.** `.cpsupport` + `.cplibrary` is enough for Looks + songs. Display remap is expected. MIDI maps stay behind and must be recreated (machine-local).

**Corrupt ZIP.** Import fails with `PackageCorrupt`; no partial Configuration writes.

**Selected vs live stamp.** Same slide id with newer `ResourceStamp` after Editor save: Diagnostics shows source-newer-than-live; audience still shows frozen payload until retake.

**Language + 24-hour clocks.** UI French + stage clock 24-hour is valid; timer duration entry remains numeric h:m:s.

**Agent anti-patterns.** Do not add ActivationPage. Do not serialize `DisplayArea.Id` into `.cpsupport`. Do not implement automated reporting. Do not require internet for take-live. Do not use a cloud vendor SDK for sync. Do not store RTMP keys in support JSON.

## 10. Validation Criteria

1. CON-ADM-001 holds: no licensing feature.
2. Portability classes are explicit; `.cpsupport` excludes machine state.
3. Import preview + reconciliation exist.
4. Folder repository is optional and filesystem-only.
5. Diagnostics include the required live-truth fields and command log.
6. Recovery commands use the bus.
7. UI can localize; copyright display is local metadata + theme.
8. Multiple libraries on one install; no tenant cloud.
9. Offline Sunday proven by tests/checklist: local features work; network features degrade.
10. Tests tagged `ADM`; packaged Settings verification when UI changes (`spec-process-verification.md`).

## 11. Related Specifications / Further Reading

- [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)
- [spec-design-stage-operator.md](spec-design-stage-operator.md)
- [spec-design-automation-control.md](spec-design-automation-control.md)
- [spec-process-implementation-roadmap.md](spec-process-implementation-roadmap.md)
- [spec-process-verification.md](spec-process-verification.md)
- [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md)
- [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md)
- [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md)
- [spec-architecture-content.md](spec-architecture-content.md)
- [spec-architecture-file-access.md](spec-architecture-file-access.md)
