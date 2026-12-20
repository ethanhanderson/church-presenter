# ChurchPresenter (fresh-start branch)

A native Windows church presentation app (WinUI 3 / .NET 10).

This branch is a new attempt at the same app as `master`. It starts from a portable WinUI prototype that runs on dummy data. The `master` branch keeps the first attempt, with its layered projects, schemas, tests and scripts.

## Goal

Sunday operators need a desktop app that can take slides and media live, route audience and stage screens, and run the service from one Windows machine. Behavior follows ProPresenter: libraries own presentations, playlists reference them, a click takes a slide live, and output is a stack of independent layers.

## What the app has now

- **Show** — the service plan, slide cards, take live, the media bin, transitions and clear groups.
- **Show controls** — Audio, Layers, Macros, Messages and Timers panels. The Macros panel runs macros and edits their name, look, collections and "run when the show opens".
- **Edit** — the slide canvas and its panels. Other canvas pages reuse this page's design.
- **Library** (a dialog, not a page) — one shared browser of every content type (songs, scripture, presentations, media, audio, themes, props, stage layouts), by folder and by service. The Show page opens it from "+" and the service picker; the Edit page opens it from the new-tab chooser.
- **Settings** — theme, content, clear groups, macros (steps, triggers, variables, collections), screens, layer sets, stage layouts, and audio devices, outputs and routing.

All data is dummy data: public-domain hymns, KJV scripture and drawn media stills. The app plays no sound and saves nothing between launches.

## Build and run

```powershell
cd apps/windows/ChurchPresenter
dotnet build -c Release -p:Platform=x64
dotnet publish -c Release -p:Platform=x64 -o <output folder>
```

The publish output is portable: no MSIX, and it carries .NET and the Windows App SDK. Start `ChurchPresenter.exe` in the output folder. An unhandled exception writes `crash.log` next to the exe.

Warnings are errors. Fix a warning; do not suppress it.

## Layout

| Folder | Holds |
| --- | --- |
| `apps/windows/ChurchPresenter/Data` | Live state, the macro engine and the dummy data. |
| `apps/windows/ChurchPresenter/Controls` | Panels and controls that pages share. |
| `apps/windows/ChurchPresenter/Pages` | One page for each navigation item. |
| `apps/windows/ChurchPresenter/Styles` | Shared styles (toggle buttons, button groups). |
| `apps/windows/ChurchPresenter/Assets` | Media stills and compiled shaders. |

## Out of scope

No SongSelect, CCLI reporting, Planning Center, MultiTracks, ProContent, Resi, Syphon, licensing, seats or activation.
