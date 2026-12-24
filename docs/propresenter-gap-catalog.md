# ProPresenter gap catalog

This catalog lists the ProPresenter pages, editors, windows and settings that ChurchPresenter does not have yet. Each item gets a placement in the current app (Show, Edit or Settings) and the WinUI controls to design it with.

Source: a walk through ProPresenter 22.2 on 2026-12-20, through its menus, toolbar views, the More editors, the right-side panels, the View windows and every Settings section. The walk did not change ProPresenter's data or output.

## Design rule

Before any item is coded, redesign it with WinUI principles and WinUI Gallery or Community Toolkit controls (`winapp find-ui`). Keep the parts of the ProPresenter flow that work well. Improve the rest. ProPresenter is the reference for behavior, not for controls or layout.

## What ChurchPresenter already covers

These ProPresenter features have a counterpart now, so the catalog does not list them again:

- Show view: playlist, slide grid, easy view and table view, media bin, audio bin, preview with a screen picker, clear buttons and clear groups.
- Show panels: Audio, Stage (with stage message), Timers, Messages, Props, Macros.
- Edit view: slide canvas, object inspector, hot key, label, enabled, notes, theme, arrangement, slide background media.
- Reflow editor with one text box for each slide.
- Bible view: the scripture dialog and lookup.
- More menu: Stage editor, Theme editor and Props editor (Edit page tabs).
- Screens: audience and stage screens, NDI output, Detect and Identify (Settings › Screens).
- Looks: layer sets (Settings › Layer sets).
- Stage layouts (Settings › Stage layouts).
- Macros, with steps, triggers, shortcuts, variables and collections (Settings › Macros).
- Audio devices, outputs and routing (Settings › Audio).

## Out of scope

These ProPresenter parts stay out, as the branch rules say: Planning Center, ProContent, SongSelect, MultiTracks, the CCLI editor and copyright reporting, Resi, Amazing, account and seats, cloud workspace and storage, analytics, crash report upload, beta updates, and ProPresenter Control (a web page).

## Gaps by placement

Priority: **1** helps every Sunday operator, **2** helps setup or rehearsal, **3** is for advanced or rare use.

### Show page

| # | ProPresenter feature | What it does | Placement | WinUI design | Pri |
|---|---|---|---|---|---|
| S1 | Slide actions and the Action Palette | A slide can carry actions: clear a layer, start media, audio, a playlist, a video input, a stream, a stage layout, a timer, a prop, a look, a message, a macro or a capture. The palette is a window of actions to drag onto slides. | Show: an "Add action" item in the slide context menu. Edit: an Actions section in the Slide inspector. Do not make a separate palette window. | `DropDownButton` or `MenuFlyout` with `MenuFlyoutSubItem` groups (Clear, Media, Show controls). Actions show as removable chips (`ItemsRepeater` of small `Button`s) under the slide card, and as an `Expander` list in the inspector. Keep drag from the media bin onto a slide. | 1 |
| S2 | Continuous playlist | When one item ends, the next item in the service starts. | Show: a toggle in View options. | `ToggleMenuFlyoutItem` in the existing View options flyout. | 2 |
| S3 | Toolbar Text | Quick font, size, caps, alignment, stroke and shadow for the selected presentation, without the editor. | Show: "Quick format…" in the item's More options. | `CommandBarFlyout` anchored to the item header: `FontIcon` toggle buttons for alignment, `NumberBox` for size, `ToggleSplitButton` for stroke and shadow. Changes go through the undo stack. | 2 |
| S4 | Toolbar Theme | Apply a theme to the selected slides. | Show: "Apply theme" in the slide context menu (multi-select). | `Flyout` with a `GridView` of theme thumbnails. Same picker as the Slides inspector theme box. | 2 |
| S5 | Capture: record and stream | Record the program output to disk, or stream it, with a preset, a source screen and a destination. | Show: a record button with a timer in the top bar. Settings › Capture for presets (see T9). | `ToggleButton` with a red dot glyph and an elapsed time; an `InfoBar` reports a failure. Resi stays out; disk and RTMP only. | 3 |
| S6 | Timecode | Follows an incoming timecode signal and fires playlist items at set times. | Show: a timecode column in the service list, shown only when an input is set. Settings › Inputs for the source. | A `TextBlock` time column in the service `ListView` template; a status chip in the transport bar. | 3 |

### Edit page

| # | ProPresenter feature | What it does | Placement | WinUI design | Pri |
|---|---|---|---|---|---|
| E1 | Presentation details | Title, artist, author, album, publisher, year, artwork, and "Show on screen". | Edit: a Details section in the Presentation inspector. No CCLI number. | `Expander` with `TextBox`es in a two-column `Grid`; artwork in a `Button` with an image and a file picker; `ToggleSwitch` "Show on the last slide". | 2 |
| E2 | Presentation size and transition | The canvas size of one presentation (for example 1920 × 1080), and its default transition. | Edit: the Presentation inspector. | `ComboBox` of sizes with a custom entry; the existing `TransitionControl`. | 2 |
| E3 | Builds | Animate objects on a slide in steps (in, out, delay, duration). | Edit: a Build tab in the inspector, next to Presentation and Slide. | `SelectorBar` tab; a `ListView` of build steps with drag reorder; each row has a `ComboBox` effect and `NumberBox` delay and duration; a Play button previews on the canvas. | 3 |
| E4 | Mask editor | Masks are shapes that crop a layer or a look (for example a rounded lower third). | Edit: a new "Mask" document type in the chooser, on the shared canvas. Layer sets choose a mask for each layer. | Same canvas and inspector as Props; the inspector has Name and Size only. A mask picker `ComboBox` in Settings › Layer sets. | 3 |
| E5 | Chord chart | Attach a chord chart file to a slide for the band's stage screen. | Edit: Slide inspector. Stage layouts get a chord chart region. | `Button` with a thumbnail and a file picker, plus Remove. | 3 |
| E6 | Rulers, theme guides, slide guides, zoom | Canvas aids from the Editor menu. | Edit: the canvas bottom bar, next to Safe area. | `ToggleButton`s with `FontIcon`s for rulers and guides; a zoom `Slider` with a `ComboBox` of presets. | 3 |
| E7 | Import text from the clipboard | Make a presentation from pasted lyrics. | Edit chooser: "New from text…". It opens Reflow with the text split into slides at blank lines. | A `ContentDialog` with a multi-line `TextBox`; the result opens in the Reflow tab. | 1 |

### Settings pages

| # | ProPresenter section | What it holds | Placement | WinUI design | Pri |
|---|---|---|---|---|---|
| T1 | Groups and Slide labels | Group names and colors, and slide label names and colors. Groups link to key mappings. | New page: Settings › Groups and labels. Today the group colors are fixed in code. | Toolkit `SettingsCard`s in a list; each row has a name `TextBox` and a color swatch `Button` that opens a `ColorPicker` in a `Flyout`; Add and Remove in a `CommandBar`. A `HyperlinkButton` opens the group's shortcut. | 1 |
| T2 | Key mappings | Every command and its key, with filters: All, Menu, Show, Unused, Customized, Conflicts. | Make the existing "Keyboard shortcuts" card open a page. Ctrl+1 and Ctrl+2 stay fixed. | `SelectorBar` for the filters, `AutoSuggestBox` search, a grouped `ListView` with a `Grid` template (Command, Key); a key-capture `Button` that records the next key; an `InfoBar` names a conflict. | 1 |
| T3 | Bibles | Installed translations and the default one. | Make the existing "Bibles" card open a page. KJV and other public-domain texts only. | A `ListView` of translations with a default `RadioButton`; Import in a `CommandBar`. | 2 |
| T4 | Network | Network name, port, remote control on or off with a password, stage app on or off, a TCP/IP API port, the NDI network card. | Make the existing "Remote control" card open Settings › Network. | `SettingsExpander` groups; `ToggleSwitch` with a `PasswordBox`; `NumberBox` for ports; a read-only IP address with a copy button. | 2 |
| T5 | Inputs | Video inputs (cameras, capture cards) and audio inputs: name, device, audio source, delay, a live preview. | New page: Settings › Inputs. A video input is then a media bin item and a slide action. | `SelectorBar` Video / Audio; a `ListView` of inputs with Add and Remove; a preview area; `ComboBox` device pickers; `NumberBox` delay. | 2 |
| T6 | Screens: rendering and launch | Built: turn on screens at launch. Missing: performance stats on screen, timing source, bit depth, GPU rendering. | Settings › Screens: a Rendering section at the bottom. | Toolkit `SettingsCard`s with `ToggleSwitch` and `ComboBox`. | 2 |
| T7 | Screens: one output in detail | Built: the same picture or one wide picture with a blend, background color, output color, corner pin. Missing: alpha key, output target and video delay. | New sub-page: Settings › Screens › (screen name), as Audio › (output) works now. | `BreadcrumbBar` trail; `SelectorBar` for Hardware, Color, Corner pin and Alpha key; corner pin as four `NumberBox` pairs over a drawn preview; a `ColorPicker` for the screen color. | 2 |
| T8 | Test patterns and windowed outputs | Built: six test patterns with text on chosen screens, and rehearsal windows. Missing: a logo in the pattern, and a pattern for audio and video sync. | Settings › Screens: a Test pattern section and an "Add windowed output" item. | `SettingsExpander` with a pattern `ComboBox`, a screen `ComboBox`, a `TextBox` for the text, and a `ToggleSwitch` "Show now"; windowed output in the existing Add menu. | 2 |
| T9 | Capture | Presets, source screen, destination (disk file or RTMP), format. | New page: Settings › Capture. | `SettingsExpander` per preset; `ComboBox`es; a folder picker for disk; a `TextBox` for the RTMP URL and a `PasswordBox` for the key. | 3 |
| T10 | Media and Import | Copy imported media into the content folder, clean up unused media, Alt-click to stop autoplay, audio behavior of foreground media, what to do with a duplicate name, scaling, and image and video defaults (behavior, duration, next, playback, end). | New page: Settings › Media, from the existing "Content folder" card. One page for both ProPresenter sections. | Toolkit `SettingsCard`s grouped by "Content folder", "When media is added" and "Playback"; a `Button` "Clean up unused media" opens a `ContentDialog` that lists the files and their size before it deletes anything. | 2 |
| T11 | Devices and MIDI map | Control lighting, switchers and other devices; map MIDI notes to commands. | New page: Settings › Devices. | A `GridView` of device tiles with an "Add device" tile that opens a `ContentDialog`; the MIDI map as a `ListView` like the key mappings page. | 3 |
| T12 | Language | The app language. | Settings root: a `ComboBox` card. | `SettingsCard` with a `ComboBox`; an `InfoBar` says that a restart applies it. | 3 |

### Scheduling

| # | ProPresenter feature | What it does | Placement | WinUI design | Pri |
|---|---|---|---|---|---|
| C1 | Calendar | Scheduled events: a start date and time, repeat on weekdays, an end date, and one action (for example open a playlist or run a macro). | Settings › Macros, as a richer clock-time trigger: date, repeat days and end date. An "Upcoming" list shows the next runs. Do not add a separate calendar window. The macro engine has clock-time triggers already, so a macro is the action. | `CalendarDatePicker` and `TimePicker`; weekday chips as `ToggleButton`s in an `ItemsRepeater`; an "Ends" `CalendarDatePicker`; an Upcoming `ListView` sorted by time. | 2 |

### File menu work

| # | ProPresenter feature | What it does | Placement | WinUI design | Pri |
|---|---|---|---|---|---|
| F1 | Export | Presentation, presentation bundle (with media), text, slide images, playlist, themes. | Library dialog and Edit: "Export…" in the item's More menu. | A `ContentDialog` with `RadioButtons` for the format and a save picker. | 2 |
| F2 | Print | Print lyric sheets or slide handouts. | Show and Edit: "Print…" in More options. | Windows print dialog (`PrintManager`) with a print preview. | 3 |
| F3 | Import file, library or PowerPoint | Bring in presentations from files, another library or PowerPoint. | Library dialog: an Import button. | A file picker and a `ContentDialog` for the same-name choice (see T10). | 2 |

## New page: not recommended

The walk found no group of features that needs a third page next to Show and Edit:

- Live work (actions, capture, timecode, quick format) belongs where the operator already is: Show.
- Content work (details, builds, masks, chord charts) uses the canvas: Edit.
- Setup (groups, shortcuts, inputs, network, capture, devices, media) is done once and fits Settings, as Screens and Macros do now.
- Scheduling fits the macro engine, which already has time triggers.

If the inputs and capture items grow (several cameras, multi-view, recording status), a "Production" page could hold the inputs preview and the capture controls. That is not needed now.

## Suggested order

1. Priority 1: S1 slide actions, E7 new from text, T1 groups and labels, T2 key mappings.
2. Priority 2: the Settings pages that have cards with no page today (T3 Bibles, T4 Network), then the rest of T7 for screens, T10 media, C1 scheduling, E1 and E2 presentation details.
3. Priority 3 when the app needs them.
