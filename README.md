# ChurchPresenter

A native Windows church presentation app (WinUI 3 / .NET 10).

It replaced a first app with layered projects, schemas and scripts. The tag `old-app` marks the last commit of that one.

## Goal

Sunday operators need a desktop app that can take slides and media live, route audience and stage screens, and run the service from one Windows machine. Behavior follows ProPresenter: libraries own presentations, playlists reference them, a click takes a slide live, and output is a stack of independent layers.

## What the app has now

- **Show** — the service plan with headers and cues, slide cards, take live, the media bin, transitions, clear buttons, and Record in the title bar. A cue is a service item with actions and no words.
- **Show controls** — Audio, Layers, Macros, Messages and Timers panels. The Macros panel runs macros and edits their name, look, collections and "run when the show opens".
- **Edit** — the slide canvas and its panels. Other canvas pages reuse this page's design. New > From text makes a song or a presentation from pasted words and shows its slides first. The same dialog chooses the library folder, the theme, the most lines on a slide and a title slide, and the next song starts with these choices. A new presentation gets its name, its slide size and its theme in one dialog.
- **Library** (a dialog, not a page) — one shared browser of every content type (songs, scripture, presentations, media, audio, themes, props, stage layouts), by folder and by service. The Show page opens it from "+" and the service picker; the Edit page opens it from the new-tab chooser.
- **Settings** — starts with what needs attention before a service, and each card says what is set now. It has: theme, library (backups, deleted items, missing files, content for another PC), groups and labels (names, colors, group keys), clear groups, keyboard shortcuts, macros (steps, triggers, variables, collections), MIDI devices and controls, remote control over the network, audience and stage screens (displays, rehearsal windows, a wide picture over several displays, corners, color, test patterns), looks, video inputs, recording and streaming, stage layouts, audio devices, outputs and routing, and what agents may do.
- **Agents** — `cpres.exe`, in the app's folder, lets an agent or a script read and change all of this. See below.

On every page, Ctrl+Z takes back the last change, and Ctrl+Y makes it again. In the service list, drag an item to another place, or press Delete to remove it. The arrow keys pass a disabled slide, and a click still shows it. On a canvas, Shift+click or a drag over an empty place selects several objects, and the arrow keys move them by 1 pixel (10 with Shift). A drag snaps to the other objects and to the screen, and Ctrl turns that off. Alt+drag makes a copy, and Ctrl+D, Ctrl+C and Ctrl+V work too. Drag just outside a corner to turn an object. Ctrl+wheel zooms, Space+drag moves the view, and Shift+1 shows the whole screen again. A double click on text edits its words. The panel at the side shows the properties of all selected objects: a change goes to each of them, a field says "Mixed" where they differ, and a drag on the letter of a number changes it. A number field also takes a sum, such as `1920/3`. Clear all also stops the macros that run.

The app saves all of this in a library on the computer, by itself, within about a second of each change. The content of a church, of a training and of a demo can each have its own library: see "Workspaces". A new library starts empty, and the setup can fill the first one with samples: see "The first start". Videos play on the outputs, and videos and the audio bin play their sound on the Main audio output, or on other outputs too: see "Sound". The live previews play them too, with small copies that the outputs never wait for; the cards and the pictures of a past moment show a still. Channel routing, with mute, solo and a test tone for each channel, sets which channels of the device play.

### The first start

A new library has themes, groups, looks and stage layouts, and one empty service. The app then asks three things in one dialog:

1. **Content** — samples (public-domain hymns, KJV scripture and drawn media, with a service for next Sunday), or an empty library.
2. **Displays** — which screen each display shows. A new library gets a proposal: a display without the app's window is for the audience, and the next one is for the stage.
3. **Look** — the colors of the app, and the theme that new presentations start with.

Nothing changes before "Finish". "Skip setup" keeps the empty library, and the dialog does not come back by itself. Settings › About ChurchPresenter opens it again, and it offers the samples as long as the library has no presentations. The samples only add: they never change or delete what is in the library. A service with no items shows buttons for the first song, scripture passage or library item.

### Slides that go on by themselves

A presentation can have a time for each slide, in "Timing…" of its menu, and it can start again after the last slide. A slide can have its own time, or wait for the operator. The header over the slides shows the time that is left and has a button to pause. A loop on the announcements layer goes on while the operator works in a song: it does not move the place that Next goes on from, and it does not replace the media of the song. A click, Next or Previous starts the time of the slide again.

### Preview, clear buttons and player

The top of the right column has one place for each thing. Nothing there moves while you work: only another width of the column or the window changes it. A click does the usual thing. To hold a button for a moment opens its menu: go on to a row and let go there, or let go on the button and then click a row. A right-click, a long press and the Down key open the same menu. Nothing happens when you let go beside the menu.

- **Clear buttons:** each layer belongs to one of four, by its kind. **Slides** has the slides, layers of slides and the stage. **Media** has media, video, shaders and colors. **Graphics** has messages, props, announcements and text layers. **Audio** has songs. A button is lit while one of its layers is on, and its icon is a lock while one of those is locked. A click clears them, and locked layers stay. Its menu has one row for each layer that is on, with its lock. That row also clears a locked layer.
- **Clear all:** its menu has your clear groups. While the pointer is on a row, the preview fades what the row would clear.
- **Undo** brings back what the last clear took away. Its menu has the last moments and the output history.
- **Preview:** hold it to show another screen there, to open it in its own window, or for the screen settings. The name of the screen is on the picture only when it is not the first audience screen.
- **Player:** a video or a song that ends has play, the time left and a slider. With two of them, each has one line, or its own slider when the column is wide. A video that plays again and again has only its name there; to pause it, hold Media. The menu of the play button has the jumps and what happens at the end.

### Room for each part

Drag the left edge of the right column to change its width, or select that edge and press the Left and Right keys. A double-click gives the usual width back. The app keeps the width as a part of the window, for this computer, so the same choice fits on a laptop and on a large display. The slides always keep room for two cards in a row.

- **Clear buttons** stay in two rows of three. When the column is wide enough for all six, they are in one row, in the same order. Their words are all to the right of the icons when there is room, else all under them.
- **Timers, messages, props, stage screens and macros** use as many columns as fit. In a wide column, the tabs also have their names.
- **Slides and media** fill their rows. In a small window the cards are smaller, so that more of them show. The sliders under them still set the size.

### Layers of slides

The slides of a presentation show on the slide layer. "Layer" in the menu of the presentation, and in its settings on the Edit page, has the other places:

- **Announcements** — above the slides.
- **A layer of your own** — "New layer…" makes one. It is above the slides, and it shows on the screens that show the slides. Its order, place and transition are in the Layers panel.
- **Stage only** — the stage screens show the slide, and the audience sees and hears no change. The media of the slide does not play. The next slide that the operator takes ends it.

Each layer has its own live slide, so a slide on one layer does not replace the slide of another. When a layer is removed, its presentations show on the slide layer.

A transition comes from the first of these that has one: the slide, the presentation, the layer, and then the setting for all slides on the Show page.

The header also shows what is not usual about an item: its layer, theme, text size and transition. "Play order" opens a row with the groups in the order that the show plays them. A click on a group scrolls to it, and its menu changes the order of a song.

### Changes during a service

The Show page can change slides without a visit to the editor. Ctrl+Z takes each change back.

- **Words:** Ctrl+E opens the words of the live slide, or of the selected one, beside its card. The screens change when you save with Ctrl+Enter or with a click outside, not while you type. Escape keeps the old words.
- **More slides at once:** Ctrl+click, Shift+click and Ctrl+A select slides, and none of them takes a slide live. The menu of a selected slide is for all of them: action, group, label, theme slide, transition, copy, duplicate, disable, delete. A slide that is on the screens cannot be deleted.
- **Order:** drag a slide or the selection. Whole groups of a song, dropped between two groups, change their place in the arrangement. Other slides join the group where they land, and the text beside the pointer says which one.
- **Media:** drag a picture or a video from the media bin to a slide, and it plays each time the slide comes. A sound becomes one of its actions, so it plays beside a picture.
- **Items:** Ctrl+click and Shift+click also select items in the service list. Drag them, or use the menu, to move, export or remove all of them as one step. What is on the screens stays, and the app says why.
- **A new item in its place:** "Add after this…" in the menu of an item puts the next song, scripture, cue or presentation right after it. In "Add", type a name and press Enter for the first result. "From text…" makes a song or a presentation from words. A cue with no actions is a reminder for the operator.
- **Something that is not ready:** "To do…" in "Add" keeps a place in the service, such as for the song of a guest. Settings names it under what needs attention, and the arrow keys pass it. "Replace with…" in the menu of any item puts another one in its place, as one step.
- **What did it say?** A short message, such as what an agent did, is at the bottom middle of the window and goes away by itself. It has Undo when Ctrl+Z takes back just that. An import shows there how far it is, with "Cancel", until it ends.
- **What is wrong?** The bell at the right end of the title bar has only what you have to solve or check. A problem of the app or the show turns it red or yellow on every page, with its name and the number of problems: a screen without its display, a test pattern, a recording or a stream that stopped, a camera without a picture, a video that cannot play, files that an import left out, a library that did not open or save. It stays there until it is solved, or until you close it, and the list has the button to put it right. A problem of one page is right below the title of that page. The rules are in `Data/Alerts.cs`.

## Import a PowerPoint file

"PowerPoint…" in "Add" puts a presentation in the service. "From PowerPoint…" on the Edit page does the same, and "Import…" in the library dialog puts it in the library only. A file can also be dropped on a place in the service list.

The slides become real slides: words, shapes, tables, pictures and backgrounds are objects that the editor can change. Sections become groups. Notes, hidden slides, the slide size, transitions, slide times and the animations that bring something in come along. The dialog shows the slides before anything is in the library, and it lists what is not the same as in PowerPoint, with the numbers of the slides. A click on a line shows the slide. The pictures go to a media folder with the name of the presentation. All of it is one undo step.

- "Use only the words…" makes slides from the words alone, with a theme of the app.
- The app reads `.pptx`, `.ppsx`, `.potx` and the same with macros, which never run. It cannot read the old `.ppt` format or a file with a password.
- Charts, effects such as shadows and 3-D, and animations that move or change an object are left out. The list says so.
- The reader is `Data/PowerPointReader*.cs`. It needs no Office. It takes the files as unsafe: it opens no link to outside the file, and it has limits for sizes and counts.

## Import songs from ProPresenter

"Import" in the library dialog takes song files (`.pro`) of ProPresenter 7 or later, or a folder with them. A folder of files becomes a library folder with its name, so each music group keeps its own songs, and a song that two groups have becomes one song with a version for each: see "Versions of a song". Song files can also be dropped on the library or on a place in the service list.

The dialog lists the songs and shows the slides of the selected one before anything is in the library. It names the fonts that this PC does not have, and installs those that the library has a copy of. It lists what is different, with the numbers of the slides. An import only adds: a song that the folder has already stays as it is. A song that another group has already becomes a new version of it, when the words agree; the check box "…become versions of one song" turns this off. All of it is one undo step.

- Words, line breaks, groups with their colors, arrangements, fonts, sizes, colors, places, shadows, notes, disabled slides, keys and CCLI details come along. The order of the slides is an arrangement too, as Master is in ProPresenter.
- Videos, pictures, sounds, macros, other actions, transitions and timelines are left out, and the list names them.
- `cpres import <folder>` does the same. A folder can also have themes: each is a folder with a file `Theme` in it. A song with the same look as one of these themes uses it.
- The reader is `Data/ProPresenterReader*.cs`. It needs no ProPresenter, and it takes the files as unsafe.

## Import services from ProPresenter

The arrow beside "New service" has "Import from ProPresenter", for a playlist file (`.proplaylist`). Each playlist becomes a service with the date that its name has. The dialog shows each line before it comes in, and a check mark leaves it out. A second import of the same file adds nothing, and undo is one step.

- Headers, their colors and the order come along. A song that the library has stays as it is, and the service links to it with its version and arrangement. Other presentations go to a folder with their name.
- A media cue becomes a cue in the folder "Service cues", with its actions: media, looks, clears, timers, messages, props, macros, audio inputs and the start of a recording or a stream. Services share a cue when its actions are the same. Each media file is copied once.
- An action finds a look, a macro or a message by its name. The dialog lists the names that the library does not have, and the cues that start or stop something outside of the app.
- A message can take the look of a theme slide, so a countdown has its place and font.

## Versions of a song

Music groups often play one song in different ways. Such a song is one song with a version for each group. Each version has its own slides, groups, arrangements, theme and notes, and an edit of one does not change the others. The title and the song details are the same for all of them.

- **The folder is the music group.** A version stays in the folder of its group. The library has one row for the song, with its folders as tags. Click a tag, or choose the version in the details, to see it, add it or edit it. In a folder, the song opens and is added in the version of that folder.
- **In a service:** the header over the slides has a menu with the versions. Another version takes the place of this one and keeps the arrangement when it has one with that name. A slide that is on the screens stays until the next one.
- **Music group of a service:** choose it in "New service", or in the menu of a service. The songs of the service change to the versions of this group, and the songs that you add come in them. Without a group, a song comes in the version that a service used last. "Add" says which one it is.
- **Make versions:** the menu of a song in the library has "New version for", "Join with another song…", "Name of this version…" and "Split off this version". Each is one undo step and changes no slide. "Join" says how much of the words is the same. Two songs with one title can be different songs, so the app joins songs by itself only in an import, and only when at least 60% of the words agree.

## Find a song

The search in the title bar, in "Add" and in the library dialog finds a presentation by its title, a part of a line, the folder, the author or the CCLI number. Parts of words are enough, and letter case, accents and punctuation do not count: "crown choir" finds that song of the folder "Choir". A hit in the words shows the line. Enter adds the first result to the service. In "Add", Space then opens the search again for the next song, and Ctrl+K goes to the title bar from anywhere.

"Song details…" in the menu of a song has the author, the year, the publisher and the CCLI number.

## Move content to another PC

A package is one `.cppackage` file with services, songs, themes or other content, and with all that they use: themes, styles, media files, fonts, macros and so on. "Export…" is in the menu of a service, of its items, and of the items in the library and the bins. Settings › Library exports many items at once. The dialog says what comes along, what stays on this PC, and which files are missing.

Settings › Library › Import… and the library dialog open a package. Nothing changes before the "Import" button. The page shows:

- what is new, with a check mark for each item;
- what is here but not the same, with both dates. For the same item, the newer version wins, unless the one here is on the screens now. For another item with the same name, you can keep one or both;
- which fonts, files and other things this PC does not have, and which macros start by themselves.

Items that are the same are not imported again. An import is one undo step. A background, a picture or a theme that gets another name keeps its links, because the import changes the names in the content too.

Screens, looks, layers, cameras, microphones, recordings, streams and settings describe one PC, so they do not go in a package. A package without the media files is small, and the other PC then uses its own copy of a file when it has one.

"Export…" has a check box for each font that the content uses. Clear it for a font that you may not give to another PC, such as one that you paid for; the app remembers it for the next package. The import keeps the fonts in the library and offers to install them. See "Fonts".

## Workspaces

A workspace is a library with a name. Two workspaces share no content, so samples and trials never mix with the real services. Settings › Library shows which one is open and renames it. It also opens another one, makes a new one, and adds a folder that is already there, such as one from another PC. The title of the window, in the taskbar and in Alt+Tab, has the name too.

- **A switch** saves everything and opens the other workspace in the same window, as a new start does. An undo, a search, an open tab or a copied slide never brings content over. The app reads the other workspace first, so when that one does not open, this one stays as it is. To move something on purpose, export a package and import it in the other workspace.
- When something is on the screens, records or streams, the app asks before it switches.
- **Samples** go in a workspace only when you ask for them: "Add samples to try the app with" in "New workspace…". Such a workspace is marked "Demo" in the list. Without that, a new workspace is empty. The shader backgrounds of the app, such as Aurora and Waves, are samples too.
- The app opens the workspace that was open last. When its folder is gone, the app stays empty, saves nothing, and says so. Settings › Library then finds the folder in its new place, or opens another workspace.
- **What belongs to the PC:** the displays of the screens, the audio devices, the MIDI devices, the remote control and the look of the app are the same in each workspace. All other settings belong to the workspace. Windows keeps the stream key.
- "Remove from the list" never deletes a folder. To delete a workspace, remove it from the list and then delete its folder.

The first workspace is "Main". It is the folder `%LOCALAPPDATA%\ChurchPresenter Library`, where the only library was before there were workspaces. The others are in `%LOCALAPPDATA%\ChurchPresenter Workspaces`, with the list (`workspaces.json`) and the settings of the PC (`computer.json`).

A copy of the app that is not the installed one, such as a test build, has its own list and its own workspaces in `%LOCALAPPDATA%\ChurchPresenter Test Workspaces`, so it does not open the real ones. The environment variable `CHURCHPRESENTER_HOME` names another folder for the list.

## The library

The library of a workspace is one folder:

| Item | Holds |
| --- | --- |
| `library.db` | A SQLite database (EF Core): each content item, the links between items, folders, media cues and settings. |
| `Media` | The media files. The folders and file names follow the bins: a rename or a move in the app renames or moves the file. |
| `Fonts` | Copies of the fonts that the content uses, one file for each weight and style. See "Fonts". |
| `Trash` | Files of deleted media. They go for good after 30 days, with the deleted items in the database. |
| `Backups` | Copies of the database, one for each day that the app runs, and one with Settings > Library > Back up now. They have no media files and no fonts. Settings > Library can restore one of them, or a backup file from another place. |
| `Incoming`, `Cache` | Files during an import, and the pictures of videos. The app makes them again. |

- An import copies the file into the library. The app never moves or deletes a file that it did not put there.
- **Second backup folder** in Settings > Library puts a copy of each backup on another disk, a USB drive or a network folder, in a subfolder with the name of the PC. It keeps the last 10. When a copy fails, "Needs attention" says so.
- When media files are missing, "Find in a folder…" looks through a folder and brings back each file with the same content, also when it has another name there. A file that has only the name of a missing one can be another version, so the app shows it and asks.
- Content refers to other content by id, so a rename reaches every use. The app asks before it deletes something that other content uses.
- Slide groups and labels are content too. A new name or color reaches every slide that uses the item. After a delete, the slides keep the name; a group's slides keep their color too.
- Only one window opens for a library. A second start brings the open window to the front.
- `--workspace <name>` opens a workspace by its name. `--data <folder>`, or the environment variable `CHURCHPRESENTER_DATA`, opens a library that is in no list. Use `--data` for each test, so a test never touches a real library.
- To change the schema, change `Storage/LibraryContext.cs`, then run `dotnet tool restore` and `dotnet ef migrations add <Name>` in the app folder.

## Fonts

Content names a font by its family. The library keeps a copy of the files of each font that its content uses, so a package, or a copy of the library folder, can bring the fonts to another PC. The copy is made some seconds after the library opens or the content changes. Settings > Library > Fonts lists each font and where it is.

- **What gets a copy:** a font whose file says that it may be copied without limits (`fsType` 0 in the font), with all its weights and styles. A font that comes with Windows never gets one, and neither does a font that another program manages. The app then keeps the name only, and says why. The mark in the file is not the whole licence, so the user decides what goes in a package.
- **A font that this PC does not have** shows as Segoe UI. An alert in the title bar, Settings, the imports and the text panel of the editor say so. "Install…" is there when the library has a copy. Without one, install the font yourself or choose another one.
- **Install** is for your Windows account only, so it needs no administrator. Other programs can use the font too. The app never installs a font without a question, and it never replaces or removes a font. `cpres` cannot install one.
- **Restart:** the app shows a new font only after its next start. It offers that when nothing is live, recorded or streamed. Until then the screens look as before.
- When nothing uses a font for 30 days, its copy goes at the next start. An item in "Recently deleted" still counts as a use.
- **Known limit:** a PC that has only some weights of a family counts as a PC that has the font. Nothing is missing for the app, but the other weights are drawn from those that are there, and the library copies only these.

## Agents

`cpres.exe` sends commands to the app over a named pipe that only the same Windows user can open. When the app is closed, it starts the app with no window (`--background`), and that app ends itself after 5 minutes without a command. The same checks and the same undo apply as in the app. `cpres help` lists the commands.

```powershell
cpres kinds                                # what there is: presentation, playlist, theme, macro, setting ...
cpres describe theme                       # the format of a kind, with its rules
cpres get theme Worship --out worship.json # a working copy; the library stays the only original
cpres apply worship.json --dry-run         # check it and see what changes
cpres apply worship.json                   # one undo step, also for many items
cpres render theme Worship --out worship.png
cpres render screen "Main projectors" --out now.png   # drawn as the outputs draw it
cpres set presentation Doxology "Slides[0].Text=Amen"
cpres set group Chorus Color=#A08445       # reaches every slide of the group
cpres describe shader                      # the language of backgrounds, filters, shapes and transitions
cpres list effect                          # the backgrounds, filters, shape materials and transitions that the app has
cpres render effect Transition/Mosaic --out mosaic.png
cpres set media "Clouds loop" 'Filters=[{"Name":"VHS tape"}]'
cpres set setting shortcuts ClearAll=F9    # refused when another command has the key
cpres set-text "Blessed Assurance" words.txt --headings   # a new song from pasted lyrics
cpres export presentation Doxology --out doxology.cppackage   # with its theme, media and macros
cpres import doxology.cppackage --dry-run  # what it brings to this library
cpres import talk.pptx --dry-run           # what is not the same as in PowerPoint
cpres import "D:\Songs" --dry-run          # songs of ProPresenter: what each folder would bring
cpres versions                             # songs with versions, and pairs that may be one song
cpres versions join --all Choir Band --dry-run   # what would become one song in these two folders
cpres list presentation --find "crown choir"
cpres undo
cpres workspaces                           # the names, and which one the app opened last
cpres apply worship.json --workspace Demo  # with several workspaces, a change must say which one
```

- Each command uses the workspace that the app opened last, and writes its name to stderr. When there are several workspaces, a command that changes something does nothing without `--workspace` or `--data`.

- `apply` refuses a copy that is older than the item in the app (exit code 3). Get the item again.
- Exit codes: 0 done, 1 failed, 2 wrong use, 3 conflict, 4 not allowed, 5 no answer from the app.
- Settings > Agents has two switches. Agents can edit content from the start. To change what the screens show, they need "Control the live output", which is off.
- To let agents work with a new kind of content, add it to `Commands/Kinds.cs`. To give a command a key, add it to `Data/Shortcuts.cs`.

### Slide sizes

The slides of a presentation are 16:9 (1920×1080) at first. "Slide size", in the menu of the presentation on the Show page and in its settings on the Edit page, has 4:3, 16:10, square, portrait, two screens wide, and a size of your own from 240 to 7680.

- A new size moves and scales the objects of each slide, so nothing is out of the picture and no form is out of shape. It is one undo step.
- Themes stay 16:9. A slide of another size gets the objects of its theme in its own size.
- On a screen of another shape, the slide is as large as the screen allows, and the color of its background fills the rest.
- `cpres resize 1080x1920 "Phone screens"` does the same.

### Builds

An object of a slide can come in after the slide, and it can go out before the slide does. Select it on the Edit page and add a "Build in" or a "Build out".

- A build waits for a click, or it starts with or after the build before it. It can wait some seconds more, and it has a transition.
- Words can come line by line, with one click for each line.
- "Builds" on the Slide tab has all builds of the slide in order. Drag them to another place. Play, under the canvas, shows them one after the other.
- On the Show page, the next arrow runs the next build, and then it goes to the next slide. The previous arrow takes the last build back. A slide that you go back to shows all of its builds. The card says how many builds ran, such as "1 of 3", and so does the remote control.
- On a slide that goes on by itself, the clicks share the seconds of the slide.
- When you edit a live slide, its new builds do not take anything off the screens.

## Themes

A theme has several theme slides, such as one for verses, one for scripture and one for titles.

- "Use for" in the theme editor says which slide groups and which kinds of presentation a theme slide is for. "Verse" is also for "Verse 2".
- A presentation, or a layer set for one screen, can use the whole theme. Each slide then takes the theme slide that is for its group, then the one for its kind, then the one for all other slides. A slide that goes to another group takes the look of that group.
- It can also use one theme slide for all slides, and a slide can have a theme slide of its own.
- One theme can be for new presentations, in Settings or in the menu of the theme on the Edit page. New songs, scripture and other presentations then start with it, and each slide gets the theme slide that is for it. Presentations that are there already do not change.


A screen is what an audience or the stage sees. Its outputs are the displays and windows that show it. Settings > Screens has a map of the displays.

- A picture never moves to another display by itself. When a display goes away, its output waits, and the title bar tells the operator on every page.
- Each output draws on its own thread, at the refresh rate of its display and at about 60 pictures a second at most. A busy app window does not stop the outputs.
- An output can show the fill or the key for a video mixer, and can be up to 500 ms late. Use two outputs of one screen for fill and key.
- A layer set can give each layer a mask, and can show the slides as a lower third. A layer has a place, a size and a blend mode in the Layers panel.
- A camera or a capture card is a video input (Settings > Video inputs). It is in the media bin, and it is on only while something shows it. Show it there once before a service, because Windows can ask for permission.
- The displays of a screen can make one large picture, in up to 4 rows. Settings > Screens starts with the rows that the displays have in Windows. Two projectors that cover the same place fade into each other.
- A display shows one screen at a time. On the display of the app window, the output stays below that window.
- The name and the look of a screen are part of the show. The outputs, corners, color and large picture belong to the computer.
- An agent reads and changes all of it with `cpres get setting screens` and `cpres set setting screens`. A screen that is on also needs "Control the live output".

## Looks

A look says what each audience screen shows, and the title bar switches all of them at once. Settings › Looks shows each screen as a picture of what the look puts on it. Select one or more screens, then choose their layers, masks and the look of the words. A layer that is empty has a sample in these pictures.

Each screen of a look has a layer set. Two looks, or two screens, can have the same one, and the page then says where else a change shows. "Change only what is selected" gives the selected screens a copy.

A slide, a theme slide and a prop can look different for each layer set. In the editor, choose the layer set under the canvas. An edit is then only for the screens that have it, and a dot marks what is not the same as on all screens. The words stay the same everywhere. A slide with its own layout for a layer set does not take the theme and the lower third of that set. "Compare" shows all screens side by side.

## What needs attention

The app looks for problems that a person often sees too late: a media file, a display, a camera, an audio device or a MIDI device that is gone, a stream without its key, a remote control that cannot start, a macro with a step that cannot run, a key with two uses, and a library that is not saved or backed up. Settings lists them first, and a click opens the place to put each one right, for a macro at the step itself. While there is a problem, the Settings icon has a badge. `cpres status` lists them under `problems`. The rules are in `Data/SetupChecks.cs`.

The search in the title bar also finds settings, by their name and by other words, such as "backup" or "microphone".

## Macros

Settings > Macros has the steps, the triggers and the variables of each macro. "Add step" opens a list of all steps with a search.

- **Steps**: select steps with Ctrl or Shift. The menu of a step turns it off, gives it a note, and copies, duplicates, moves or removes it. An If or a Repeat takes its whole block along, but when you remove it, the steps inside stay. Ctrl+Z takes each edit back.
- **Take a slide** takes the first slide of an item, a slide by its number, group or label, or the next or the previous slide. "The live item" is the item of the last slide that was taken, so one macro can serve every song. When a group or a label comes more than once, the step takes the next one.
- **Wait until** waits until a condition is true, with a longest time if you want one. Then the macro goes on or stops. The button next to the condition has ready conditions for layers, timers, items, looks, macros and variables.
- **Run a macro** can wait for the end of the other macro. **Stop a macro** stops one macro or all others. A slide and a cue can do that too.
- **If it runs already** says what a second start does: start again, nothing, or run both.
- **Triggers** start a macro at a time of day, when a timer or media ends, when an item, a group or a look goes live, when a variable changes, when a MIDI signal comes, or when a service opens. A look or a variable that a macro changes also starts the macros that watch it, but only after the steps of that macro. After 10 macros that start each other, the app stops the chain.

## MIDI

Settings > MIDI lists the MIDI devices that are connected. The app uses none of them until you turn one on. The devices are for this computer only; the controls are in the library.

- **Controls**: "Add control" waits for a press on the device, and then you choose what the signal does: the next or the previous slide, a clear, the screens, or a macro. A knob or a fader can also set the opacity of a layer or the volume. You can also set the signal by hand. A signal is for every channel, and for every device, unless it names one.
- The page shows the last message and what it did, so you can test a device before a service. While the dialog is open, the devices do nothing to the show.
- A signal that starts a macro is a trigger of that macro, so you can also set it in Settings > Macros. In a script, `midi()` is how hard the key was hit.
- **Send MIDI** is a step of a macro and an action of a slide or a cue: a note, a control change, a program change, or any other message as bytes. It goes to one device or to all that are on. "Send now" tests it. A dry run sends nothing.
- A knob, a fader or a pedal counts as a press when it goes past the middle. A message that comes back within a quarter of a second after the app sent it does nothing, so two devices cannot start each other without an end.

## Remote control

Settings > Remote control lets a phone, a controller such as a Stream Deck, or a program work with the app over the network. It is off until you turn it on, and at first only programs of this computer can reach it. It runs only while the app window is open.

- **Phone or tablet:** choose "Connect a device", open the address in the browser of the phone, and choose "Connect" there. Both show the same number, and you allow it. The page then shows the live and the next words, with Previous and Next, all slides of the service, the macros, and a button to clear each layer.
- **Controller or program:** "Connect a device" makes a key, which shows one time. The program sends it in the header `Authorization: Bearer <key>`.
- Each device has a name and a role: look only, control the show, or control the show and edit. "Look only" can also read the library. You can change the role, or remove the device, at any time. The library keeps only a hash of each key, and the devices are for this computer only.
- The connection is not encrypted, so use a network that guests cannot join. Only addresses of a local network get an answer. For other devices, the Windows firewall must allow the app in private networks.

The addresses are the commands, and the answers are JSON:

```powershell
$app = "http://127.0.0.1:5480/api"; $key = @{ Authorization = "Bearer $env:CP_KEY" }
Invoke-RestMethod "$app/now" -Headers $key                      # the live and the next slide, the layers, the macros
Invoke-RestMethod "$app/service" -Headers $key                  # all slides of the service
Invoke-RestMethod "$app/next" -Method Post -Headers $key        # also back, take/12, macro/Walk-in, clear and clear/media
Invoke-RestMethod "$app/live" -Method Post -Headers $key -Body 'goto("Doxology", 1)'
Invoke-RestMethod "$app/list/theme" -Headers $key               # the commands of cpres: arguments in the path, options after ?
```

GET reads and POST changes. `now?after=<change>` answers when something changed. `import`, `export`, `performance`, `show` and `stop` work only with `cpres` on the computer.

## Groups, stacks and sides in the editor

Ctrl+G puts the selected objects in a group, and Ctrl+Shift+G takes it apart. A click picks the group. A double click goes into it, Ctrl+click picks one object in it, and Escape goes back out. A group can be in another group. In the object list, the objects of a group are under it, and a drag moves an object into or out of it.

- **One picture:** the opacity, the filters and the blend of a group work on all of it as one picture. Its rule for when it shows is for all of its objects.
- **Stack:** in the section "Layout", a group can be a row or a column with one gap. Its objects then keep their distance when one of them gets another size. A drag past another object changes the order. An object that does not show leaves no hole.
- **Sides:** on a screen that is wider or higher than 16:9, an object can stay near one side, or reach from side to side. Choose this in "On a wide screen" and "On a high screen". A line on the canvas shows the side. An object in a group has a side of its own only when the group reaches from side to side.
- A stack and a side can be different for each layer set. The group itself is the same on all screens.

## Styles, rulers and problems in the editor

- **Saved styles:** the palette button in the title of a panel section saves its letters or its fills under a name. A change of the style reaches each object that uses it, in all presentations, themes, props and layouts. A value that you change on one object is its own, and the style leaves it alone. The words of a slide layout for one layer set can have another style.
- **Numbers that move:** the link button of a number of a shader or a filter lets it change by itself: with the time, in a loop, with the sound, with a timer, or one time as the slide goes live. "Play" under the canvas shows that moment.
- **Rulers and guides:** Shift+R shows them. Drag a guide out of a ruler, and drag it back to remove it. Objects snap to it, and Ctrl places them freely. A guide that you make while one layer set shows is only for that set.
- **Problems:** a warning under the canvas counts words that do not fit, that are out of the safe area or that are hard to read, and objects that are out of the picture. It checks the layouts of all layer sets. A click on a line goes to the object. The contrast is measured only on the screens that show now.

## Words in the editor

Double-click words on the canvas, or press Enter, to write in their place. Escape, Ctrl+Enter or a click outside the box ends it.

- The bar over the box changes only the selected words, or the word at the cursor: bold, italic, underline, strikethrough, size and color. The property panel changes all words of the object.
- The look of some words goes with them when a slide is split or joined, and it is the same on every screen.
- "Type details" shows what the font can do, such as figures of one width for a timer. A list shows a bullet or a number in front of each line that is not empty.
- The words of a theme slide are a sample, because the slides bring their own. So they do not change there.

## Sound

Main is the sound of the room. In Settings > Audio, "Add output" adds another device, such as speakers in the lobby or a click for the band. Each source and each audio input then has a choice of the outputs that it plays on.

- Each output has its own volume, mute, delay and channel routing. A video keeps its sound in time on all of them.
- While its device is gone, Main plays on the Windows default. Every other output is silent then, so its sound never comes into the room.
- **Listen on Preview:** right-click a song, a video or an audio input to hear it in your headphones before the room does. It plays nowhere until you choose a device for Preview.
- **Sound on the Show page:** meters inside the preview, at its right edge, also in its own window, show how loud Main is, with one for each channel that Main sends to its device. They are always there, and empty in silence. An output never has them. The routing of Main in Settings > Audio decides which channels these are. To mute the audio inputs that are on, or to open them, hold the Audio clear button. The preview says it while they are muted.
- A recording or a stream has what Main plays, and not the sound of the other outputs, of Preview or of other programs.

## Recording and streaming

A preset in Settings > Recording and streaming sends one screen to a file or to an RTMP server. The screen needs no display. Several presets can run at the same time.

- "Record" in the title bar starts and stops them. The second click of a double click does nothing, so it does not stop a recording that just started. A macro, a slide or a cue can do the same with the step "Record or stream".
- Use H.264 when the file must stay good after a power cut. An HEVC file is good only after a normal stop.
- Windows keeps the stream key. It is not in the library, in its backups, or in what an agent can read.
- A stream starts at once, without a question, and people can see it. The title bar shows "Live" and the time. When the server does not answer, it also shows an alert, and the app keeps trying.

## Shaders and transitions

A shader is content of the library, as a presentation is. It is a background, a filter, a shape material or a transition. `docs/roadmap.md`, section 4, has the design.

- A background is a stack of layers: shader code, words, media, shapes and filters. A words layer can follow the live slide.
- A filter changes an object on a slide, a media item, or all that is below a filter layer. "Filters…" in the menu of a media item opens them.
- A preset is a list of filters with their values under one name. Use it as any other filter. A change to the preset reaches all its places.
- A shape has a form, such as a box, a star or a heart, and a color or a material. Glass bends and blurs what is behind it, also the live video of a lower layer.
- Words, boxes, shapes and borders have fills that lie over each other: a color, a gradient, a picture or a video, a shader, or glass for boxes and shapes. Words with a fill that cannot draw show in their own color. `Data/Fills.cs` has the rules.
- The bar of the Show page sets the transition of all slides and of all media. In a service, the media of a slide and the media cards take the one of the slides. The one of the media is for media from the bin and from macros. The menu of a slide, a presentation or a media item gives it its own.
- To add an effect to the app, add it to a file in `Assets/Shaders`. The gallery, the agents and the tests find it there.
- `Assets/Shaders/THIRD-PARTY-NOTICES.md` has the licenses of the projects that the effects follow.

## Build and run

```powershell
cd apps/windows/ChurchPresenter
dotnet build -c Release -p:Platform=x64
dotnet publish -c Release -p:Platform=x64 -o <output folder>
```

The publish output is portable: no MSIX, and it carries .NET and the Windows App SDK. Start `ChurchPresenter.exe` in the output folder. Each error that nothing handles goes to `crash.log` next to the exe, and the app goes on after one. A crash in the code of Windows or a driver gets there at the next start, from the report that Windows made.

Warnings are errors. Fix a warning; do not suppress it.

Run the tests. They use the real database and real files in the temp folder:

```powershell
cd apps/windows/ChurchPresenter.Tests
dotnet run
```

## Layout

| Folder | Holds |
| --- | --- |
| `apps/windows/ChurchPresenter/Data` | Live state, the macro engine, and the content that the library stores. `AppLibrary` loads and saves it. |
| `apps/windows/ChurchPresenter/Commands` | The commands of agents: one class or one entry for each kind of content, the pipe that `cpres.exe` uses, and the web server of the remote control. |
| `apps/windows/ChurchPresenter/Storage` | The database, its migrations, backups, and the media folder. It knows nothing of the interface. |
| `apps/windows/ChurchPresenter/Controls` | Panels and controls that pages share. |
| `apps/windows/ChurchPresenter/Pages` | One page for each navigation item. |
| `apps/windows/ChurchPresenter/Styles` | Shared styles (toggle buttons, button groups). |
| `apps/windows/ChurchPresenter/Assets` | The code of the built-in shaders, the page for phones, the media of a new library, and the stills of the demo content. |
| `apps/windows/ChurchPresenter.Cli` | `cpres.exe`. It has no code for content; it sends the command and shows the answer. |
| `apps/windows/ChurchPresenter.Tests` | Tests of the library, the commands and the outputs. |
| `docs` | The missing ProPresenter features, and the roadmap for the GPU output and the other large systems. |

## Out of scope

No SongSelect, CCLI reporting, Planning Center, MultiTracks, ProContent, Resi, Syphon, licensing, seats or activation.
