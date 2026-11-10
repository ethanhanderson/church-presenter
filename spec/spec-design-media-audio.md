---
title: ChurchPresenter Media, Audio, and Live Inputs
version: 1.1
date_created: 2026-08-30
last_updated: 2026-09-17
owner: ChurchPresenter
tags: [design, app]
---

# Introduction

This specification defines target-state media and audio behavior: assets vs cues, Media Bin and Audio Bin, foreground/background roles, cue inspector overrides, unlocked scaling modes, three transport lanes, USB/NDI/SDI video inputs, audio routing independent of Looks, managed vs referenced storage, missing/relink/cleanup, playback markers, and the Show media drawer. Cues enter live production through the same command executor as slides and macros.

## 1. Purpose & Scope

**Audience:** coding agents implementing Media/Audio bins, drawer, cue inspector, playback, inputs, and Application Backend/Media contracts.

**In scope:** asset/cue model; bin folders and cue playlists; retrigger rules; inspector fields; scaling; transport snapshots; live inputs as cue-like sources; linked audio modes; routing and duplicate-audio warning; storage policy; missing thumbnails; search-path relink; cleanup preview; markers as LiveCommands; progressive drawer thumbnails; WinUI placement.

**Out of scope:** slide-element media vs media-layer actions at the document level except where this spec defines cue behavior ([spec-design-authoring.md](spec-design-authoring.md)); playlist media rows ([spec-design-libraries-playlists.md](spec-design-libraries-playlists.md)); capture/stream encodes ([spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)); marker action kinds catalog ([spec-design-automation-control.md](spec-design-automation-control.md)).

**Assumptions:** WinUI 3 / .NET 10; Scale+Blur is not entitlement-gated; no Syphon.

## 2. Definitions

| Term | Meaning |
|---|---|
| **Media asset** | Durable file/source identity: id, kind, paths, metadata, stamp, storage policy, availability. |
| **Media cue** | One use of an asset with role and playback overrides. Many cues MAY share one asset. |
| **Audio cue** | Audio-only (or audio-routed) use with category, volume, routing, loop/stop. |
| **Media Bin / Audio Bin** | Cue libraries with folders, ordered cue playlists, metadata—not raw Explorer windows. |
| **Foreground role** | Cue composited as foreground media; always retriggers on fire. |
| **Background role** | Cue composited as background media; loop does not auto-retrigger; stop does retrigger. |
| **Slide-element media** | Scene node on a slide; not a Media-layer cue ([spec-design-authoring.md](spec-design-authoring.md)). |
| **Transport lane** | Independent snapshot: Presentation/Media files, Audio files, Announcements. |
| **Live video input** | USB, NDI, or SDI source with cue-like identity shared by bin, slide action, and slide element. |
| **Linked audio mode** | Off, On, AutoOff, AutoOn for input-associated audio. |
| **Managed media** | Bytes copied into app Media Assets storage; cue references the copy. |
| **Referenced media** | Cue stores original path; missing if the path disappears. |
| **Playback marker** | Timecode on video/audio (not images, not slide-element media) that fires LiveCommands. |
| **Resource stamp** | Fingerprint of resolved bytes + decode settings for cache/live identity. |
| **Scale to Fit / Fill / Stretch / Scale+Blur** | Fit policies applied to cue/object bounds. |

## 3. Requirements, Constraints & Guidelines

### Assets, cues, bins

- **MED-001**: The product SHALL persist `MediaAsset` separately from `MediaCue` / `AudioCue`. Editing cue overrides SHALL NOT rewrite asset technical metadata. Editing asset defaults SHALL apply to new cues and to cues that still inherit (not overridden) those fields.
- **MED-002**: Media Bin SHALL hold image, video, live-input, and folder/playlist organization. Audio Bin SHALL hold audio cues and audio playlists. Bins SHALL NOT be implemented as a raw filesystem browser; disk folders are import sources, not the operator model.
- **MED-003**: Bin playlists SHALL be independent from service playlists. Triggering a media playlist SHALL use Media/Audio transport, not library presentation take-live.
- **MED-004**: Direct bin click, drawer click, playlist media item, slide media-layer action, and macro media action SHALL dispatch the same cue-take command kind with distinguishable `CommandSource`.
- **MED-005**: Cue records SHALL include: cue id, asset id, display name, thumbnail override, role (foreground/background), scale/crop/align/rotation, in/out, delay, rate, duration, loop/stop/end behavior, transition, effects, volume, routing, markers (when allowed), retrigger policy, target layer (Media vs Live Video vs Audio).

### Roles and retrigger

- **MED-006**: Role SHALL be explicit on the cue, not inferred from file extension. Import presets MAY set defaults for **new** cues only.
- **MED-007**: Foreground cues SHALL always retrigger when fired while already live (restart in/out window at fire time).
- **MED-008**: Background cues with loop SHALL NOT auto-retrigger when fired again; the existing player SHALL continue. Background cues with stop (no loop) SHALL retrigger when fired again.
- **MED-009**: An explicit “restart” / retrigger command SHALL restart even background-loop cues. Clear Media SHALL stop the layer regardless of role.
- **MED-010**: Slide-element media SHALL follow slide payload lifetime and builds. It SHALL NOT use Media-layer retrigger rules. Markers SHALL NOT be authored on slide-element media (MED-036).

### Cue inspector

- **MED-011**: Media Cue Inspector SHALL open from Media Bin, Audio Bin, presentation media actions, or drawer context menu. It SHALL be a separate window from the Slide Editor object Inspector.
- **MED-012**: Tabs SHALL appear only when the inspected kind supports them: Information (name, thumbnail, file details); Properties (align, scale, crop, rotation, playback, retrigger, end, in/out, delay, rate, duration); Transition; Effects; Audio (volume, per-channel route); Markers (video/audio only).
- **MED-013**: Multi-select inspect SHALL use a dropdown of selected cues; writes apply to the cue shown unless “apply to all selected” is on.
- **MED-014**: In/out SHALL clamp to asset duration. Out < in SHALL be rejected with validation. Images SHALL ignore in/out/rate/markers; duration MAY still apply for auto-advance of image cues.
- **MED-015**: Delay SHALL postpone start after take. Rate SHALL be a playback speed multiplier. Custom duration SHALL cap or extend image hold; for video it SHALL not stretch decode unless an explicit time-stretch effect exists.
- **MED-016**: Inspector preview MAY lag live scale updates; bin thumbnails and output SHALL resolve from the same cue settings. Preview SHALL NOT be a second source of truth.

### Scaling (unlocked)

- **MED-017**: Scaling modes SHALL be: **Scale to Fit** (letter/pillar box, preserve aspect); **Scale to Fill** (crop, preserve aspect); **Stretch** (fill bounds, ignore aspect); **Scale+Blur** (fit full content plus blurred fill of remaining bounds).
- **MED-018**: All four modes SHALL be available without a subscription or entitlement flag. Default import preset SHOULD be background Stretch, foreground Scale to Fit, overridable in Settings.
- **MED-019**: Scale SHALL apply to the cue/object bounds, not necessarily the full screen. Looks do not change scale math; they only route the layer.

### Transport lanes

- **MED-020**: The runtime SHALL expose three transport snapshots: (1) Presentation/media-files — Media-layer players from bin, drawer, and slide media-layer actions; (2) Audio-files — Audio-layer players from Audio Bin/cues; (3) Announcements — players tied to Announcements-layer media only.
- **MED-021**: Each snapshot SHALL include cue name, player count, playing/paused, position, duration, seek, enabled/empty. Host transport controls SHALL bind to the selected lane’s snapshot and SHALL refresh that snapshot from the lane’s player clock while playing (not only when live-content occupancy changes). Seek intervals follow the Renewed Vision operator pattern (default **15 seconds** forward/back; go-to-start restarts). The operator MUST switch the transport selector to the Audio lane to play/pause/seek **audio**; Presentation/Media controls SHALL NOT operate Audio Bin playback.
- **MED-022**: Switching the visible transport lane SHALL NOT change Looks, clear layers, retarget content, or copy announcement players into the media-files snapshot. Audio Bin is not Media Bin; they SHALL remain separate libraries.
- **MED-023**: Audio-files lane SHALL be independent of slide selection and of visual Looks. Clearing Slide SHALL NOT stop Audio unless the clear group includes Audio.

### Video inputs

- **MED-024**: Video inputs SHALL be configured as USB capture, NDI, or SDI. Each SHALL have a stable logical id, display name, machine-local device binding, preview, optional format/mode, thumbnail (live grab or custom image), and health.
- **MED-025**: The same input identity SHALL be usable as: Media Bin video-input playlist cue, slide media-layer / live-video action, and Slide Editor live-input scene node. Take paths SHALL share identity; composition target (Live Video layer vs scene node) SHALL follow the trigger kind.
- **MED-026**: Linked audio modes SHALL be **Off**, **On**, **AutoOff**, **AutoOn**. On: start input audio at app launch (persisted). Off: never auto-start. AutoOff: input audio on except when foreground video with an embedded audio track is taken. AutoOn: start input audio when the linked video input is taken to an audience screen.
- **MED-027**: Input audio SHALL support delay (ms), master volume, per-channel levels, and routing. Default: configured audio plays when the video input is active on an audience screen unless mode is Off.
- **MED-028**: Missing/disconnected devices SHALL keep the cue visible with unhealthy diagnostics and a placeholder frame. Take SHALL not crash; output SHALL show fallback.

### Audio routing and warnings

- **MED-029**: Audio routing (device, channels, mute/solo, delay, NDI/SDI audio outputs) SHALL be independent of visual Looks. Changing a Look SHALL NOT remap audio devices.
- **MED-030**: When Main system output is active and NDI or SDI audio output is also enabled, the host SHALL warn that duplicate audio may be heard. The warning SHALL recommend setting Main to None when only NDI/SDI is desired. The operator MAY dismiss; routing SHALL not auto-mute without consent.
- **MED-031**: Media Inspector audio tab SHALL map file channels into internal channels. Output settings SHALL map internal channels to devices. Capture/stream audio SHALL be a separate consumer ([spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)).
- **MED-032**: Audio transition duration SHALL be configurable 0–10 seconds and SHALL apply to audio-layer takes, not to slide visual transitions.

### Storage, missing, relink, cleanup

- **MED-033**: Storage policy SHALL be `referenced` or `managed` (plus package-imported / missing as resolved states). Settings **Manage Media Automatically** SHALL copy imports into managed storage and point cues at the copy. Referenced mode SHALL store the original path.
- **MED-034**: Missing assets SHALL remain in bins and drawer. Thumbnails SHALL gray out and/or show a question-mark fallback. Output take SHALL fail softly with diagnostics; cards SHALL stay clickable for relink.
- **MED-035**: Media search paths SHALL auto-relink missing assets by filename (then size/hash when available) under configured roots. Relink SHALL publish `MediaAssetChanged` and refresh **source** cues only; live players keep opened files until retrigger/clear.
- **MED-036**: Playback markers SHALL exist only on video and audio assets used as bin/layer cues—not on still images, not on slide-element media. Marker rows: timecode, icon/color, optional name, action refs. Transport MAY jump to a marker and SHALL execute marker actions on crossing (play) and on explicit jump-if-configured.
- **MED-037**: Marker fire SHALL submit LiveCommands on the shared executor ([spec-design-automation-control.md](spec-design-automation-control.md)) with source `PlaybackMarker`. Seek backward SHALL not re-fire unless the operator jumps to the marker with “perform actions” enabled.
- **MED-038**: Cleanup unused media SHALL preview the full reference graph: presentations, slide objects, slide actions, media/audio bin playlists, service playlist media items, themes, props, messages, macros, masks, announcements, packages. It SHALL NOT delete merely because a disk folder is extra. Confirm SHALL state non-undoable in-app (OS Recycle Bin MAY still hold managed files).
- **MED-039**: Cleanup SHALL not remove assets still referenced after graph walk. Referenced (unmanaged) files outside app storage SHALL be listed as “unlink only” vs “delete file” with explicit choice.

### Media drawer

- **MED-040**: Show media drawer cards SHALL materialize immediately from asset/cue metadata. Thumbnails SHALL load progressively as adorners. Missing, stale, unsupported, or slow thumbs SHALL leave the card visible with type artwork.
- **MED-041**: Drawer SHALL not block slide-action assignment or cue trigger while thumbs load. Click SHALL take the cue to Media layer (or Live Video for inputs) via the command bus. Drag to a slide SHALL attach a media-layer action by default; a modifier or menu SHALL place slide-element media instead.
- **MED-042**: Filters and folder navigation SHALL be queries over the cue library. They SHALL NOT hide missing items by default; a filter MAY optionally hide missing.

### Import presets, audio categories, playlists, alpha, clears

- **MED-043**: Import presets in Settings SHALL set defaults for **new** cues only: foreground vs background; scale per role; image duration (none / fixed / random in a range); video loop vs stop; audio stop / loop / play-next. Changing presets SHALL NOT rewrite existing cues.
- **MED-044**: Audio cues SHALL have category `track`, `effect`, or `voiceover`. Effects SHOULD default to stop-at-end and retrigger; tracks SHOULD default to loop or play-next per preset. Category SHALL not change layer identity (all use Audio layer unless routed only to NDI/SDI).
- **MED-045**: Audio and media **cue playlists** SHALL support ordered play, loop playlist, play-next on end, and stop-on-end. Slide actions MAY trigger “play this playlist” as a single command that starts the first cue and follows playlist policy.
- **MED-046**: Transparent images and video with alpha SHALL preserve alpha through Media-layer composition where the host decoder supports it. Unsupported alpha SHALL flatten on black or checkerboard in Editor only; output flattening SHALL be documented in diagnostics, not silent RGB smash unless decoder-limited.
- **MED-047**: Clear groups ([spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)) MAY include Media, Live Video, Audio, and Announcements independently. Clear Media SHALL stop media-files transport players. Clear Announcements SHALL stop the announcements lane only.
- **MED-048**: Crop rectangles SHALL be normalized 0–1 relative to the asset. Invalid crops SHALL clamp. Rotation is degrees clockwise about the cue bounds center unless specified.
- **MED-049**: Custom thumbnails SHALL be stored as asset sidecar or cue override; they SHALL not replace the file. Missing custom thumb SHALL fall back to generated or type icon.
- **MED-050**: Relink by search path SHALL prefer exact filename match, then case-insensitive, then hash if indexed. Ambiguous multiple matches SHALL not auto-pick; inspector SHALL list candidates.
- **MED-051**: When a live player’s file is replaced on disk with a different stamp, live SHALL keep the opened handle until retrigger; drawer thumbs SHALL go stale then rebuild.
- **MED-052**: SDI inputs MAY expose up to 16 audio channels; NDI audio SHALL cap at 8 mapped channels. Excess SHALL be ignored with a diagnostic, not a crash.
- **MED-053**: Test tone and mute/solo SHALL exist on the output routing UI. They SHALL NOT be stored in presentation documents.
- **MED-054**: Drawer virtualization SHALL keep off-screen cards as metadata-only. Thumbnail work SHALL be budgeted and cancel on filter change.
- **MED-055**: Triggering media from a slide action SHALL still respect cue role retrigger rules. A slide take that includes a background-loop action SHALL not restart that media if it is already the live Media payload with the same cue id and stamp (unless override).

### Constraints, guidelines, patterns, security

- **MED-CON-001**: The product SHALL NOT require an external media store.
- **MED-CON-002**: Scale+Blur SHALL NOT be hidden behind licensing.
- **MED-CON-003**: Source invalidation SHALL NOT replace frozen Media/Audio/Announcements payloads ([spec-design-authoring.md](spec-design-authoring.md) live freeze).
- **MED-GUD-001**: Keep inspector, thumbnail, and output on one cue settings object; tolerate preview visual lag.
- **MED-GUD-002**: Prefer managed media for portable packages; keep referenced for huge local trees with search paths.
- **MED-PAT-001**: WinUI: `Features/Show/MediaDrawer` (cards, filters, drag); bin/inspector windows under `Features/Show/ShowControls` or `Features/Media`; view models `ViewModels/Show`. Application: `Backend/Media` contracts (assets, cues, playback, playlists) plus `Services/Media` for library, relink, cleanup, thumbnails. Host players in `Adapters/Media`.
- **MED-SEC-001**: Relink SHALL only accept files under search roots or operator-picked paths; no unconstrained `..` traversal.
- **MED-SEC-002**: NDI/SDI device ids are machine-local and SHALL NOT be written into portable `.cpres` as the only identity; portable logical input names SHALL persist.

## 4. Interfaces & Data Contracts

```csharp
public enum MediaRole { Foreground, Background }
public enum ScaleMode { Fit, Fill, Stretch, ScaleBlur }
public enum LinkedAudioMode { Off, On, AutoOff, AutoOn }
public enum TransportLane { MediaFiles, AudioFiles, Announcements }
public enum StoragePolicy { Referenced, Managed, PackageImported, Missing }

public sealed record MediaCue(
    string CueId, string AssetId, MediaRole Role, ScaleMode Scale,
    TimeSpan? In, TimeSpan? Out, TimeSpan Delay, double Rate,
    bool Loop, bool RetriggerOverride);

public sealed record TransportSnapshot(
    TransportLane Lane, string? CueName, bool IsPlaying,
    TimeSpan Position, TimeSpan Duration, int PlayerCount);

public interface IMediaLibraryService
{
    Task<IReadOnlyList<MediaCue>> ListBinAsync(CancellationToken ct);
    Task RelinkAsync(string assetId, string path, CancellationToken ct);
    Task<CleanupPreview> PreviewCleanupAsync(CancellationToken ct);
}

public interface ICueTakeService
{
    Task TakeMediaCueAsync(string cueId, CommandSource source, CancellationToken ct);
}
```

Retrigger resolution: if `Role == Foreground` → retrigger true; else if loop → false; else (background stop) → true; `RetriggerOverride` when set wins.

| Lane | Players included | Independent of |
|---|---|---|
| MediaFiles | Media-layer bin/drawer/slide-action | Audio, Announcements, Looks |
| AudioFiles | Audio-layer cues | Slide selection, Looks |
| Announcements | Announcements-layer media only | MediaFiles snapshot |

| LinkedAudioMode | Behavior |
|---|---|
| Off | Never auto-start input audio |
| On | Start at app launch; persist |
| AutoOff | On except when FG video with embedded audio is taken |
| AutoOn | Start when linked video input is taken to an audience screen |

## 5. Acceptance Criteria

- **AC-001**: Given one asset in two cues with different in/out, When cue A’s inspector changes out, Then cue B is unchanged (MED-001).
- **AC-002**: Given foreground video live, When the same cue is fired, Then playback restarts at in-point (MED-007).
- **AC-003**: Given background looping video live, When the same cue is fired, Then position continues; When end behavior is stop and the cue is fired again, Then it retriggers (MED-008).
- **AC-004**: Given Scale+Blur with no license flags in settings, When the operator selects it, Then output uses blur fill (MED-017, MED-018).
- **AC-005**: Given audio playing and Slide cleared, When Audio is not in the clear group, Then audio continues (MED-023).
- **AC-006**: Given Main + NDI audio both enabled, When Output Audio settings open, Then a duplicate-audio warning is visible (MED-030).
- **AC-007**: Given a USB input used as bin cue and as a slide element, When either is taken/shown, Then both resolve the same logical input id (MED-025).
- **AC-008**: Given referenced file deleted on disk, When the drawer opens, Then a gray/question thumbnail remains and the card is triggerable for diagnostics (MED-034, MED-040).
- **AC-009**: Given a marker at 00:10 on a bin video, When play crosses 00:10, Then a LiveCommand is submitted; When the same file is a slide-element, Then no marker tab exists (MED-036, MED-037).
- **AC-010**: Given switching transport UI to Announcements, When media-files are still playing, Then media-files snapshot is unchanged and controls now bind announcements (MED-022).
- **AC-019**: Given media-layer video, audio-bin audio, or announcement media playing, When the matching transport lane is selected, Then the scrubber position and time labels track that lane’s player clock (MED-020, MED-021).
- **AC-011**: Given AutoOff and a foreground video with audio taken, Then linked input audio ducks/stops per AutoOff; when that video is cleared, input audio returns (MED-026).
- **AC-012**: Given cleanup preview, When an asset is referenced only by a theme media action, Then it is not listed as unused (MED-038).
- **AC-013**: Given import preset background Stretch, When an existing cue is Fill, Then changing the preset leaves that cue Fill (MED-043).
- **AC-014**: Given two search-path files with the same name, When relink runs, Then the cue stays missing until the operator picks a candidate (MED-050).
- **AC-015**: Given an effects-category audio cue, When fired twice quickly, Then it retriggers (stop-at-end default) (MED-044, MED-007 analog for audio).
- **AC-016**: Given alpha PNG as foreground, When taken, Then audience composition keeps transparency where the decoder supports it (MED-046).
- **AC-017**: Given a slide action targeting a background-loop cue already live with same stamp, When the slide is taken, Then Media does not restart (MED-055, MED-008).
- **AC-018**: Given drawer filter change while thumbs load, When the query updates, Then in-flight thumbs for dropped ids cancel and cards match the new query (MED-054).

## 6. Test Automation Strategy

- **Test levels:** Unit (retrigger matrix, scale enum availability, marker eligibility, relink matching, cleanup graph); integration (take cue vs live freeze, three snapshots isolation, input identity sharing); UI (drawer progressive thumbs, inspector tabs, warning banner) via winapp on packaged app.
- **Frameworks:** xUnit, FluentAssertions, Moq. Fake players for position/marker ticks. UI: winapp CLI / WinApp MCP; not F5 / `dotnet run`.
- **Test data:** Temp images/short wav; missing-path fixtures; Moq NDI/SDI adapters.
- **CI/CD:** Retrigger and cleanup graph tests required on PR. Hardware NDI/SDI tests MAY be labeled opt-in.
- **Coverage:** MED-007–009, MED-017–018, MED-020–023, MED-026, MED-034–038.
- **Performance:** Drawer first paint SHALL not wait on thumbnail decode. Marker tick handling SHALL not block the command bus.

## 7. Rationale & Context

Operators fire the same worship background without restarting it every time they punch the cue, but they expect a sting or foreground clip to restart. Independent audio transport lets a walk-in track survive lyric takes. Looks must not become mixer snapshots. Missing media is a production-week reality; cards must remain so relink is possible. Markers exist to fire macros on a click track, which is meaningless on a still or a lyric image node. Unlocking Scale+Blur avoids a paid-tier surprise in an unlocked church product. Progressive drawer thumbs keep take-live available during first cache fill.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: Optional local NDI/SDI hardware or network sources. Absence SHALL degrade to disconnected diagnostics.

### Third-Party Services

- **SVC-001**: None. No hosted media library.

### Infrastructure Dependencies

- **INF-001**: Command bus, layer router, prepared cues ([spec-architecture-runtime.md](spec-architecture-runtime.md), [spec-architecture-output.md](spec-architecture-output.md)).
- **INF-002**: File access and resource stamps ([spec-architecture-file-access.md](spec-architecture-file-access.md)).

### Data Dependencies

- **DAT-001**: Asset/cue records in catalog and documents ([spec-schema-domain-models.md](spec-schema-domain-models.md), [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)).

### Technology Platform Dependencies

- **PLT-001**: WinUI 3 host players and device enumeration ([spec-architecture-winui-host.md](spec-architecture-winui-host.md)).
- **PLT-002**: Windows media APIs / vendor SDKs behind adapters; Application remains UI-free.

### Compliance Dependencies

- **COM-001**: Churches must hold rights to media files; the app does not license stock.

## 9. Examples & Edge Cases

```text
Retrigger matrix:
  FG + loop     → retrigger
  FG + stop     → retrigger
  BG + loop     → no auto-retrigger
  BG + stop     → retrigger
  explicit restart → always

Drawer: 200 cues, 0 thumbs cached → 200 cards with type icons; thumbs fill in; click cue 1 immediately takes live.

Image cue: Markers tab hidden; in/out hidden; duration 15s auto-advances image playlist only, not Slide layer.

Input identity:
  logicalId=cam-pulpit
  Bin take → Live Video or Media layer per cue target
  Editor node → inside Slide scene
  both share health and linked audio graph

Duplicate audio:
  Main=Speakers, NDI audio=On → warning
  Main=None, NDI=On → no warning
```

Zero-duration or corrupt files: cue stays, take reports failure, stamp invalid. Rapid double-fire foreground: second command restarts; command bus serializes. Announcement looping playlist must not appear in media-files transport.

In > duration: clamp in to 0. Out missing: asset duration. Rate 0: reject. Rate negative: reject.

Image random duration preset: each take samples a new duration in range; stored cue may keep policy `random` rather than a baked number.

Linked audio AutoOn: video input taken only to stage (StageOnly) SHALL not start audience-linked input audio.

Cleanup lists “referenced by 2 slides, 1 macro, 0 bins”; unlink-only for files outside managed storage.

Custom thumbnail deleted: type icon until regenerated.

Scale+Blur on a 1×1 pixel image: shall not hang; fall back to Stretch with diagnostic if blur cost exceeds budget.

## 10. Validation Criteria

- Retrigger unit table matches MED-007–009.
- Scale+Blur selectable in inspector tests without a license service mock.
- Three transport snapshots tested for isolation.
- Marker tests exclude images and slide-element media.
- Missing media still listed; cleanup graph includes themes/macros.
- Duplicate audio warning test.
- winapp: drawer visible before thumbs; click takes media layer.
- No external media-store client types in media services.

## 11. Related Specifications / Further Reading

- [spec-design-authoring.md](spec-design-authoring.md)
- [spec-design-libraries-playlists.md](spec-design-libraries-playlists.md)
- [spec-design-import.md](spec-design-import.md)
- [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)
- [spec-design-automation-control.md](spec-design-automation-control.md)
- [spec-design-stage-operator.md](spec-design-stage-operator.md)
- [spec-design-administration.md](spec-design-administration.md)
- [spec-schema-domain-models.md](spec-schema-domain-models.md)
- [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)
- [spec-architecture-runtime.md](spec-architecture-runtime.md)
- [spec-architecture-output.md](spec-architecture-output.md)
- [spec-architecture-rendering.md](spec-architecture-rendering.md)
- [spec-architecture-content.md](spec-architecture-content.md)
- [spec-architecture-winui-host.md](spec-architecture-winui-host.md)
- [spec-process-verification.md](spec-process-verification.md)
