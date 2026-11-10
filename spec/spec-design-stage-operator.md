---
title: Stage Layouts, Show Controls, and Operator Surfaces
version: 1.0
date_created: 2026-08-30
last_updated: 2026-09-02
owner: ChurchPresenter
tags:
  - design
  - stage
  - show-controls
  - winui
---

# Introduction

This specification defines the **target-state** operator and stage system for ChurchPresenter on Windows (WinUI 3 / .NET). Stage screens are dashboard scene graphs bound to live-data **providers**, not copies of audience pixels. Show Controls, timers, messages, props, masks, clears, and operator preview all read or command the same runtime. Implementation lives under `Features/Show/ShowControls`, `ChurchPresenter.Application/Backend/Stage`, and `Backend/Overlays`.

## 1. Purpose & Scope

**Purpose.** Specify stage layouts, layout assignment, Show Controls, clear groups, timers, audience vs stage messages, props, announcements (as operator-adjacent overlay state), masks (as overlay records consumed by output), and operator preview/multiview frame subscription.

**Audience.** WinUI/.NET agents implementing Show, Output Setup (stage layouts), Application stage/overlay services, and tests that assert selection vs live, clear semantics, and provider text.

**In scope.**

- Stage layout documents as scene graphs with typed providers.
- Per-stage-screen layout assignment as **live state** until replaced.
- Providers: current/next text (from live arrangement), notes, timers, clocks, video countdown, media markers, audience preview, capture status, labels, chords (local/imported only), custom text/shapes, stage messages.
- Show Controls: Audio Bin, Stage, Timers, Messages, Props, Macros — user-reorderable; **stable feature ids** independent of visual order.
- Clears: per-layer and named groups; configurable Clear All; clear does not change selection.
- Clear Presentation Media **excludes** slide-editor embedded media objects.
- Timer kinds: countdown, countdown-to-time, elapsed; overrun allowed; unlimited timer count.
- Audience message tokens, theme, dismiss policy.
- Operator preview and multiview subscribe to **resolved frames**.

**Out of scope.** Look matrix and endpoints (`spec-design-outputs-broadcast.md`). LiveCommand envelope and APIs (`spec-design-automation-control.md`). Preferences/packages (`spec-design-administration.md`). Cloud talent apps. macOS.

**Assumptions.** Current/next is derived from playlist occurrence + arrangement + live slide identity, including stage-only advancement. Offline Sunday: stage layouts, timers, messages, props, and clears work with no network.

## 2. Definitions

| Term | Definition |
|------|------------|
| **Stage layout** | Portable scene graph of layout elements with provider bindings, transforms, and style. Distinct from a **theme** (slide styling) and a **Look** (audience routing). |
| **Stage layout element** | Node: text, shape, screen preview, timer face, label, etc. |
| **Stage data provider** | Runtime binding that supplies strings, colors, images, or frame handles from live session state. |
| **Layout assignment** | Map `StageScreenId → StageLayoutId` stored in `LiveSessionSnapshot`. Survives until another assignment command. |
| **Show Controls** | Live operational panels: Audio Bin, Stage, Timers, Messages, Props, Macros. |
| **Feature id** | Stable string for a Show Controls panel (`show.audioBin`, `show.stage`, …). Display order is user preference and must not be used as an API or Network Link index. |
| **Clear layer** | Command that empties one layer slot (or audio playback scope) without changing operator selection. |
| **Clear group** | Named set of layer/playback memberships, icon, tint, optional timeline-stop flags. |
| **Clear All** | The default named group; membership is **configurable**. After edit it may no longer clear every layer. |
| **Presentation Media** | Media-layer content from Media Bin, drawer take-live, or presentation **media actions**. Excludes media objects placed on the slide canvas in the editor. |
| **Timer** | Runtime clock object: id, name, kind, running/paused/stopped, remaining/elapsed, overrun policy, format. |
| **Audience message** | Overlay on the Messages layer: template, tokens, theme, dismiss policy. |
| **Stage message** | Private text for layouts that include a Stage Display Message provider. Never auto-routed to audience Messages. |
| **Prop** | Reusable overlay document with show/hide/toggle live state on the Props layer. |
| **Operator preview** | Scaled view of a resolved logical screen; same payloads and player identities as program output. |
| **Multiview** | Layout of multiple screen-preview subscriptions plus labels; still not a second compositor per screen. |

## 3. Requirements, Constraints & Guidelines

### Stage layouts and providers

- **REQ-STG-001**: A stage layout is a versioned support document: id, name, size, background, ordered elements. CRUD: create from blank or starter templates, duplicate, rename, delete, copy/paste elements.
- **REQ-STG-002**: Each element declares a provider (or static fill). Supported providers:
  - Current slide text, current slide image, current slide notes.
  - Next slide text, next slide image, next slide notes.
  - Group name/color for current or next.
  - Speaker notes (current/next as configured).
  - System clock (date/time, 12/24-hour).
  - Named timer (any timer id).
  - Video countdown (media-layer remaining time; optional visibility only while video is active).
  - Playback marker name / time-to-marker (media/audio lane).
  - Screen preview (any audience or stage `OutputScreen` id).
  - Capture status (color and/or linked text from capture health).
  - Stage message text.
  - Chord/chart text from **local or imported chord data on the presentation/slide** — no external API required.
  - Custom text, shapes, fills (color, gradient, media, web, video input, slide object).
- **REQ-STG-003**: Current/next **text and images** are resolved from live arrangement order: live playlist occurrence, arrangement, skipped/disabled items, repeats, and **stage-only** cursor when `StageOnly` delivery is active (`spec-design-automation-control.md`). Providers **must not** OCR or scrape audience pixels or slide-card thumbnails.
- **REQ-STG-004**: Layout assignment per stage screen is a `LiveCommand` (`SetStageLayout`). Assignment persists until replaced by another command (UI Show button, slide action, macro, remote, Control). Editor preview is not live assignment until the operator applies it.
- **REQ-STG-005**: Stage Layout Editor is a distinct document surface from the runtime compositor. Saving a layout updates the **source** document; live screens keep the last applied compiled layout until a command reapplies or the runtime recompiles on explicit refresh.

### Show Controls

- **REQ-STG-010**: Show Controls always expose six features with **stable ids**:

  | Feature id | Panel |
  |------------|--------|
  | `show.audioBin` | Audio Bin |
  | `show.stage` | Stage (layouts, stage message) |
  | `show.timers` | Timers |
  | `show.messages` | Messages |
  | `show.props` | Props |
  | `show.macros` | Macros |

- **REQ-STG-011**: The operator may reorder icons (modifier-drag). Order is a **user UI preference** (`spec-design-administration.md`). Commands, remotes, Network Link, MIDI maps, and tests **must key by feature id**, never by panel index.
- **REQ-STG-012**: Show Controls remain reachable during live operation (Show page). They are not settings-only.

### Clears

- **REQ-STG-020**: Built-in single-target clears exist for: Audio (music and/or effects per membership model), Messages, Props, Announcements, Slide/Presentation, Media (layer), Live Video, and Mask disable/clear as defined on the mask record.
- **REQ-STG-021**: Named clear groups store: id, name, icon (built-in or custom), optional tint, membership checkboxes, optional **stop announcement timeline**, optional **stop presentation timeline**.
- **REQ-STG-022**: Default groups (operator-editable): **Clear All**, **Clear Slide**, **Clear Media**, **Clear Overlays** (messages+props), **Clear Announcements**. Clear All’s default membership includes music, audio effects, messages, props, announcements, presentation, presentation media, and live video.
- **REQ-STG-023**: **Clear does not change selection.** Playlist item, slide cursor, and editor focus stay put.
- **REQ-STG-024**: **Clear Presentation Media** targets media-layer / presentation media actions only. Media drawn as ordinary slide objects in the editor **remain** on the Slide layer until Clear Slide (or a group that includes Presentation).
- **REQ-STG-025**: Clear-button **active** state is true iff at least one target layer/scope currently has live content. Active chrome SHALL be **red**. It is not true because the button was pressed, because output refreshed, or because something is selected.
- **REQ-STG-026**: Clear commands keep `PriorPayload` for opt-in recovery (`spec-design-administration.md` recovery commands).

### Timers

- **REQ-STG-030**: Timer kinds: `Countdown` (duration h:m:s), `CountdownToTime` (wall-clock target, AM/PM/24-hour), `Elapsed` (count up from start; optional end time).
- **REQ-STG-031**: Overrun: countdowns may go negative; elapsed may continue past end. Overrun is a per-timer flag.
- **REQ-STG-032**: Unlimited timer count. Reset, start, stop, collapse UI. Color triggers and visibility conditions for stage faces. Countdown color triggers fire as remaining **decreases**; elapsed triggers as elapsed **increases**. At 0:00 a countdown MAY hold the zero display through overrun until the operator stops/resets. Host SHALL open/focus Timers with **Ctrl+Shift+C**. Audience countdown = named timer + message theme (Messages layer), not a fake slide timer.
- **REQ-STG-033**: Timers are a runtime service. Stage faces, audience messages, linked text, playlist **headers** (LIB-010), and slide actions **consume** the same timer ids. Headers MAY start/stop/reset/reconfigure a named timer without occupying layer slots. No independent countdown loops in XAML.
- **REQ-STG-034**: Commands: create/update/delete timer definition (support document), start/stop/reset/update running instance. Headers may change type and duration of an existing timer.

### Messages (audience) and stage messages

- **REQ-STG-040**: Audience message: template id, token map, theme id, transition, dismiss policy (`Manual` \| `OnTimerExpire` \| `AfterDuration`). Timer tokens bind to timer ids; per-message timer overrides are allowed.
- **REQ-STG-041**: Showing a message is a `LiveCommand` targeting the Messages layer through Looks. Dismiss/clear uses the same bus.
- **REQ-STG-042**: Stage message: `{ text, source, timestamp, active }`. Visible only on layouts with a Stage Display Message provider. Optional target: all stage screens or specific ids. Never copied to audience Messages.

### Props, announcements, masks (operator/overlay records)

- **REQ-STG-050**: Props are overlay documents with live show/hide/toggle. Active props remain while slides advance. Toggle is idempotent per prop id. Active indication is runtime state (Control surfaces outline active props).
- **REQ-STG-051**: Announcement lane transport is a third transport lane (`spec-design-outputs-broadcast.md`). Show UI may expose announcement transport beside presentation/media and audio lanes. Announcement loops SHALL use per-slide Go To Next + loop-to-beginning ([spec-design-authoring.md](spec-design-authoring.md) AUTH-076), not a second compositor.
- **REQ-STG-052**: Masks are support records (shape/asset, per-screen enable). Operators enable/disable via Output Setup, Looks (**which-mask dropdown**), and commands; Mask is not a Show Controls tab unless later added — membership still appears in clears/diagnostics.

### Preview and multiview

- **REQ-STG-060**: Operator preview and stage screen-preview elements **subscribe** to `IScreenFramePublisher` for the selected `screenId`. They must not instantiate a second `LayerStackHost` or `MediaPlayer` for that screen. An “operator view” is a **stage screen + layout** that includes Screen Preview objects — not a second audience compositor.
- **REQ-STG-061**: Labels, strokes, and chrome belong to the layout, not the subscribed frame.
- **REQ-STG-062**: Additional previews may report **GPU/CPU cost** in diagnostics; they still share canonical frames. The host SHOULD warn when many full-resolution previews are enabled.

- **CON-STG-001**: Do not implement external stage/timer feeds as required dependencies.
- **CON-STG-002**: Do not align Show Controls or remotes by visual sort order.
- **CON-STG-003**: Do not scrape pixels for current/next text.
- **GUD-STG-001**: High-contrast stage text is a layout/theme choice; do not downsample audience frames to fabricate lyrics.
- **PAT-STG-001**: Providers are read models over `LiveSessionSnapshot` + content graph. Mutations go through `LiveCommand` only.
- **PAT-STG-002**: Host views under `Features/Show/ShowControls` bind to query projections and dispatch commands; they do not write layer slots.

### WinUI Show Controls and stage host

- **REQ-STG-070**: Target tree: `Features/Show/ShowControls/` for panel views and a dedicated `ShowControlsViewModel`. Inject the VM; do **not** resolve `ShowViewModel` via `App.Services` from the panel (no service locator).
- **REQ-STG-071**: Each panel maps to feature id (`show.audioBin`, …). Persistence of `featureOrder` is user UI pref. Automation tests and HTTP must not read visual `Children` order to decide which panel is “first.”
- **REQ-STG-072**: Stage Layout Editor lives under Output Setup / Screens (e.g. `Views/OutputSetup` or `Features/OutputSetup/StageLayouts`). Runtime apply uses `Backend/Stage` to compile a host-neutral stage scene, then `ProgramRenderService` as `IStageHostAdapter`.
- **REQ-STG-073**: `Backend/Overlays` owns message templates, prop documents, mask records, and their live slot projections. Show Controls Messages/Props are thin hosts.
- **REQ-STG-074**: Clear action read models: stable ids for built-in layer clears and configured groups. When only `IsActive` changes, update the property — do **not** replace the collection (prevents WinUI flicker and focus loss).
- **REQ-STG-075**: Transport lane selector (presentation/media, audio, announcements) is independent of Show Controls tab. Changing transport lane must not change Looks, selection, or stage layout.
- **REQ-STG-076**: Stage screen-preview widgets request frames by `screenId` from `IScreenFramePublisher`. If the screen is placeholder/missing, show last composed frame or branded empty chrome plus endpoint health — never recursively instantiate OutputHosts inside the layout editor.
- **REQ-STG-077**: Timer ticks are runtime-owned (dispatcher or high-resolution timer in Application/host adapter). XAML `DispatcherTimer` on a stage text block as the **source of truth** is forbidden.
- **REQ-STG-078**: Error codes: `UnknownLayoutId`, `UnknownTimerId`, `UnknownPropId`, `UnknownMessageTemplate`, `ClearGroupEmpty`, `ProviderSourceMissing` (e.g. no live occurrence for current text).

### Clear membership expansion

Agents must map group members to backend scopes:

| Member | Backend scope |
|--------|----------------|
| Music | Audio layer / audio-bin items tagged music |
| AudioEffects | Audio-bin items tagged effect |
| Messages | Messages layer |
| Props | Props layer |
| Announcements | Announcements layer (+ optional stop timeline) |
| Presentation | Slide layer (+ optional stop timeline) |
| PresentationMedia | Media layer from bin/actions; **not** slide-canvas media nodes |
| VideoInput | LiveVideo layer |

## 4. Interfaces & Data Contracts

### WinUI / Application map

| Concern | Location |
|---------|----------|
| Show Controls UI | `Features/Show/ShowControls/` (target); current hosts may live under `Views/Show` until moved |
| Stage runtime | `ChurchPresenter.Application/Backend/Stage/` (`StageModels`, `StageDataProviders`) |
| Messages, props, masks | `ChurchPresenter.Application/Backend/Overlays/` |
| Clear groups / timers as support | Portable configuration + overlay/timer services |
| Preview | `ProgramRenderService.GetScreenSurface` / operator preview session |

### Stage layout assignment (live)

```json
{
  "assignments": {
    "scr_confidence": "layout_band",
    "scr_foldback": "layout_preacher"
  },
  "stageMessage": { "text": "Wrap in 2 min", "active": true, "source": "Ui.ShowControls" }
}
```

### Current/next provider input (not a scrape)

```text
LiveSessionSnapshot
  -> ActiveOccurrence { playlistId, itemId, presentationId, arrangementId, slideId }
  -> Arrangement order (skip disabled)
  -> StageOnly cursor override if deliveryMode == StageOnly
  -> CurrentSlideText / NextSlideText from compiled scene text nodes or dedicated lyrics field
  -> Notes from slide.notes
  -> Chords from slide.localChordData | importedChordData
```

### Clear group record

```json
{
  "id": "cg_clear_all",
  "name": "Clear All",
  "icon": "eraser",
  "tint": null,
  "members": ["Music", "AudioEffects", "Messages", "Props", "Announcements", "Presentation", "PresentationMedia", "VideoInput"],
  "stopAnnouncementTimeline": true,
  "stopPresentationTimeline": true
}
```

`PresentationMedia` **excludes** editor-embedded media objects.

### Timer record (definition + runtime)

```json
{
  "id": "tmr_countdown_walkout",
  "name": "Walkout",
  "kind": "Countdown",
  "durationMs": 300000,
  "overrun": true,
  "state": "Running",
  "displayValue": "-00:00:03"
}
```

### Audience message show command (logical)

```json
{
  "kind": "ShowMessage",
  "templateId": "msg_nursery",
  "tokens": { "Child": "Sam", "Room": "102" },
  "themeId": "theme_alert",
  "dismiss": { "policy": "AfterDuration", "durationMs": 15000 },
  "timerOverrides": null
}
```

### Show Controls order preference (machine/user, not API)

```json
{ "featureOrder": ["show.timers", "show.messages", "show.props", "show.macros", "show.stage", "show.audioBin"] }
```

HTTP/Control/Remote continue to address `show.timers`, not index `0`.

### Stage layout element (portable)

```json
{
  "id": "el_current",
  "kind": "Text",
  "bounds": { "x": 40, "y": 80, "width": 1800, "height": 400 },
  "provider": "CurrentSlideText",
  "style": { "fontSize": 72, "fill": "#FFFFFF" }
}
```

Provider enum (normative): `CurrentSlideText`, `CurrentSlideImage`, `CurrentSlideNotes`, `NextSlideText`, `NextSlideImage`, `NextSlideNotes`, `CurrentGroupName`, `CurrentGroupColor`, `NextGroupName`, `NextGroupColor`, `SystemClock`, `Timer`, `VideoCountdown`, `PlaybackMarkerName`, `PlaybackMarkerEta`, `ScreenPreview`, `CaptureStatusColor`, `CaptureStatusText`, `StageMessage`, `ChordChart`, `StaticText`, `Shape`.

`Timer` and `ScreenPreview` require `providerRef` (timer id or screen id). `ChordChart` reads local/imported chord fields only.

### Clear command

```json
{
  "kind": "ClearGroup",
  "clearGroupId": "cg_clear_media",
  "source": { "type": "Ui", "detail": "Show.ClearBar" }
}
```

Selection fields in the snapshot must be identical before and after apply.

### Audience message dismiss

| Policy | Behavior |
|--------|----------|
| Manual | Stays until Clear Messages, Clear group, or hide command |
| OnTimerExpire | Clears when bound timer hits 0 (overrun does not re-show) |
| AfterDuration | Clears after `durationMs` from show time |

### Operator preview subscription

```text
IScreenFramePublisher.Subscribe(screenId)
  -> CompositionVisualSurface | texture handle
OperatorPreviewSession binds ScreenMirrorBrush to ProgramOutputSurface's in-tree MirrorSurfaceView
No CuePipelineRuntime call from the preview control
```

## 5. Acceptance Criteria

- **AC-STG-001**: Given an arrangement Verse → Chorus → Bridge with Chorus live, When a stage layout shows current/next text, Then current is Chorus and next is Bridge from arrangement data, even if the audience Look uses a lower-third that crops lyrics.
- **AC-STG-002**: Given StageOnly advancement, When the operator nexts on stage, Then audience Slide/Media slots are unchanged and stage current/next providers follow the stage cursor.
- **AC-STG-003**: Given layout `layout_band` assigned to `scr_confidence`, When the operator assigns `layout_preacher` via Show Controls, Then that screen switches and remains until another assignment.
- **AC-STG-004**: Given Show Controls reordered so Macros is first, When HTTP Control lists panels, Then ids are unchanged and macros are still `show.macros`.
- **AC-STG-005**: Given a selected slide that is not live, When the operator Clear Slide, Then the Slide layer clears, selection stays on that slide, and the clear button inactive after the slot is empty.
- **AC-STG-006**: Given a slide with an editor-embedded logo image and a Media Bin background, When Clear Presentation Media runs, Then the background clears and the logo remains.
- **AC-STG-007**: Given Clear All edited to exclude Audio, When Clear All runs, Then audio continues and other default members clear.
- **AC-STG-008**: Given three timers (countdown, countdown-to-time, elapsed) with overrun on, When they pass zero/end, Then they continue and stage faces show negative or past-end values.
- **AC-STG-009**: Given an audience message with tokens and dismiss `OnTimerExpire`, When the bound timer expires, Then the Messages layer clears without operator click.
- **AC-STG-010**: Given a stage message sent from Show Controls, When a layout lacks the stage-message provider, Then that screen does not show the text; screens with the provider do; audience output is unchanged.
- **AC-STG-011**: Given operator preview showing Main, When media is looping on Main, Then preview shares the same player identity (no desynced second decoder).
- **AC-STG-012**: Given chord text stored on the slide, When the stage chord provider renders, Then that text appears. Given no local chord data, Then the provider is empty — the app must not call an external API.
- **AC-STG-013**: Given a clear-group collection where only `IsActive` flips, When the Show page rebinds, Then the same item instances/ids remain (no list reset).
- **AC-STG-014**: Given video countdown visibility “only while video active,” When Media is cleared, Then the countdown element hides; When media plays again, Then it shows remaining time from the **same** player identity.
- **AC-STG-015**: Given Show Controls modifier-drag reorder, When the app restarts, Then order is restored from user pref and feature ids are unchanged.

## 6. Test Automation Strategy

- **Test levels**: Unit tests for providers (current/next, skip/disabled, StageOnly), clear membership expansion, Presentation Media exclusion, timer overrun, message dismiss policies, Show Controls id vs order. App tests for overlay command → slot. Packaged E2E for Show Controls reorder, clear-without-deselect, preview attach.
- **Frameworks**: xUnit, FluentAssertions, Moq. Provider tests use frozen `LiveSessionSnapshot` fixtures — no WinUI.
- **Coverage**: `Backend/Stage` and `Backend/Overlays` plus clear-group expansion tagged `STG`. Selection vs live must have failing tests if a clear mutates selection.
- **CI**: Core + App `dotnet test`. UI: `spec-process-verification.md`.
- **Performance**: Preview subscription must not add a second compose of the full stack; take-live resolves each screen's composed frame set exactly **once per command** ([spec-architecture-runtime.md](spec-architecture-runtime.md) REQ-RT-025). No engine-side second resolution, no write-only frame store, and no per-consumer re-resolve. Benchmarks may assert one compositor apply per snapshot per screen; a counting-resolver regression test asserts one `Resolve` per dispatcher take-live.

## 7. Rationale & Context

Talent cannot read a 12-point lyric lower-third. Stage layouts exist to show **words and clocks**, not a cloned audience Look. Deriving current/next from the arrangement avoids lying when Looks hide layers or use variants.

Show Controls are how a single operator runs audio, timers, and overlays without leaving the slide grid. Reorder is comfort; **ids** are the product contract so Stream Deck, Control, and Network Link do not break when someone drags icons.

Clears are recovery, not navigation. Changing selection on clear would make volunteers lose their place. Presentation Media vs embedded objects matches how people build slides: a logo on the canvas is “part of the slide”; a bin video is “the background we might kill.”

Timers must be a service so the lobby message, stage face, and playlist header cannot drift. Unlimited count supports simultaneous walkout, sermon, and kids-church clocks.

Frame subscription keeps preview honest. A second player that “looks like” program output is a production defect.

Chords are first-class only as **local data** so the product can ship offline.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-STG-001**: Windows App SDK composition surfaces for preview mirrors (via `ProgramRenderService`).

### Third-Party Services

None required.

### Infrastructure Dependencies

- **INF-STG-001**: Live session snapshot and layer router (Application runtime).
- **INF-STG-002**: Support-file persistence for layouts, timers, messages, props, clear groups (`.cpsupport`).

### Data Dependencies

- **DAT-STG-001**: Presentation notes, arrangement order, optional local chord fields, announcement destination.
- **DAT-STG-002**: Capture health and screen frame publisher (`spec-design-outputs-broadcast.md`).

### Technology Platform Dependencies

- **PLT-STG-001**: WinUI 3 Show feature + Application backend. No macOS.

### Compliance Dependencies

- **COM-STG-001**: None. Chord/copyright text is local metadata only.

## 9. Examples & Edge Cases

```text
Arrangement: [V1, C, V2, C, B]
Live: C (first chorus)
Next provider: V2
Skip V2 disabled -> Next: C (second) or B per skip rules
```

**Empty next.** Last slide: next text/image providers render empty/hidden per layout visibility rules, not a repeat of current unless the presentation loops.

**StageOnly then resume.** `StageAndAudience` delivery takes audience layers again from the current source cues without implying a Look change.

**Clear All customized.** Diagnostics should show actual membership when the group name is still “Clear All” but Audio is excluded.

**Timer overrun formatting.** Negative countdown uses a minus sign; elapsed past end keeps counting. Color triggers may fire at 0 and at overrun thresholds.

**Message vs stage message.** Nursery alert is Messages layer (Looks). “Preacher: 2 minutes” is stage message.

**Prop toggle.** Remote tap show → tap hide. Control orange outline when `IsActive`.

**Preview screen missing.** Placeholder screen: preview shows compiled frame at `RenderSize` with endpoint-missing chrome, not a crash.

**Chord import.** A `.cpres` with chord lines in a dedicated field feeds the provider. Scraping lyric text for chords is not required.

**Easy view notes vs stage notes.** Playlist operator notes are not `CurrentSlideNotes`. Slide document notes feed stage providers (`spec-design-libraries-playlists.md`).

**Collapsed timer UI.** Collapse is UserUi; the timer instance keeps running.

**Message token missing.** Show with empty token: render empty substitution, do not block the command; diagnostics may warn.

**Prop while StageOnly.** Props are audience layer; StageOnly slide next does not toggle props.

**Mask clear vs disable.** Clearing/disabling mask removes the constraint; it does not clear Slide. Diagnostics should still list the mask record.

**Multiview performance.** Three screen previews = three subscriptions to existing surfaces, not three extra `LayerStackHost`s. Diagnostics may show preview subscription count.

**Agent anti-patterns.** Do not implement current lyrics by `RenderTargetBitmap` of the audience window. Do not key Network Link or MIDI (except local index maps) to Show Controls order. Do not put a `DispatcherTimer` in the stage message TextBlock as canonical countdown. Do not load external timer feeds.

## 10. Validation Criteria

1. Stage layouts are scene graphs with the listed providers; current/next is arrangement-derived.
2. Layout assignment is live state until replaced.
3. Show Controls six features have stable ids; reorder is preference-only.
4. Clears do not change selection; Presentation Media excludes editor-embedded media.
5. Clear All is a configurable group; active state follows live content.
6. Timer kinds, overrun, and unlimited count work; one runtime service, many consumers.
7. Audience messages have tokens, theme, dismiss; stage messages are opt-in on layouts.
8. Preview/multiview subscribe to resolved frames; one compositor per screen.
9. No required external timer or chord integrations.
10. Tests tagged `STG` plus packaged Show Controls verification when UI changes.

## 11. Related Specifications / Further Reading

- [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)
- [spec-design-automation-control.md](spec-design-automation-control.md)
- [spec-design-administration.md](spec-design-administration.md)
- [spec-design-authoring.md](spec-design-authoring.md)
- [spec-design-libraries-playlists.md](spec-design-libraries-playlists.md)
- [spec-architecture-runtime.md](spec-architecture-runtime.md)
- [spec-process-implementation-roadmap.md](spec-process-implementation-roadmap.md)
- [spec-process-verification.md](spec-process-verification.md)
- [spec-architecture-winui-host.md](spec-architecture-winui-host.md)
- [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md)
