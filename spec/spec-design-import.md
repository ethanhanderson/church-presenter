---
title: ChurchPresenter One-Way Import (Text, Office, ProPresenter)
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-04
owner: ChurchPresenter
tags: [design, app]
---

# Introduction

This specification defines target-state **one-way convenience import** into ChurchPresenter native documents. Native save and export use only ChurchPresenter schemas. Importers map text/lyrics, Office Open XML presentations, and ProPresenter packages/documents onto those schemas, record provenance, and produce an import report. The product SHALL NOT write ProPresenter formats and SHALL NOT call external services during import. Archives are untrusted.

## 1. Purpose & Scope

**Audience:** coding agents implementing import UI, parsers, media copy/relink, and import reports.

**In scope:** `.txt` / `.text` / optional `.rtf` lyrics; required `.pptx`; ProPresenter presentation documents/bundles, libraries, playlists, and parseable support-like configs; preview UI; provenance `ProPresenterImport` / `TextImport` / `OfficeImport`; security limits; mapping rules and skip behavior.

**Out of scope:** Native `.cpres` / `.cplibrary` / `.cpplaylist` / `.cpsupport` read/write (schema specs); library ownership UX except choosing a destination ([spec-design-libraries-playlists.md](spec-design-libraries-playlists.md)); authoring after import ([spec-design-authoring.md](spec-design-authoring.md)); Media Bin cue defaults after file import ([spec-design-media-audio.md](spec-design-media-audio.md)).

**Assumptions:** WinUI 3 / .NET 10; native formats are fully featured; import is lossy-tolerant convenience; `.ppt` binary is not required.

## 2. Definitions

| Term | Meaning |
|---|---|
| **Native schema** | ChurchPresenter `.cpres`, `.cplibrary`, `.cpplaylist`, `.cpsupport` JSON/zip as specified in schema specs. |
| **Importer** | Read-only parser + mapper that emits native documents and an import report. |
| **Import report** | Structured log: created ids, copied media bytes, warnings, skipped/unmapped items, security rejects. |
| **Provenance** | Document field recording importer kind, source filename, optional source hash, UTC time. |
| **ProPresenterImport** | Provenance kind for mapped ProPresenter documents/packages. |
| **Opaque metadata** | Unmapped effect/action payload stored for round-trip inside native extension data; not executed. |
| **Zip-slip** | Archive entry whose path would escape the extract root (`..`, absolute, drive letters). |
| **Preview** | Pre-commit UI: item counts, media copy size, warnings, destination library/playlist. |
| **Managed vs referenced** | Media copy policy from [spec-design-media-audio.md](spec-design-media-audio.md) applied to imported binaries. |

## 3. Requirements, Constraints & Guidelines

### Native vs import boundary

- **IMP-001**: Save, Save As, autosave, library/playlist/support export, and package writers SHALL emit only ChurchPresenter schemas. They SHALL NOT write ProPresenter document, bundle, library, playlist, or support formats.
- **IMP-002**: Import SHALL be one-way. After mapping, the operator edits native documents only. There is no “export back to ProPresenter.”
- **IMP-003**: Import SHALL NOT call external services or require network access. Credentials SHALL NOT be collected by import dialogs.
- **IMP-004**: Native package import (`.cpres`/`.cplibrary`/`.cpplaylist`/`.cpsupport`) is not this spec’s mapper; those flows follow schema specs and [spec-design-libraries-playlists.md](spec-design-libraries-playlists.md) / [spec-design-administration.md](spec-design-administration.md). This spec covers **foreign** sources only.

### Preview, destination, commit

- **IMP-005**: Before writing, Import preview SHALL show: source filename(s), importer kind, presentation/slide/item counts, media file count and estimated copy size, destination library (required for new presentations), optional destination playlist, warning count, skip count, security status.
- **IMP-006**: Cancel SHALL write nothing. Confirm SHALL be transactional per source: either the native documents for that source are committed with a report, or the source is rolled back and the report records failure. Partial success across a multi-file drop SHALL commit successful files and report failed ones without crashing.
- **IMP-007**: New presentations SHALL use [spec-design-libraries-playlists.md](spec-design-libraries-playlists.md) naming (`Presentations/{Title}.cpres`, `_2` suffix) and new ids. Playlist add SHALL be occurrence refs after documents exist.
- **IMP-008**: Media bytes SHALL follow Manage Media Automatically: managed copy into app storage, or referenced original path if that setting is off and the source path remains reachable. Bundle extracts SHALL copy into managed storage (referenced-to-temp SHALL not be the durable policy).
- **IMP-009**: Every created presentation SHALL store provenance: `kind` (`TextImport` | `OfficeImport` | `ProPresenterImport`), `sourceFileName` (filename only, not full operator home path unless the operator enables “include full path”), optional `sourceSha256`, `importedAt`.

### Text / lyrics importer

- **IMP-010**: The text importer SHALL accept `.txt` and `.text` (UTF-8 with BOM sniff; fallback UTF-8 then system ANSI with replacement). `.rtf` SHALL be optional: if the host can extract plain text cheaply, import it; otherwise report skipped with reason `RtfNotSupported` and still allow `.txt`.
- **IMP-011**: Blank-line runs (one or more empty lines) SHALL split slides. Consecutive non-empty lines SHALL join one slide with line breaks preserved.
- **IMP-012**: A line that matches recognizable group labels (case-insensitive, optional colon/number): `Verse`, `V`, `Chorus`, `C`, `Bridge`, `Pre-Chorus`, `Prechorus`, `Tag`, `Intro`, `Ending`, `Refrain`, `Interlude`, `Instrumental`, `Reading`, `Vamp` SHALL start a group with that label and SHALL NOT be copied as lyric text. Unrecognized files SHALL produce a single default group (e.g. `Default`).
- **IMP-013**: Leading `Title:` / `Author:` / `Copyright:` lines at file start SHALL map to presentation title and copyright block fields ([spec-design-authoring.md](spec-design-authoring.md)). They SHALL NOT become slides.
- **IMP-014**: Chord-pro-like `[C]` tokens MAY be stripped from body text with a warning `ChordsStripped`. The importer SHALL NOT invent a chord-chart stage document.
- **IMP-015**: Empty file SHALL fail preview with `EmptySource` and create nothing. File > text size cap (IMP-041) SHALL reject.

### Office presentations (`.pptx`)

- **IMP-016**: `.pptx` (Office Open XML) SHALL be a required importer. Legacy `.ppt` binary SHALL NOT be required. If a `.ppt` is offered, preview MAY say `LegacyPptNotSupported` and offer no commit, unless a cheap existing converter is already in-tree—do not add a dependency solely for `.ppt`.
- **IMP-017**: Each PPTX slide SHALL map to one ChurchPresenter slide. Slide title placeholder SHALL map to a title text block; body placeholders to body text blocks; additional text shapes to extra text objects. Reading order SHALL follow slide XML order.
- **IMP-018**: Pictures SHALL become media assets (managed or referenced per IMP-008) and slide-element media nodes with bounds mapped from EMU to presentation DIPs. Missing embed parts SHALL skip the image with report `MissingPptxImage` and keep the slide.
- **IMP-019**: Notes SHALL map to slide notes. Hidden PPTX slides SHALL import as disabled slides (enabled=false).
- **IMP-020**: Animations, morph, OLE, SmartArt (beyond flattened pictures), transitions without a ChurchPresenter equivalent, and VBA SHALL be ignored for execution. Text and images SHALL still import. Unmapped animations SHALL be listed as skipped (`UnsupportedAnimation`) and MAY be stored as opaque metadata.
- **IMP-021**: Presentation slide size SHALL map to `.cpres` `slideSize`. Theme colors MAY approximate fills; exact PowerPoint theme fidelity is not required. Fonts not installed SHALL keep family names for relink; embed fonts from PPTX when present and licensed-as-embeddable.
- **IMP-022**: Password-protected PPTX SHALL fail preview with `EncryptedOffice` and SHALL NOT attempt password brute force.

### ProPresenter importer

- **IMP-023**: The ProPresenter importer SHALL accept presentation documents, presentation bundles (with media), library packages, playlist packages, and support-like configuration files **when parseable**. Unrecognized versions SHALL skip with `UnsupportedProPresenterVersion` and SHALL NOT crash.
- **IMP-024**: Mapped fields SHALL include: presentation title, slides, text objects, groups/arrangements when present, notes, basic transitions if an equivalent exists, media refs/binaries, playlist order, headers if present, destination/arrangement when present. Slide **objects** SHALL map from ProPresenter `Graphics.Element` (path, fill including gradient/media/live/web, stroke, object shadow, feather, flip, opacity) plus `Text` (runs from RTF, glyph stroke/shadow, scale behavior) and in-scope `DataLink` values per [spec-architecture-slide-objects.md](spec-architecture-slide-objects.md) §4.4. Output: native models only.
- **IMP-025**: Provenance SHALL be `ProPresenterImport` with `sourceFileName` (and bundle entry name when relevant). Do not store operator account tokens from the source.
- **IMP-026**: Unsupported effects, unknown actions, MIDI maps, vendor-specific objects, RSS/file network feeds, and unmapped timeline ops SHALL be skipped or stored as opaque `extensionData` under a versioned key. The import report SHALL list each skipped/unmapped item (id/name, reason code). Execution SHALL never throw unhandled exceptions to the UI thread; catch, record, continue.
- **IMP-027**: Media inside bundles SHALL copy per IMP-008. Path refs SHALL attempt relink via media search paths ([spec-design-media-audio.md](spec-design-media-audio.md)). Still-missing media SHALL import cues/assets as missing (gray/question thumbnails), not fail the whole presentation.
- **IMP-028**: Library import SHALL create a new ChurchPresenter library and owned `.cpres` files (new ids). Playlist import SHALL create a new playlist; presentations land in `Presentations/` without auto library ownership unless the operator checks “add imported presentations to library L” on preview.
- **IMP-029**: Support-like configs (Looks, screens, stage layouts, clear groups, timers, messages, props, macros, masks) SHALL map into `.cpsupport` records when fields exist in [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md). Monitor ids and device ids SHALL be dropped (machine-local). Unmapped support keys SHALL skip with report lines.
- **IMP-030**: ProPresenter media bins MAY map to Media/Audio Bin cues when the cue schema is understood; otherwise import files as assets and report `BinStructurePartial`.
- **IMP-031**: The importer SHALL NOT invoke ProPresenter, SHALL NOT require it installed, and SHALL NOT write into ProPresenter user folders.

### Report, UX, placement

- **IMP-032**: Import report SHALL be viewable after commit and savable as UTF-8 text. Fields per line: severity (`info`|`warning`|`skip`|`error`), code, human message, source locator (slide/entry).
- **IMP-033**: Crash of a parser on one entry SHALL be treated as that entry `error` + continue. Process-killing faults SHALL be avoided via size caps and safe zip APIs.
- **IMP-034**: WinUI: import wizard/preview under `Features/Show/Dialogs` or `Features/Settings` package area; view models `ViewModels/Import`. Parsers and mappers in `ChurchPresenter.Application/Services/Import` (no WinUI types). Zip primitives may live in Core if reusable and UI-free.
- **IMP-035**: Multi-file drop SHALL classify by extension/sniff: text, pptx, ProPresenter signatures, native schemas (hand off to native import), unknown (`UnknownFormat` skip).

### Security

- **IMP-036**: All zip-based sources (pptx, ProPresenter bundles/packages, nested zips) SHALL be treated as untrusted. Extract paths SHALL be canonicalized; entries with `..`, rooted paths, drive letters, or paths that do not stay under the extract root SHALL be rejected (`ZipSlip`) and SHALL NOT extract.
- **IMP-037**: Caps (configurable, with hard maximums): max archive bytes, max uncompressed total, max entry count, max single entry bytes, max compression ratio. Exceeding a cap SHALL fail that source with `ArchiveLimit` and extract nothing for that source.
- **IMP-038**: Zip bombs, nested zip recursion beyond one safe inner level for known container formats, and symbolic-link entries SHALL be rejected.
- **IMP-039**: Extract SHALL use a unique temp directory under the app cache, then move committed files to content root. Temp SHALL be deleted on cancel/failure.
- **IMP-040**: XML (PPTX, USFM-not-in-this-spec, ProPresenter XML/JSON) SHALL be parsed with DTD/external entity resolution disabled.
- **IMP-041**: Text files SHALL have a max byte size. PPTX/ProPresenter SHALL use IMP-037 caps. Image/media copied from archives SHALL be type-sniffed; unexpected executables (`.exe`, `.dll`, `.ps1`, `.bat`) SHALL be skipped (`BlockedFileType`).

### Mapping tables, encodings, duplicates, progress

- **IMP-042**: Text encoding sniff order SHALL be: UTF-8 BOM, UTF-16 LE/BE BOM, UTF-8 valid, then Windows-1252 with replacement. Replacement characters SHALL add warning `EncodingFallback`.
- **IMP-043**: RTF optional path SHALL extract Unicode text only (no OLE). If RTF has pictures, pictures SHALL be skipped with `RtfImageSkipped` unless a cheap extractor exists.
- **IMP-044**: Duplicate imported titles in one batch SHALL still get unique filenames (`_2`) and unique ids. Reports SHALL list both.
- **IMP-045**: PPTX notes in HTML SHALL be flattened to plain/rich text the notes control supports. Unknown list numbering SHALL become line breaks.
- **IMP-046**: PPTX tables SHALL import as text objects (cells joined) or skip with `UnsupportedTable` if unreadable; never crash.
- **IMP-047**: ProPresenter group colors and arrangement names SHALL map when present. Missing arrangements SHALL yield a single default arrangement of all groups in file order.
- **IMP-048**: ProPresenter slide actions that map to ChurchPresenter kinds (media cue, look change, timer start/stop, clear layer, macro by name if a same-named macro exists after support import) SHALL import; others skip. Name-matched macros SHALL warn `MacroMatchedByName`.
- **IMP-049**: Progress UI SHALL be cancellable. Cancel during copy SHALL delete temp extract and any documents from that source not yet catalog-committed.
- **IMP-050**: Import report codes SHALL be stable strings: `EmptySource`, `RtfNotSupported`, `ChordsStripped`, `LegacyPptNotSupported`, `MissingPptxImage`, `UnsupportedAnimation`, `EncryptedOffice`, `UnsupportedProPresenterVersion`, `ZipSlip`, `ArchiveLimit`, `BlockedFileType`, `UnknownFormat`, `NestedZip`, `BinStructurePartial`, `MacroMatchedByName`, `EncodingFallback`, `UnsupportedTable`, `RtfImageSkipped`, `UnsupportedEffect`, `SkippedPartnerDataLink`, `SkippedNetworkFeed`.
- **IMP-051**: Preview estimated copy size SHALL use uncompressed sizes when declared, else compressed size × 2 as a conservative hint flagged `SizeEstimate`. Confirm MAY still hit `ArchiveLimit` if actual inflate exceeds caps.
- **IMP-052**: Operators MAY re-run import on the same file. The product SHALL create new ids by default, not overwrite, unless “replace presentations with same title in library L” is checked. Replace SHALL confirm occurrence counts.
- **IMP-053**: JSON/XML bombs (deeply nested objects beyond a depth cap) SHALL fail `ArchiveLimit` / `ParseDepth`.
- **IMP-054**: Import SHALL publish content-change events only after successful catalog commit. Live freeze rules still apply ([spec-design-authoring.md](spec-design-authoring.md)).

### Constraints, guidelines, patterns

- **IMP-CON-001**: No ProPresenter writer, sync-to-ProPresenter, or round-trip test that emits ProPresenter bytes.
- **IMP-CON-002**: No external-service call during import (IMP-003).
- **IMP-CON-003**: Import SHALL NOT replace frozen live payloads; it only creates/updates documents and invalidates source cues.
- **IMP-GUD-001**: Prefer skip + report over guessing destructive mappings (e.g. do not convert unknown actions into Clear All).
- **IMP-GUD-002**: Keep mapping tables versioned in code so new ProPresenter fields default to skip, not crash.
- **IMP-PAT-001**: Sniff → preview plan → operator confirm → map → persist native → content change bus → show report.
- **IMP-SEC-001**: Source full paths SHALL NOT be uploaded anywhere; provenance default is filename only.

## 4. Interfaces & Data Contracts

```csharp
public enum ImportKind { Text, OfficePptx, ProPresenter, NativeHandOff, Unknown }

public sealed record ImportPreview(
    ImportKind Kind,
    string SourceFileName,
    int PresentationCount,
    int SlideCount,
    int MediaFileCount,
    long EstimatedCopyBytes,
    IReadOnlyList<ImportIssue> Issues,
    string? SuggestedTitle);

public sealed record ImportIssue(string Severity, string Code, string Message, string? Locator);

public sealed record ImportCommitRequest(
    string DestinationLibraryId,
    string? DestinationPlaylistId,
    bool AddPresentationsToLibrary,
    bool CopyMediaManaged);

public sealed record ImportResult(
    IReadOnlyList<string> CreatedPresentationIds,
    string? CreatedPlaylistId,
    IReadOnlyList<ImportIssue> Report);

public interface IImportService
{
    Task<ImportPreview> PreviewAsync(string path, CancellationToken ct);
    Task<ImportResult> CommitAsync(string path, ImportCommitRequest request, CancellationToken ct);
}
```

Provenance JSON fragment: `{ "kind": "ProPresenterImport", "sourceFileName": "Sunday.pro", "importedAt": "2026-08-30T12:00:00Z" }`.

| Sniff | Importer |
|---|---|
| `.txt`, `.text` | Text |
| `.rtf` | Text if extractor present; else skip |
| `.pptx` (zip + `[Content_Types].xml`) | Office |
| `.ppt` | Reject unless cheap converter exists |
| ProPresenter signatures / known extensions / plist+media layout | ProPresenter |
| `.cpres`, `.cplibrary`, `.cpplaylist`, `.cpsupport` | Native hand-off |
| Other | `UnknownFormat` |

Hard maximums (settings may lower, not raise): archive 512 MB, uncompressed 2 GB, entries 10_000, single entry 512 MB, ratio 100:1, XML depth 64.

`IImportService.PreviewAsync` SHALL be side-effect free on the catalog. `CommitAsync` SHALL call preview-equivalent validation again (TOCTOU) before write.

## 5. Acceptance Criteria

- **AC-001**: Given a `.cpres` save after any import, When the file is inspected, Then it matches ChurchPresenter schema and contains no ProPresenter write format (IMP-001, IMP-002).
- **AC-002**: Given lyrics with blank-line splits and `Chorus` labels, When imported, Then multiple slides exist in a Chorus group and label lines are not lyrics (IMP-011, IMP-012).
- **AC-003**: Given unlabeled lyrics, When imported, Then one default group contains all slides (IMP-012).
- **AC-004**: Given a `.pptx` with title, body, image, and an animation, When committed, Then text and image exist, animation is skipped in the report, and the process does not crash (IMP-017, IMP-018, IMP-020).
- **AC-005**: Given `.ppt` binary only, When previewed, Then `LegacyPptNotSupported` (or equivalent) and no documents are created (IMP-016).
- **AC-006**: Given a ProPresenter bundle with unknown effects, When imported, Then native slides exist, provenance is `ProPresenterImport` with source filename, and the report lists skipped effects (IMP-024–026).
- **AC-007**: Given a zip entry `../../Windows/win.ini`, When preview/commit runs, Then `ZipSlip` is reported and no file is written outside extract root (IMP-036).
- **AC-008**: Given import preview, When the operator cancels, Then no library/playlist/media files are added (IMP-006).
- **AC-009**: Given Manage Media on, When PPTX images import, Then bytes land in managed storage and the presentation references those assets (IMP-008).
- **AC-010**: Given a parser exception on slide 12 of 40, When import continues, Then slides 1–11 and 13–40 commit if valid and the report contains an error for 12 (IMP-026, IMP-033).
- **AC-011**: Given import UI, When committed, Then no external-service HTTP client is constructed (IMP-003).
- **AC-012**: Given encrypted PPTX, When previewed, Then `EncryptedOffice` and zero commits (IMP-022).
- **AC-013**: Given two files both titled Welcome in one batch, When committed, Then `Welcome.cpres` and `Welcome_2.cpres` exist with distinct ids (IMP-044).
- **AC-014**: Given UTF-16 lyrics with BOM, When imported, Then slides parse without `EncodingFallback` or with it only if body still required replacement (IMP-042).
- **AC-015**: Given replace-same-title unchecked, When re-importing, Then a second presentation is created (IMP-052).
- **AC-016**: Given a mapped timer-start action from ProPresenter, When the presentation is later taken live, Then the action is a native ActionBatch kind, not an opaque no-op (IMP-048).
- **AC-017**: Given cancel during media copy, When the dialog closes, Then temp dirs are gone and catalog has no partial presentation from that source (IMP-049).
- **AC-018**: Given a `.exe` inside a bundle, When extracting, Then `BlockedFileType` and the presentation still imports other media (IMP-041).

## 6. Test Automation Strategy

- **Test levels:** Unit (text split/group heuristics, zip-slip, caps, PPTX part mapping with fixture zips, provenance); integration (commit to temp content root, naming `_2`, missing media); UI (preview counts, cancel, report viewer) via winapp on packaged app.
- **Frameworks:** xUnit, FluentAssertions, Moq. Fixtures are tiny crafted zip/pptx/text in test temp—not production church IP. UI: winapp CLI / WinApp MCP; not F5 / `dotnet run`.
- **Test data:** Malicious zip-slip and oversize archives in unit tests. No live ProPresenter install required; use minimized synthetic files plus documented parse fixtures.
- **CI/CD:** Security tests (zip-slip, XXE off, blocked file types) required on PR.
- **Coverage:** IMP-010–022, IMP-023–031, IMP-036–041.
- **Performance:** Preview SHALL stream zip central directories without fully inflating media until confirm, except when size estimation requires compressed-size sum (allowed).

## 7. Rationale & Context

Churches arrive with lyric dumps, volunteer-built PowerPoint, and existing ProPresenter libraries. Native schemas must remain the system of record so Editor, Looks, and packages stay coherent. Import therefore maps what it can, records what it cannot, and refuses to become a ProPresenter clone-on-disk. Treating archives as hostile avoids zip-slip into the content root during a rushed Sunday copy. Skipping unknown effects is preferable to crashing mid-service setup. Import stays a local operation that works offline and does not imply a reporting product.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: None required. ProPresenter need not be installed.

### Third-Party Services

- **SVC-001**: None. No external import services.

### Infrastructure Dependencies

- **INF-001**: Content root, catalog, unique naming ([spec-architecture-content.md](spec-architecture-content.md), [spec-architecture-file-access.md](spec-architecture-file-access.md)).
- **INF-002**: Document services for commit ([spec-design-authoring.md](spec-design-authoring.md)).

### Data Dependencies

- **DAT-001**: Native schemas ([spec-schema-cpres-v1.md](spec-schema-cpres-v1.md), [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md), [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md), [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md), [spec-schema-domain-models.md](spec-schema-domain-models.md)).
- **DAT-002**: Operator-supplied foreign files.

### Technology Platform Dependencies

- **PLT-001**: WinUI file pickers and progress UI ([spec-architecture-winui-host.md](spec-architecture-winui-host.md)).
- **PLT-002**: .NET zip/XML APIs with safe settings.

### Compliance Dependencies

- **COM-001**: Importers copy media the church already possesses; they do not grant licenses.

## 9. Examples & Edge Cases

```text
lyrics.txt:
  Title: Holy Holy Holy

  Chorus
  Holy, holy, holy
  Lord God Almighty

  Verse 1
  Early in the morning

=> presentation title set; group Chorus (1 slide); group Verse (1 slide); provenance TextImport

Sunday.pptx: 12 slides, 3 pictures, 8 fly-in animations
=> 12 native slides, 3 managed images, 8 skip UnsupportedAnimation, report warnings=8

bundle.zip entry: ../../../secret.txt
=> reject ZipSlip, ImportResult empty for that source

ProPresenter playlist with two occurrences of one song
=> two playlist items, one or two .cpres depending on whether sources were identical files (dedupe by hash when copying binaries; preserve two occurrences)

Empty .txt => preview error, commit disabled
UTF-16 lyrics => sniffed and imported or skip with encoding warning, not crash
```

Unknown extension `.foo`: skip `UnknownFormat`. Mixed drop of `.pptx` + `.txt`: two preview rows, independent commit. Nested ProPresenter zip inside zip: only known container inner level extracted; extra nesting `ArchiveLimit`/`NestedZip`.

Group label `Verse 1` vs `V1`: both start a Verse-named group; trailing numbers SHALL be stripped from the group label or kept as `Verse 1` consistently (document the chosen rule in mapper tests; SHALL NOT create a lyric line from the label).

Windows-1252 smart quotes in `.txt`: import with or without `EncodingFallback`; must not split slides on `0xA0` alone.

PPTX slide layout “blank” with one free text box: still one text object.

ProPresenter playlist headers: map to `header` items. Unknown item kinds: `placeholder` plus skip reason, not dropped silently.

Default caps (unless settings raise them, never above hard max): 512 MB archive, 2 GB uncompressed total, 10_000 entries, 512 MB single entry, compression ratio 100:1.

XXE: external entity in PPTX `[Content_Types].xml` SHALL not fetch a network URL.

## 10. Validation Criteria

- Writers of native packages never emit ProPresenter signatures.
- Text heuristic tests cover labeled vs unlabeled vs blank-line splits.
- PPTX tests cover text+image success and animation skip.
- ProPresenter tests cover continue-on-unknown and provenance filename.
- Zip-slip and cap tests fail the build if extract escapes or ignores limits.
- Preview cancel leaves catalog unchanged.
- No external-service types are referenced from `Services/Import`.
- winapp: preview shows counts and destination; confirm creates a library presentation.

## 11. Related Specifications / Further Reading

- [spec-design-authoring.md](spec-design-authoring.md)
- [spec-design-libraries-playlists.md](spec-design-libraries-playlists.md)
- [spec-design-media-audio.md](spec-design-media-audio.md)
- [spec-design-administration.md](spec-design-administration.md)
- [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)
- [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md)
- [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md)
- [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md)
- [spec-schema-domain-models.md](spec-schema-domain-models.md)
- [spec-architecture-content.md](spec-architecture-content.md)
- [spec-architecture-file-access.md](spec-architecture-file-access.md)
- [spec-architecture-product-model.md](spec-architecture-product-model.md)
- [spec-architecture-winui-host.md](spec-architecture-winui-host.md)
- [spec-process-verification.md](spec-process-verification.md)
- [spec-process-implementation-roadmap.md](spec-process-implementation-roadmap.md)
