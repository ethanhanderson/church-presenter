# ProPresenter gap catalog

This catalog lists the ProPresenter pages, editors, windows and settings that ChurchPresenter does not have yet. Each item gets a placement in the current app (Show, Edit or Settings) and the WinUI controls to design it with.

Source: a walk through ProPresenter 22.2 on 2026-12-20, through its menus, toolbar views, the More editors, the right-side panels, the View windows and every Settings section. The walk did not change ProPresenter's data or output.

## Design rule

Before any item is coded, redesign it with WinUI principles and WinUI Gallery or Community Toolkit controls (`winapp find-ui`). Keep the parts of the ProPresenter flow that work well. Improve the rest. ProPresenter is the reference for behavior, not for controls or layout.

## What ChurchPresenter already covers

These ProPresenter features have a counterpart now, so the catalog does not list them again:

- Show view: playlist, slide grid, easy view and table view, media bin, audio bin, preview with a screen picker, clear buttons and clear groups.
- Show panels: Audio, Stage (with stage message), Timers, Messages, Props, Macros.
- Edit view: slide canvas, object inspector, label, hot key, enabled, notes, theme, arrangement, slide background media.
- Text: letter spacing, line spacing and a soft shadow.
- Media: speed, flip, trim and an end action for each item.
- Service items without words: a cue is a list of actions, such as a video with a look and a timer. The layers that its actions do not name stay as they are. A header can have a color.
- Props and stage layouts on a canvas with the objects of a slide. Several props can be live together, each with its own transition and time to clear. A stage layout has live parts, such as the words, the next item, a timer, or the picture of another screen.
- Reflow editor with one text box for each slide.
- Bible view: the scripture dialog and lookup.
- More menu: Stage editor, Theme editor and Props editor (Edit page tabs).
- Screens: audience and stage screens on displays, rehearsal windows, Identify (Settings › Screens). NDI output waits for the compositor (`roadmap.md`, section 2).
- Slide actions (S1 in `roadmap.md`): "Add action" in the slide menu on Show, and an Actions list in the Slide inspector on Edit.
- Looks: layer sets (Settings › Looks). A layer set hides or shows each layer, and can put another theme on the words of one screen.
- Stage layouts (Settings › Stage layouts).
- Macros, with steps, triggers, shortcuts, variables and collections (Settings › Macros).
- Audio devices, outputs and channel routing (Settings › Audio), with mute, solo and a test tone for each channel, and a mute and a test tone for each channel of the device. ProPresenter also has routes for each media item. That needs a map of routes on the media item, a matrix on its page, and one more step in `SoundPath`, from the channels of the file to the app channels.

## Out of scope

These ProPresenter parts stay out, as the branch rules say: Planning Center, ProContent, SongSelect, MultiTracks, the CCLI editor and copyright reporting, Resi, Amazing, account and seats, the ProPresenter cloud workspace and storage (the app gets its own sync: `roadmap.md`, section 7), analytics, crash report upload, beta updates, and ProPresenter Control (a web page).

## Gaps by placement

Priority: **1** helps every Sunday operator, **2** helps setup or rehearsal, **3** is for advanced or rare use.

### Show page

| # | ProPresenter feature | What it does | Placement | WinUI design | Pri |
|---|---|---|---|---|---|
| S2 | Continuous playlist | Built: when one item ends, the next item in the service starts. | Show: "Go on by itself" in View options. | `CheckBox` in the existing View options flyout. | 2 |
| S3 | Toolbar Text | Quick font, size, caps, alignment, stroke and shadow for the selected presentation, without the editor. | Show: "Quick format…" in the item's More options. | `CommandBarFlyout` anchored to the item header: `FontIcon` toggle buttons for alignment, `NumberBox` for size, `ToggleSplitButton` for stroke and shadow. Changes go through the undo stack. | 2 |
| S4 | Toolbar Theme | Apply a theme to the selected slides. Built: the Themes editor and `cpres apply-theme` apply a theme to a whole item. | Show: "Apply theme" in the slide context menu (multi-select). | `Flyout` with a `GridView` of theme thumbnails. Same picker as the Slides inspector theme box. | 2 |
| S5 | Capture: record and stream | Built: any screen goes to a file or to an RTMP server, with the sound of the app, an audio input, or both. Several can run together. Macros, slides, cues and `cpres` can start and stop them. | Show: "Record" in the title bar, with the time and any problem. The presets are T9. | A `DropDownButton` with a `Flyout`; a badge on it shows the time. | 3 |
| S6 | Timecode | Follows an incoming timecode signal and fires playlist items at set times. | Show: a timecode column in the service list, shown only when an input is set. Settings › Inputs for the source. | A `TextBlock` time column in the service `ListView` template; a status chip in the transport bar. | 3 |

### Edit page

| # | ProPresenter feature | What it does | Placement | WinUI design | Pri |
|---|---|---|---|---|---|
| E1 | Presentation details | Title, artist, author, album, publisher, year, artwork, and "Show on screen". | Edit: a Details section in the Presentation inspector. No CCLI number. | `Expander` with `TextBox`es in a two-column `Grid`; artwork in a `Button` with an image and a file picker; `ToggleSwitch` "Show on the last slide". | 2 |
| E2 | Presentation size and transition | The canvas size of one presentation (for example 1920 × 1080), and its default transition. | Edit: the Presentation inspector. | `ComboBox` of sizes with a custom entry; the existing `TransitionControl`. | 2 |
| E3 | Builds | Animate objects on a slide in steps (in, out, delay, duration). | Edit: a Build tab in the inspector, next to Presentation and Slide. | `SelectorBar` tab; a `ListView` of build steps with drag reorder; each row has a `ComboBox` effect and `NumberBox` delay and duration; a Play button previews on the canvas. | 3 |
| E4 | Mask editor | Built. Masks are shapes that crop a layer or a look (for example a rounded lower third). | Edit: a new "Mask" document type in the chooser, on the shared canvas. Layer sets choose a mask for each layer. | Same canvas and inspector as Props; the inspector has Name and Size only. A mask picker `ComboBox` in Settings › Looks. | 3 |
| E5 | Chord chart | Attach a chord chart file to a slide for the band's stage screen. | Edit: Slide inspector. Stage layouts get a chord chart region. | `Button` with a thumbnail and a file picker, plus Remove. | 3 |
| E6 | Rulers, theme guides, slide guides, zoom | Canvas aids from the Editor menu. | Edit: the canvas bottom bar, next to Safe area. | `ToggleButton`s with `FontIcon`s for rulers and guides; a zoom `Slider` with a `ComboBox` of presets. | 3 |
| E7 | Import text from the clipboard | Built: a song or a presentation from pasted words, with a preview of its slides and the order that it plays. A song knows headings such as "Verse 1", "Chorus:" and "[Bridge]". The words can come from a text file, also in an older encoding. One item gets at most 3,000 slides, also from `cpres`. | Edit chooser: New › From text…. It opens in Reflow. | A `ContentDialog` with `RadioButtons`, a title, a multi-line `TextBox` and a `GridView` of slide cards. | 1 |

### Settings pages

| # | ProPresenter section | What it holds | Placement | WinUI design | Pri |
|---|---|---|---|---|---|
| T1 | Groups and Slide labels | Built: names, colors, order and the key of a group. A change reaches every slide. | Settings › Groups and labels. | A `SelectorBar` for groups and labels, and a `ListView` that can be reordered; each row has a color button with a `Flyout`, a name `TextBox`, a key button and a menu. | 1 |
| T2 | Key mappings | Built: the keys of commands, macros, slide groups and slides, with search, filters and a reset. | Settings › Keyboard shortcuts. Ctrl+1 and Ctrl+2 stay fixed. | `AutoSuggestBox` search, a `SelectorBar` for the filters (All, Customized, No key, Conflicts), a list for each part of the app; a `ContentDialog` records the next key, and its `InfoBar` names a conflict. | 1 |
| T3 | Bibles | Installed translations and the default one. | Make the existing "Bibles" card open a page. KJV and other public-domain texts only. | A `ListView` of translations with a default `RadioButton`; Import in a `CommandBar`. | 2 |
| T4 | Network | Network name, port, remote control on or off with a password, stage app on or off, a TCP/IP API port, the NDI network card. | Make the existing "Remote control" card open Settings › Network. | `SettingsExpander` groups; `ToggleSwitch` with a `PasswordBox`; `NumberBox` for ports; a read-only IP address with a copy button. | 2 |
| T5 | Inputs | Built: Settings › Video inputs, and the inputs in Settings › Audio, each with a delay. The microphone button beside the screen picker of the Show page turns an audio input on, shows its level and mutes it. ProPresenter can start with an input on; the app does not, because a live microphone can give feedback. Video inputs (cameras, capture cards) and audio inputs: name, device, audio source, delay, a live preview. | New page: Settings › Inputs. A video input is then a media bin item and a slide action. | `SelectorBar` Video / Audio; a `ListView` of inputs with Add and Remove; a preview area; `ComboBox` device pickers; `NumberBox` delay. | 2 |
| T6 | Screens: rendering and launch | Built: turn on screens at launch, performance numbers, 8 or 10 bits. The outputs draw on the graphics card. The timing source needs no choice, because each output follows its own display. | Settings › Screens: a Rendering section at the bottom. | Toolkit `SettingsCard`s with `ToggleSwitch` and `ComboBox`. | 2 |
| T7 | Screens: one output in detail | Built: the same picture or one wide picture with a blend, background color, output color, corner pin, fill and key for a video mixer, video delay. Missing: output target, which needs a video card with its SDK (`roadmap.md`, section 1). | New sub-page: Settings › Screens › (screen name), as Audio › (output) works now. | `BreadcrumbBar` trail; `SelectorBar` for Hardware, Color, Corner pin and Alpha key; corner pin as four `NumberBox` pairs over a drawn preview; a `ColorPicker` for the screen color. | 2 |
| T8 | Test patterns and windowed outputs | Built: test patterns with text and a logo on chosen screens, a pattern for the sync of picture and sound, and rehearsal windows. | Settings › Screens: a Test pattern section and an "Add windowed output" item. | `SettingsExpander` with a pattern `ComboBox`, a screen `ComboBox`, a `TextBox` for the text, and a `ToggleSwitch` "Show now"; windowed output in the existing Add menu. | 2 |
| T9 | Capture | Built: the screen, the destination, size, rate, format, quality and sound of each preset. The app does not show the stream key again; Windows keeps it, outside the library and its backups. | Settings › Recording and streaming. | A list of `SettingsCard`s and a page for each preset, with `ComboBox`es, a folder picker and a `PasswordBox`. | 3 |
| T10 | Media and Import | Built: an import copies the file into the library, a name that is taken gets a number, and Settings › Library shows missing files, files that are not in the bins, and deleted items. Settings › Media has the defaults for images and videos (behavior, size, end), the audio behavior of foreground media, and the media that nothing uses. Alt+click puts an item on without playing. Missing: a time that an image stays before the next one. | Settings › Media. One page for both ProPresenter sections. | Toolkit `SettingsCard`s grouped by "New files", "Playback" and "Storage"; a `Button` "Clean up unused media" opens a `ContentDialog` that lists the files and their size before it deletes anything. | 2 |
| T11 | Devices and MIDI map | Control lighting, switchers and other devices; map MIDI notes to commands. | New page: Settings › Devices. | A `GridView` of device tiles with an "Add device" tile that opens a `ContentDialog`; the MIDI map as a `ListView` like the key mappings page. | 3 |
| T12 | Language | The app language. | Settings root: a `ComboBox` card. | `SettingsCard` with a `ComboBox`; an `InfoBar` says that a restart applies it. | 3 |

### Scheduling

| # | ProPresenter feature | What it does | Placement | WinUI design | Pri |
|---|---|---|---|---|---|
| C1 | Calendar | Built: a clock-time trigger can keep to some days of the week. Missing: a date, an end date and the "Upcoming" list. Scheduled events: a start date and time, repeat on weekdays, an end date, and one action (for example open a playlist or run a macro). | Settings › Macros, as a richer clock-time trigger: date, repeat days and end date. An "Upcoming" list shows the next runs. Do not add a separate calendar window. The macro engine has clock-time triggers already, so a macro is the action. | `CalendarDatePicker` and `TimePicker`; weekday chips as `ToggleButton`s in an `ItemsRepeater`; an "Ends" `CalendarDatePicker`; an Upcoming `ListView` sorted by time. | 2 |

### File menu work

| # | ProPresenter feature | What it does | Placement | WinUI design | Pri |
|---|---|---|---|---|---|
| F1 | Export | Presentation, presentation bundle (with media), text, slide images, playlist, themes. | Library dialog and Edit: "Export…" in the item's More menu. | Built for packages with media; text and slide images are left. A `ContentDialog` with `RadioButtons` for the format and a save picker. | 2 |
| F2 | Print | Print lyric sheets or slide handouts. | Show and Edit: "Print…" in More options. | Windows print dialog (`PrintManager`) with a print preview. | 3 |
| F3 | Import file, library or PowerPoint | Bring in presentations from files, another library or PowerPoint. | Library dialog: an Import button. | Built for packages, as a page in Settings with a choice for each item; PowerPoint is left. | 2 |

## New page: not recommended

The walk found no group of features that needs a third page next to Show and Edit:

- Live work (actions, capture, timecode, quick format) belongs where the operator already is: Show.
- Content work (details, builds, masks, chord charts) uses the canvas: Edit.
- Setup (groups, shortcuts, inputs, network, capture, devices, media) is done once and fits Settings, as Screens and Macros do now.
- Scheduling fits the macro engine, which already has time triggers.

If the inputs and capture items grow (several cameras, multi-view, recording status), a "Production" page could hold the inputs preview and the capture controls. That is not needed now.

## Suggested order

1. Priority 1: E7 new from text, T1 groups and labels, T2 key mappings. Built.
2. Priority 2: the Settings pages that have cards with no page today (T3 Bibles, T4 Network), then the rest of T7 for screens, C1 scheduling, E1 and E2 presentation details.
3. Priority 3 when the app needs them.
