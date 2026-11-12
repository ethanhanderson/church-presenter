---
title: ChurchPresenter Libraries, Playlists, and Local Generated Content
version: 1.3
date_created: 2026-08-30
last_updated: 2026-09-21
owner: ChurchPresenter
tags: [design, app]
---

# Introduction

This specification defines target-state library ownership, service playlists, templates, Show sidebar behavior, Quick Search over local content, local Bible generation, copyright-on-document fields (display only), package import/export of native schemas, and on-disk naming. Playlists reference library-owned presentations; they do not own them.

## 1. Purpose & Scope

**Audience:** coding agents implementing catalog, Show sidebar, playlist/deck browse, Quick Search, Bible generate, and native package flows.

**In scope:** multiple libraries; copy vs move; playlist item kinds (presentation, media, header, placeholder); templates; per-occurrence arrangement and destination; independent library vs playlist selection; delete occurrence vs delete presentation; Grid/Table/Easy notes distinction; local Quick Search; local Bible files; `.cplibrary` / `.cpplaylist` / `.cpres` packages; `Presentations/{Title}.cpres` naming with `_2` suffix.

**Out of scope:** slide scene authoring ([spec-design-authoring.md](spec-design-authoring.md)); Media/Audio Bin internals beyond playlist media items ([spec-design-media-audio.md](spec-design-media-audio.md)); one-way third-party file import ([spec-design-import.md](spec-design-import.md)); Looks/screens ([spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)).

**Assumptions:** WinUI 3 / .NET 10; native formats are fully featured; import of ProPresenter/text/pptx is a separate convenience pipeline.

## 2. Definitions

| Term | Meaning |
|---|---|
| **Library** | Durable owner of presentation documents. A church may have many libraries. |
| **Presentation occurrence** | One playlist row pointing at a library-owned presentation. Duplicates allowed. |
| **Playlist** | Ordered show structure of executable and structural items for a service. |
| **Playlist template** | Reusable skeleton (headers, placeholders, optional recurring refs) expanded into a new playlist with new item ids. |
| **Header** | Section label in a playlist. Not a presentation take. MAY fire configured header actions (timers, macros) without occupying slide/media layer slots. |
| **Placeholder** | Non-executable slot to be linked or replaced later. |
| **Media playlist item** | Executable row that triggers a media or audio cue (not a presentation). |
| **Arrangement override** | Occurrence-level arrangement id; does not rewrite the library document. |
| **Destination override** | Occurrence-level `Slide` / `Announcements` / `StageOnly` ([spec-design-authoring.md](spec-design-authoring.md)). |
| **Slide notes** | Per-slide document text (`notes`); may feed stage layouts. Editor formatting is optional `notesRtf` (AUTH-021). |
| **Operator notes** | Playlist-occurrence (or playlist-level) show-only notes; never sent to audience; not stage slide-notes bindings. |
| **Quick Search** | Local search across libraries, playlists, media/audio cues, and installed Bibles. |
| **Bible generate** | Build slides from locally installed USFM/OSIS (or equivalent licensed files the church provides). |
| **Package** | Native `.cpres`, `.cplibrary`, or `.cpplaylist` archive per schema specs. |
| **Copy** | Create a new presentation id and file; original remains. |
| **Move** | Transfer library ownership; keep presentation id; rewrite catalog refs. |
| **Graph-safe delete** | Update registries, playlist rows, caches, recents, live refs, packages, diagnostics. |
| **Presentation info** | Shared host dialog/flyout for copyright block and presentation default background ([spec-design-authoring.md](spec-design-authoring.md) AUTH-025, AUTH-082). |

## 3. Requirements, Constraints & Guidelines

### Libraries and on-disk naming

- **LIB-001**: A presentation SHALL be owned by exactly one library. Playlist rows SHALL store references (path + `presentationId`), not a second owner.
- **LIB-002**: The product SHALL support multiple libraries. A playlist MAY reference presentations from any mix of libraries.
- **LIB-003**: Adding a library presentation to a playlist SHALL insert an occurrence. It SHALL NOT copy the `.cpres` unless the operator chooses Copy to library / Save as new.
- **LIB-004**: Copy between libraries SHALL create a new `presentationId`, new `.cpres`, and independent future edits. Move SHALL keep `presentationId`, change owning library id, and update all catalog paths.
- **LIB-005**: Library delete SHALL be destructive: graph-safe delete of owned presentations (LIB-019) after an explicit confirm that lists occurrence counts and playlist names.
- **LIB-006**: On-disk presentations SHALL live under the content-root `Presentations/` tree as `{SanitizedTitle}/` folders containing `manifest.json`, `slides.json`, and `arrangement.json`. Stable ids SHALL live in JSON (`presentationId`, library id, playlist item id), not in the folder name.
- **LIB-007**: `SanitizedTitle` SHALL strip `<>:"/\|?*`, collapse whitespace, default empty to `Untitled`, and cap length. If the target folder exists, the writer SHALL append `_2`, `_3`, … (`Welcome/` → `Welcome_2/`). Rename of title MAY rename the folder when unique and SHALL rewrite catalog relative paths; `presentationId` SHALL NOT change.
- **LIB-008**: Catalog, search, live identity, and packages SHALL key off ids. Display MAY show title + filename.

### Playlists, templates, occurrences

- **LIB-009**: Playlist item kinds SHALL be exactly: `presentation`, `media`, `header`, `placeholder`, `cue`, `videoStream`, `audioStream`. No external-plan item kind.
- **LIB-009a**: A `cue` item SHALL hold a label and an ordered `actions` list (the same action records as header actions and slide actions: clear group, stage layout, timer, macro, Look, message, prop). Primary click SHALL dispatch those actions through `ICueDispatcher`. A cue item SHALL NOT occupy a layer slot by itself and SHALL NOT open a slide deck. A cue item with zero actions is valid and does nothing.
- **LIB-009b**: A `videoStream` item SHALL hold a label and a network stream `url` (`http`, `https`, `rtsp`, `rtmp`, `srt`). Primary click SHALL take the stream to the Media layer through the media cue path. An `audioStream` item SHALL hold a label and a `url` and SHALL take the stream to the Audio lane. The host SHALL validate the URL scheme at entry. An unreachable stream SHALL surface missing-source chrome on the row and a diagnostic; it SHALL NOT block the playlist or change other layers.
- **LIB-010**: Presentation items SHALL be executable (take slides). Media items SHALL be executable (cue trigger). Headers SHALL NOT occupy slide/media layer slots. Headers MAY dispatch configured **header actions** (start/stop/reset/reconfigure a named timer, run a macro) on primary click or when a playlist advance lands on the header—this is not a slide take-live. Placeholders SHALL NOT take live, occupy layer slots, or fire header actions.
- **LIB-011**: The same presentation MAY appear multiple times, including adjacent rows. Each row SHALL have its own item id, arrangement override, destination override, operator notes, and optional media-cue context.
- **LIB-012**: Reorder and delete SHALL target the selected occurrence(s). An explicit “all matching presentations” command MAY remove every occurrence of that `presentationId` in the playlist; default SHALL be selected rows only.
- **LIB-013**: Templates SHALL store structure (headers, placeholders, optional presentation/media refs). Expanding a template SHALL create a new playlist id and new item ids while copying labels. Unresolved placeholders SHALL remain until linked or replaced.
- **LIB-014**: Creating a playlist from a template SHALL NOT mutate the template. Saving a live playlist as a template SHALL copy structure without live session state.
- **LIB-015**: Arrangement override `null` SHALL mean the presentation’s default arrangement. Changing override SHALL NOT write the library `.cpres` arrangement list.
- **LIB-016**: Destination override `null` SHALL mean the presentation default destination. Effective destination SHALL drive take-live layer and **orange live ring** layer ([spec-design-authoring.md](spec-design-authoring.md) AUTH-050–061).
- **LIB-017**: Media playlist items SHALL reference cue ids from Media Bin / Audio Bin ([spec-design-media-audio.md](spec-design-media-audio.md)). Trigger SHALL use the same command path as drawer/bin clicks.

### Sidebar, delete semantics, notes, show views

- **LIB-018**: Show sidebar library list selection SHALL be independent of playlist selection. Adding from library to playlist SHALL NOT force the library selection to follow the playlist, or vice versa. Favorites/recents SHALL not couple those selections.
- **LIB-019**: Delete playlist item SHALL remove that occurrence (or selected occurrences) only. The library `.cpres` SHALL remain. Delete library presentation SHALL remove the file, drop all playlist occurrences of that id, clear recents/workspace if pointing at it, invalidate caches/prepared cues/thumbnails, and publish `PresentationDeleted`. If that presentation is live, live payload SHALL remain frozen until clear or a different take; diagnostics MAY mark source-missing.
- **LIB-020**: Slide notes SHALL persist on slides and MAY bind to stage current/next notes providers ([spec-design-stage-operator.md](spec-design-stage-operator.md)). Stage, search, and Reflow SHALL read the plain `notes` string. Optional `notesRtf` is Editor formatting only (AUTH-021).
- **LIB-021**: Operator notes SHALL persist on the playlist item (and optionally playlist header). They SHALL appear in Show Table/Easy (and inspector) only. They SHALL NOT render on audience layers and SHALL NOT substitute for slide notes on stage unless a stage element is explicitly bound to operator notes (default: no).
- **LIB-022**: Grid/Table/Easy and slides-by-group SHALL follow [spec-design-authoring.md](spec-design-authoring.md) AUTH-055–061 for the **selected playlist occurrence’s** arrangement and destination. Switching occurrence SHALL update selection and live rings without taking live. When the playlist (or library) browse stack already shows that occurrence’s cards, switching SHALL reuse those card instances — no thumbnail or transparency-checkerboard reload — and SHALL NOT restart output layer slots or recreate output hosts.
- **LIB-023**: Selecting a header or placeholder SHALL show structural inspector, not a slide deck. Primary click on a **placeholder** SHALL not dispatch take-live. Primary click on a **header** SHALL fire that header’s configured actions only (LIB-010), not a presentation take.

### Quick Search and Bibles (local only)

- **LIB-024**: Quick Search SHALL query local libraries (presentation title, authors, copyright fields, slide text), local playlists (name, headers, placeholders, operator notes), local media/audio cues (name, filename), and installed Bible translations (book/chapter/verse/keyword against local files).
- **LIB-025**: Quick Search SHALL NOT query or authenticate any external music, plan, or Bible service. No network round-trip is required for search.
- **LIB-026**: Open Quick Search from toolbar search or Ctrl+F. Results SHALL be source-tagged (`library`, `playlist`, `media`, `audio`, `bible`). Preview SHALL offer text and grid for library presentations.
- **LIB-027**: Ctrl+Enter (or Add) on a library hit SHALL add an occurrence to the **selected playlist** if one is selected; otherwise SHALL reveal the presentation in its library. Media hits SHALL add a media playlist item or open the bin per operator choice. Bible hits SHALL run generate (LIB-029) with destination chosen in the dialog (library and/or playlist).
- **LIB-028**: Bible translations SHALL be files the church installs locally (USFM, OSIS, or documented equivalent). The product SHALL NOT sell or download translations from a store.
- **LIB-029**: Bible generate SHALL create slides using the active Bible theme (verse/reference objects), options (verse numbers, break-on-new-verse, show translation name, reference placement **each slide / last slide / none**), and the **first audience screen** `RenderSize` (not theme pixel size). Output actions: save as new presentation in a chosen library, copy slides into the current presentation, or add the new presentation occurrence to the selected playlist. Provenance SHALL be `BibleGenerate` with translation id, passage query, and options hash. Bible workspace SHALL NOT edit generated slides in place; Save As then Editor. Windows shortcut to Bible SHALL be **Ctrl+Alt+B** (Ctrl+B remains Bold in Editor).
- **LIB-030**: Regenerating a Bible presentation SHALL preview replace vs keep local edits. Default SHALL preserve local text edits when the operator cancels replace.
- **LIB-031**: Copyright on presentations SHALL remain optional local metadata ([spec-design-authoring.md](spec-design-authoring.md) AUTH-007). Operators SHALL edit it in **Presentation info** from Editor (AUTH-025) or Show sidebar (LIB-051). Library list and Quick Search MAY index those fields. No usage reporting.

### Native packages

- **LIB-032**: Export/import of church content SHALL use `.cpres`, `.cplibrary`, and `.cpplaylist` per [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md), [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md), [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md). Writers SHALL NOT emit ProPresenter packages ([spec-design-import.md](spec-design-import.md) is inbound-only).
- **LIB-033**: Library package export SHALL include `library.json` and owned presentations (document or bundle mode per flags). Import SHALL allocate a new library id, remap paths into `Presentations/` with LIB-007 uniqueness, and preview copy size.
- **LIB-034**: Playlist package export SHALL preserve item order, duplicate occurrences, arrangement/destination overrides, headers, placeholders, and media item refs. Import SHALL create a new playlist id. Presentations copied to `Presentations/` SHALL NOT be auto-inserted into a library; the operator MAY add them later. Media cue refs SHALL relink by id then filename; unresolved cues SHALL import as placeholder-like media rows with missing-asset diagnostics.
- **LIB-035**: Package preview SHALL list item counts, media/font copy bytes, missing dependencies, and destructive outcomes before write. Confirm SHALL be required when replacing same-named files the operator opted to replace; default import SHALL add, not replace libraries.
- **LIB-036**: Support configuration portability is `.cpsupport` ([spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md), [spec-design-administration.md](spec-design-administration.md)). Playlist/library packages SHALL NOT silently include monitor ids or credentials.

### Catalog UX, indexing, Bible options, recovery

- **LIB-037**: Libraries and playlists MAY nest in folders for sidebar display. Folders SHALL be catalog structure only; they SHALL NOT change ownership. Dragging a presentation between library folders inside one library SHALL be reorder, not copy.
- **LIB-038**: Duplicate presentation **inside** a library SHALL be Copy (new id, `Title_2.cpres`). Duplicate playlist SHALL copy items with new item ids, same presentation refs, same overrides.
- **LIB-039**: Recents and favorites SHALL store ids, not paths alone. After move, recents SHALL still open the presentation. After delete, recents SHALL drop the id.
- **LIB-040**: Quick Search index SHALL refresh on `PresentationChanged`, `PresentationDeleted`, media/cue changes, playlist edits, and Bible install/uninstall. Stale hits SHALL open with “missing” diagnostics rather than crashing.
- **LIB-041**: Bible options SHALL persist per workspace: verse numbers, break-on-new-verse, display translation name, preserve font color (red letter), reference placement (**each / last / none**), theme id, **per-translation** verse vs reference object mapping. Generate SHALL snapshot those options into provenance.
- **LIB-042**: Keyword Bible search SHALL run against installed files only. Book aliases (Jn, John) SHALL resolve from a built-in alias table. Invalid passage SHALL show an error in the Bible dialog, not a blank presentation.
- **LIB-043**: Copy slides into current presentation SHALL append generated slides to the open document, assign them a new or existing Scripture group, preserve existing slide ids, and mark dirty/autosave. It SHALL NOT replace the live payload.
- **LIB-044**: Previous/Next verse commands from the Bible dialog MAY take generated slides live using destination Slide unless the operator chose Announcements. They SHALL create or reuse slides in a session buffer presentation if the operator has not saved yet, then persist on first save.
- **LIB-045**: Playlist folders and library folders SHALL support inline rename. Name collision SHALL append `_2` to the folder name, not the presentation ids.
- **LIB-046**: Selecting a playlist row SHALL load that occurrence’s deck. Selecting a library presentation SHALL load the library default arrangement and destination without changing playlist selection (LIB-018).
- **LIB-047**: Drag from library onto a placeholder SHALL replace the placeholder with a presentation occurrence, keep the same item index, and new item id kind `presentation`. Undo SHALL restore the placeholder.
- **LIB-048**: Media playlist items SHALL display cue name and missing-asset chrome. Primary click SHALL take the cue, not a slide. Ctrl+click SHALL select the row without taking.
- **LIB-049**: Graph-safe delete SHALL wait for in-flight thumbnail/prepare jobs for that id to cancel. Workspace `activePresentationId` matching the deleted id SHALL clear.
- **LIB-050**: Import of native `.cplibrary` SHALL not run the ProPresenter mapper ([spec-design-import.md](spec-design-import.md)). Foreign files dropped on the sidebar SHALL open the foreign import preview.
- **LIB-051**: Show sidebar presentation item menu SHALL include **Presentation info…**, which SHALL open the same copyright/defaults dialog as Editor (shared host dialog; [spec-design-authoring.md](spec-design-authoring.md) AUTH-025, AUTH-082, AUTH-007). Rename, resize (slide size), and presentation destination SHALL remain on that menu. Copyright SHALL NOT require opening Editor.
- **LIB-052**: Live catalog `Playlists/{Name}/Playlist.json` `items[]` SHALL persist `kind` with the same literals as [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md): `presentation`, `media`, `header`, `placeholder`. Missing `kind` SHALL read as `presentation`. The Show sidebar SHALL add **header** and **placeholder** rows to the selected playlist (plus menu and playlist context menu). Primary click on a header or placeholder SHALL follow LIB-023 (no presentation take).
- **LIB-053**: Playlist templates SHALL persist as catalog playlists with `isTemplate: true`. They SHALL NOT appear in the weekly Playlists list. The operator SHALL save a live playlist as a template and create a new weekly playlist from a template (LIB-013, LIB-014) from the Show sidebar create menu and playlist context menu. Expanding a template SHALL allocate a new playlist id and new item ids.

### Show sidebar: outline pane and items pane

The Show page is a standard WinUI page built on one `NavigationView` in `PaneDisplayMode="Left"`: the navigation pane is the sidebar and the `NavigationView` content is the slide deck. The pane has two stacked parts with a draggable divider: the **outline** (libraries, playlist folders, playlists) as the `NavigationView` menu items, above the **items pane** (the rows of the selected library or playlist) hosted in the pane footer. The feature set follows ProPresenter; the look follows WinUI defaults and the WinUI Gallery `NavigationView` samples.

- **LIB-054**: The outline SHALL be the `NavigationView` menu: a `NavigationViewItemHeader` "Libraries", one `NavigationViewItem` per library, a `NavigationViewItemHeader` "Playlists", then playlist folders as hierarchical `NavigationViewItem`s (expandable, nestable, children through `MenuItemsSource`) and playlists as leaf items. Headers are not selectable. Each item has an icon and uses the default `NavigationViewItem` template, height, padding, and selection indicator.
- **LIB-055**: The catalog SHALL persist **playlist folders**: `{ id, name, parentFolderId? }` in `folders[]`, and each playlist MAY carry `folderId`. A missing or unknown `folderId` SHALL read as the root. Folders are catalog structure only (LIB-037). Expanded/collapsed state per folder is a machine-local UI preference.
- **LIB-056**: The outline header SHALL expose a create menu with: New Library, New Presentation (Ctrl+N), New Playlist, New Playlist from Template (submenu of templates; disabled when none), New Playlist Folder. A new library, playlist, or folder SHALL appear in the tree in inline-rename state with a unique default name. A new playlist or folder SHALL be created inside the selected folder (or the folder of the selected playlist), else at the root.
- **LIB-057**: The pane SHALL use the standard `NavigationView` pane toggle button. With the pane open, the outline and the items pane are visible. With the pane closed (`LeftCompact`), only the icon rail shows: library, folder, and playlist icons with tooltips, and the items pane is hidden; selecting an icon still switches the source. The pane-open flag, the open pane width, and the divider position between outline and items pane SHALL persist as machine-local UI preferences. The create menu (LIB-056) is a button in the pane header next to the toggle. There is no separate outline collapse caret.
- **LIB-058**: Outline selection: a single click selects a library or a playlist and loads its rows in the items pane. A folder click selects the folder and shows an empty items pane with a "Select a playlist" hint; it does not change the deck. The active source row uses accent selection chrome. The last-selected library keeps a secondary (non-accent) marker while a playlist is active, and the reverse (LIB-018). Selecting a source SHALL NOT take anything live and SHALL NOT change the deck until an item is selected.
- **LIB-059**: Outline context menus. Library: Rename, Export Library…, Import Presentation…, Delete (Delete key). Playlist folder: New Playlist, New Playlist Folder, Rename, Duplicate (Ctrl+D), Delete. Playlist: Rename, Save As Playlist Template…, Export…, Duplicate (Ctrl+D), Delete. Right-click on empty outline space SHALL show the create menu (LIB-056). F2 SHALL start inline rename on the focused row. A second slow click on a selected row MAY start rename; a double click on a folder SHALL toggle expansion.
- **LIB-060**: Outline drag and drop: reorder libraries among libraries; reorder playlists and folders; drop a playlist or folder into a folder; a folder SHALL NOT drop into itself or a descendant. Dropping items-pane rows on a library follows LIB-GUD-002 (move; Ctrl = copy). Dropping items-pane rows on a playlist appends occurrences (LIB-003). A drop on a folder row that is collapsed SHALL expand it after a hover delay. Invalid targets SHALL show the "not allowed" cursor and accept nothing.
- **LIB-061**: Deleting a folder SHALL delete the playlists and folders inside it after a confirm that states the count of playlists; library presentations remain (LIB-CON-003). Duplicating a folder SHALL duplicate its subtree with new ids (LIB-038).
- **LIB-062**: The items pane header SHALL show `{n} ITEMS` for a library and `{n} ITEMS • {m} MINUTES` for a playlist, where minutes is the rounded-up sum of known durations of media and stream rows; the minutes part is omitted when the sum is zero. Hidden rows and header rows SHALL NOT count as items. A count of exactly one SHALL read `1 ITEM` and `1 MINUTE`.
- **LIB-062a**: A playlist occurrence whose presentation file, media asset, or stream cannot be resolved SHALL stay in the playlist in memory and on disk. Catalog load, repair, and save SHALL NOT prune such rows; only an explicit operator delete (LIB-019) removes an occurrence. The row shows missing-source chrome (LIB-064) and offers Relink.
- **LIB-063**: The items pane create menu SHALL depend on the active source. Library: New Presentation (Ctrl+N), Import Presentation…. Playlist: New Header, New Placeholder, New Cue, New Media Item… (picker over Media Bin cues and files), New Video Stream Item…, New Audio Stream Item…. New rows SHALL insert after the last selected row, else at the end. New header, placeholder, and cue rows SHALL enter inline rename.
- **LIB-064**: Items pane row chrome. Presentation: document icon, title, trailing owning-library name (playlist source only). Media and stream: kind icon, name, trailing duration `hh:mm:ss` when known. Cue: no leading icon, label. Placeholder: dashed outline icon, label in secondary text. Header: full-width band filled with the header color at reduced opacity, bold label, no icon. Missing source (presentation file, media asset, unreachable stream) SHALL show a warning glyph and tooltip; the row stays visible. Hidden rows SHALL render at reduced opacity with a hidden glyph.
- **LIB-065**: Header rows SHALL persist an optional `color` (`#RRGGBB`). The header menu SHALL offer Change Color with a fixed palette plus a custom color picker. A header without a color uses the neutral band.
- **LIB-066**: Playlist rows SHALL persist an optional `hidden` flag. Hide Item / Show Item toggles it for the selected rows. A hidden row SHALL be skipped by playlist advance (next/previous across items) and by the continuous-playlist deck, SHALL stay visible in the items pane (LIB-064), and MAY still be taken by an explicit primary click.
- **LIB-067**: Items pane selection and activation. Single click selects one row; Ctrl+click toggles; Shift+click extends; Ctrl+A selects all; Escape clears. Selecting a presentation row loads its deck (LIB-046) and takes nothing live. Primary click on a media, stream, or cue row SHALL select the row and show its card in the deck area; it SHALL take the cue only on Enter, double click, or a click on the deck card. This supersedes the single-click take in LIB-048 for the sidebar row; Ctrl+click still selects without any take. Header and placeholder rows follow LIB-023.
- **LIB-068**: Items pane keyboard: Up/Down move selection; Enter activates (presentation: focus the deck; media/stream/cue: take; header: fire header actions); F2 rename; Delete removes (LIB-019 semantics: occurrence in a playlist, presentation in a library, with confirm for library delete); Ctrl+C / Ctrl+V copy and paste rows (paste inserts after the selection; pasting into a playlist adds occurrences; pasting presentations into a library copies them per LIB-004); Ctrl+D duplicates.
- **LIB-069**: Items pane drag and drop: reorder within a playlist (multi-row, order preserved) with an insertion line; reorder within a library is allowed and persists library order; drag rows to an outline library or playlist (LIB-060); drop of `.cpres` or foreign files from Explorer runs import (LIB-050); drop of media files on a playlist inserts media items at the insertion line; drop of a library presentation on a placeholder follows LIB-047.
- **LIB-070**: Items pane context menus by row kind. Presentation in a library: Add to (playlists submenu), Move to (libraries submenu), Arrangement, Destination, Edit, Resize, Reflow, Presentation info…, Copy, Paste, Duplicate, Rename, Delete, Open File Location, Export as Bundle…, Export as Images…. Presentation in a playlist: Hide Item, Add to, Arrangement, Destination, Edit, Resize, Reflow, Presentation info…, Copy, Paste, Duplicate, Delete, Show in Library, Export as Bundle…, Export as Images…. Media: Rename, Hide Item, Add to, Open File Location, Copy, Paste, Duplicate, Delete, Relink Media…. Stream: Rename, Edit URL…, Hide Item, Copy, Paste, Duplicate, Delete. Cue: Rename, Hide Item, Add Action (submenu by action kind), Remove Action (submenu of current actions; disabled when none), Copy, Paste, Duplicate, Delete. Header: Hide Item, Change Color, Add Action, Remove Action, Copy, Paste, Duplicate, Rename, Delete. Placeholder: Rename, Link Presentation…, Copy, Paste, Duplicate, Delete. With a multi-selection, the menu SHALL show only commands valid for every selected row and apply them to all. Menu items that cannot run SHALL be disabled, not removed, except kind-specific items.
- **LIB-071**: Show in Library SHALL select the owning library in the outline, select the presentation row in the items pane, and scroll it into view. If the file is in no library, the command is disabled.
- **LIB-072**: The items pane filter box SHALL sit in the `NavigationView.AutoSuggestBox` slot at the top of the pane (LIB-076); in the closed pane it collapses to the standard search icon button, which opens the pane and focuses the box. The filter matches row label, presentation title, and owning-library name, case-insensitive, by substring. While a filter is active, non-matching rows are removed from view, headers stay only when a following row in their section matches, drag reorder is disabled, and the header count reads `{shown} OF {n} ITEMS`. Changing the active source clears the filter. Ctrl+F remains Quick Search (LIB-026); the filter is local to the pane.
- **LIB-073**: Empty states. No libraries and no playlists: the outline shows a short hint and the create menu button. Empty library: "No presentations" plus New Presentation and Import actions. Empty playlist: "Drag presentations here" plus the create menu. Filter with no match: "No items match".
- **LIB-074**: The live source marker: the outline row of the playlist or library that owns the live Slide-layer presentation, and that presentation's items-pane row, SHALL show a small live indicator that follows AUTH-060 colors. The indicator is driven by `ILiveSessionQueryService`, never by selection.
- **LIB-075**: Content-root refresh (REQ-PRO-012): when the catalog changes on disk, both panes SHALL update in place. Selection, scroll position, folder expansion, and an in-progress inline rename on an unaffected row SHALL survive. Row view models SHALL be diffed by stable id (library id, folder id, playlist id, playlist item id, presentation path for library rows), not rebuilt.
- **LIB-076**: WinUI controls: the Show page root SHALL be a `NavigationView` (`PaneDisplayMode="Left"`, no back button, no settings item) whose `Content` is the deck. The outline SHALL be data-bound through `MenuItemsSource` with a template selector that yields `NavigationViewItemHeader` and `NavigationViewItem` (LIB-054). The items pane SHALL be a `ListView` with a template selector and `SelectionMode="Extended"` in the pane footer, and it SHALL use the default `ListViewItem` container style: default min height, padding, corner radius, hover, pressed, and selection visuals. The filter box SHALL be the default `AutoSuggestBox` (query icon) in the `NavigationView.AutoSuggestBox` slot and filters the items pane. Spacing, padding, sizing, typography, and icons SHALL be the WinUI defaults as shown in the WinUI Gallery `NavigationView` and `ListView` pages: no custom row heights, no compact overrides, no custom selection chrome, `FontIcon`/`SymbolIcon` with Segoe Fluent Icons, theme resources only (the header band color is the one exception). Every row SHALL have an automation name `{kind}: {label}`; automation ids: `ShowNavigationView`, `ShowItemsList`, `ShowOutlineAddButton`, `ShowItemsAddButton`, `ShowItemsFilterBox`.
- **LIB-077**: Sidebar view models hold host state only (selection, expansion, filter, rename-in-progress). Every catalog mutation SHALL go through `ISidebarCatalogCommands` in `ChurchPresenter.Application`, which saves through `ICatalogService` and publishes on the content change bus. Sidebar views SHALL NOT resolve services from `App.Services`; view models are injected.

### Constraints, guidelines, patterns, security

- **LIB-CON-001**: The product SHALL NOT require external login, plan sync, or item-state synchronization to operate playlists and libraries locally.
- **LIB-CON-003**: Removing a playlist SHALL not delete library presentations.
- **LIB-GUD-001**: Confirm copy vs move in the UI with explicit verbs; default drag library→playlist is add occurrence (reference).
- **LIB-GUD-002**: Drag between libraries without modifier SHALL move; Ctrl-drag SHALL copy (document the gesture in the host).
- **LIB-PAT-001**: Sidebar and deck are host projections over catalog + document services. Mutations go through `ICatalogService` / document services, then content change bus.
- **LIB-PAT-002**: WinUI: library/playlist tree under `Features/Show/Sidebar`; Quick Search and Bible generate dialogs under `Features/Show/Dialogs` or `Features/Content`; view models `ViewModels/Show`; catalog/package/Bible services in `ChurchPresenter.Application/Services/Content` and `Services/Packages`.
- **LIB-SEC-001**: Native package zip entries SHALL be validated (no zip-slip, size/entry caps) using the same untrusted-archive rules as [spec-design-import.md](spec-design-import.md).
- **LIB-SEC-002**: Bible files SHALL be read as data. Generate SHALL NOT execute embedded scripts from translation files.

## 4. Interfaces & Data Contracts

```csharp
public enum PlaylistItemKind { Presentation, Media, Header, Placeholder, Cue, VideoStream, AudioStream }

public sealed record PlaylistItem(
    string ItemId,
    PlaylistItemKind Kind,
    string? PresentationId,
    string? CueId,
    string? ArrangementId,
    PresentationDestination? Destination,
    string? OperatorNotes,
    string Label);

public interface ICatalogService
{
    Task<Library> CreateLibraryAsync(string name, CancellationToken ct);
    Task CopyPresentationAsync(string presentationId, string targetLibraryId, CancellationToken ct);
    Task MovePresentationAsync(string presentationId, string targetLibraryId, CancellationToken ct);
    Task DeletePresentationAsync(string presentationId, CancellationToken ct);
    Task DeletePlaylistItemAsync(string playlistId, string itemId, CancellationToken ct);
}

public sealed record QuickSearchQuery(string Text, IReadOnlyList<string> Scopes);
public sealed record QuickSearchHit(string Source, string Id, string Title, string Preview);

public interface IQuickSearchService
{
    Task<IReadOnlyList<QuickSearchHit>> SearchAsync(QuickSearchQuery query, CancellationToken ct);
}

public sealed record BibleGenerateRequest(
    string TranslationId, string PassageQuery, string ThemeId,
    BibleSlideOptions Options, string? TargetLibraryId, string? TargetPlaylistId);
```

On-disk example: `Presentations/Holy Holy Holy.cpres` with `"presentationId": "…"` inside `manifest.json`; second copy `Presentations/Holy Holy Holy_2.cpres`.

| Field | Owner | Notes |
|---|---|---|
| `presentationId` | `.cpres` manifest | Stable across rename/move |
| `libraryId` | catalog | Ownership |
| `itemId` | playlist JSON | Occurrence identity |
| `arrangementId` | occurrence or null | Null = document default |
| `destination` | occurrence or null | Null = document default |
| `operatorNotes` | occurrence | Show-only |
| `notes` | slide | Stage-capable |

Quick Search scopes: `library`, `playlist`, `media`, `audio`, `bible`. Empty scope list SHALL mean all local scopes.

| Delete command | File | Other playlists | Live payload |
|---|---|---|---|
| Delete playlist item | kept | other occurrences kept | unchanged |
| Delete playlist | kept | n/a | unchanged |
| Delete presentation | removed | occurrences removed | frozen until clear/retake |
| Delete library | all owned files removed | occurrences removed | frozen |

## 5. Acceptance Criteria

- **AC-001**: Given presentation P in Library A, When P is added to a playlist twice, Then two item ids exist, both reference P, and deleting one row leaves P on disk (LIB-003, LIB-011, LIB-019).
- **AC-002**: Given P owned by A, When Copy to Library B, Then B has a new id and file; edits in B do not change A. When Move to B, Then id is unchanged and A no longer owns P (LIB-004).
- **AC-003**: Given `Welcome.cpres` exists, When saving another title Welcome, Then the file is `Welcome_2.cpres` and ids differ (LIB-007).
- **AC-004**: Given library selection Songs and playlist Sunday, When the operator selects a different playlist, Then Songs remains selected in the library list (LIB-018).
- **AC-005**: Given occurrence destination Announcements and arrangement Acoustic, When the operator selects that row, Then the deck shows Acoustic order and primary click updates Announcements only (LIB-016, LIB-022).
- **AC-006**: Given operator notes on a row and slide notes on slide 1, When Table view is shown, Then both can display; stage current-notes default uses slide notes, not operator notes (LIB-020, LIB-021).
- **AC-007**: Given Quick Search, When the operator types a title, Then local library/playlist/media/Bible hits may appear and no external-service HTTP client is invoked (LIB-024, LIB-025).
- **AC-008**: Given installed USFM and a passage, When Save as Presentation, Then a new library-owned `.cpres` exists with `BibleGenerate` provenance (LIB-029).
- **AC-009**: Given a playlist package import, When confirm completes, Then a new playlist exists, files are under `Presentations/` with unique names, and no library auto-owns those files (LIB-034).
- **AC-010**: Given delete library presentation that is referenced in two playlists, When confirmed, Then the file is gone and both playlists drop those occurrences (LIB-019).
- **AC-011**: Given a header with no timer/macro actions, When primary-clicked, Then live layers do not change (LIB-023). Given a header configured to start timer T, When primary-clicked, Then T starts and no slide/media slot is replaced (LIB-010).
- **AC-012**: Given expand template, When a placeholder remains, Then the playlist is valid and the placeholder is non-executable (LIB-013).
- **AC-013**: Given a placeholder at index 3, When a library presentation is dropped on it, Then index 3 is a presentation occurrence and the placeholder is gone (LIB-047).
- **AC-014**: Given Bible generate with break-on-new-verse, When a three-verse range is committed, Then at least three slides exist unless a slide is empty after options (LIB-029, LIB-041).
- **AC-015**: Given title `<>:"/\|?*`, When saved, Then the filename is `Untitled.cpres` or a sanitized non-empty name, never an invalid OS path (LIB-007).
- **AC-016**: Given recents pointing at P, When P is moved between libraries, Then recents still opens P (LIB-039).
- **AC-017**: Given a media playlist item with missing asset, When primary-clicked, Then a take is attempted, diagnostics show missing, and no presentation take occurs (LIB-048, LIB-010).
- **AC-018**: Given copy-to-current-presentation from Bible, When the open song is live, Then slides append in the document and the live payload is unchanged until retake (LIB-043).
- **AC-019**: Given a library presentation in the Show sidebar, When the operator chooses Presentation info… from that item menu and commits copyright fields, Then AUTH-007 fields persist on the `.cpres`, no licensing network is called, and Editor was not required (LIB-051, LIB-031, AUTH-007, AUTH-025).
- **AC-020**: Given a selected playlist, When the operator adds a header “Worship” and a placeholder “Message”, Then those rows persist with `kind` `header` and `placeholder`, appear in the playlist, and primary-clicking them does not open a presentation (LIB-052, LIB-023).
- **AC-021**: Given a weekly playlist with headers and songs, When the operator saves it as a template and later creates a new playlist from that template, Then the new playlist has a new id, new item ids, the same structure, `isTemplate` is false, and the template remains unchanged (LIB-053, LIB-013, LIB-014).

## 6. Test Automation Strategy

- **Test levels:** Unit (naming uniqueness, copy vs move, occurrence delete, template expand, search indexing); integration (package round-trip, graph-safe delete, Bible generate to `.cpres`); UI (sidebar independence, add-to-playlist, Quick Search add) via winapp on the packaged app.
- **Frameworks:** xUnit, FluentAssertions, Moq. `ContentNaming` and catalog tests in App.Tests; zip packages in Core.Tests. UI: winapp CLI / WinApp MCP, not F5 / `dotnet run`.
- **Test data:** Temp content roots; tiny USFM fixtures; Moq file pickers. No live external-service APIs.
- **CI/CD:** xUnit on PR; package import tests with crafted zip (including zip-slip rejection).
- **Coverage:** LIB-006/007, copy/move, delete semantics, Quick Search scope filter, Bible generate options, package remap.
- **Performance:** Quick Search on 5k presentations SHALL return first page without blocking UI more than one dispatcher hop after index hit.

## 7. Rationale & Context

Operators reuse one lyric document across services and must not destroy it by pruning a Sunday playlist. Filenames that match titles help USB handoff; ids in JSON keep duplicates and renames safe. Local-only search and local Bibles keep the product usable offline. Templates let a church sketch a service before every song exists. Operator notes are for the booth; slide notes are for the platform. Native packages are the portability story; third-party import stays one-way and separate.

## 8. Dependencies & External Integrations

### External Systems

- **EXT-001**: None. No plan, lyric, or Bible store APIs.

### Third-Party Services

- **SVC-001**: None.

### Infrastructure Dependencies

- **INF-001**: Content root, catalog, file access ([spec-architecture-content.md](spec-architecture-content.md), [spec-architecture-file-access.md](spec-architecture-file-access.md)).
- **INF-002**: Show host sidebar ([spec-architecture-winui-host.md](spec-architecture-winui-host.md)).

### Data Dependencies

- **DAT-001**: Catalog + presentation schemas ([spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md), [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md), [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md), [spec-schema-domain-models.md](spec-schema-domain-models.md)).
- **DAT-002**: Operator-provided Bible files on disk.

### Technology Platform Dependencies

- **PLT-001**: WinUI 3 / .NET 10.
- **PLT-002**: Runtime take-live for executable items ([spec-architecture-runtime.md](spec-architecture-runtime.md)).

### Compliance Dependencies

- **COM-001**: Churches must hold rights to installed Bible files; the app displays and generates only.

## 9. Examples & Edge Cases

```text
Copy vs move:
  Songs/Welcome.cpres id=W
  Copy → Seasonal/Welcome.cpres or Welcome_2.cpres id=W2
  Move → Seasonal/Welcome.cpres id=W; Songs catalog drops W

Delete:
  Playlist item delete → occurrence gone, file remains
  Library presentation delete → file gone, all occurrences gone, live frame frozen

Quick Search "john 3:16":
  bible hit → generate dialog
  library hit "John 3" sermon → add occurrence

Orphan after playlist package import:
  Presentations/ImportedSong.cpres exists
  not in any library.presentations[] until operator adds
```

Empty library: playlist may still hold media/header/placeholder items. Empty playlist: deck empty; library browse still works. Title `CON` / reserved Windows device names: sanitizer SHALL prefix or substitute `Untitled` if the OS would reject the name. Concurrent copy to same title: uniqueness is checked at write; loser gets `_n`.

Bible generate with two translations: plus-button adds a second text column or stacked verse objects per theme mapping; provenance stores both translation ids.

Playlist template with a presentation ref that was later deleted: expand SHALL convert that slot to a placeholder with warning `MissingTemplateRef`.

Operator notes 10k characters: persist; Table view truncates with expand; audience still never shows them.

Search “ ” (whitespace): return empty set, not the full catalog.

Library delete confirm lists “Used in 3 playlists (12 occurrences)”; cancel leaves disk unchanged.

Package import document-mode `.cpres` without media: presentations open; media missing chrome; search-path relink available.

## 10. Validation Criteria

- Naming tests match `_2` suffix and JSON id stability.
- Copy/move/delete matrix covered; live freeze on missing source covered.
- Sidebar selection independence covered by winapp.
- Presentation info from library item menu persists copyright without opening Editor (LIB-051).
- Quick Search tests fail if an external-service client is constructed.
- Bible generate tests use local fixtures only.
- Package import does not write ProPresenter formats; zip-slip rejected.
- Playlist item kind enum has exactly the seven kinds in LIB-009.
- Sidebar outline and items panes meet LIB-054–LIB-077; winapp checks use the automation ids in LIB-076.

## 11. Related Specifications / Further Reading

- [spec-design-authoring.md](spec-design-authoring.md)
- [spec-design-media-audio.md](spec-design-media-audio.md)
- [spec-design-import.md](spec-design-import.md)
- [spec-design-administration.md](spec-design-administration.md)
- [spec-design-stage-operator.md](spec-design-stage-operator.md)
- [spec-design-outputs-broadcast.md](spec-design-outputs-broadcast.md)
- [spec-schema-cpres-v1.md](spec-schema-cpres-v1.md)
- [spec-schema-cplibrary-v1.md](spec-schema-cplibrary-v1.md)
- [spec-schema-cpplaylist-v1.md](spec-schema-cpplaylist-v1.md)
- [spec-schema-cpsupport-v1.md](spec-schema-cpsupport-v1.md)
- [spec-schema-domain-models.md](spec-schema-domain-models.md)
- [spec-architecture-content.md](spec-architecture-content.md)
- [spec-architecture-product-model.md](spec-architecture-product-model.md)
- [spec-architecture-file-access.md](spec-architecture-file-access.md)
- [spec-process-verification.md](spec-process-verification.md)
