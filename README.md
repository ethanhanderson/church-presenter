# ChurchPresenter (fresh-start branch)

A native Windows church presentation app (WinUI 3 / .NET 10).

This branch is a new attempt at the same app as `master`. It starts from a portable WinUI prototype that runs on dummy data. The `master` branch keeps the first attempt, with its layered projects, schemas, tests and scripts.

## Goal

Sunday operators need a desktop app that can take slides and media live, route audience and stage screens, and run the service from one Windows machine. Behavior follows ProPresenter: libraries own presentations, playlists reference them, a click takes a slide live, and output is a stack of independent layers.

## What the app has now

- **Show** — the service plan, slide cards, take live, the media bin, transitions and clear groups.
- **Show controls** — Audio, Layers, Macros, Messages and Timers panels.
- **Edit** — the slide canvas and its panels. Other canvas pages reuse this page's design.
- **Library** — presentations, songs and media.
- **Screens** — audience and stage screens, looks and the stage layout.
- **Macros** — the macro editor with steps, triggers, variables and collections.
- **Settings** — theme, audio devices, outputs and routing.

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

## Known gaps

- In the macros panel, the selected macro loses its outline after a switch between Grid and List.
- The "When the show opens" macro trigger never fires, because macros are not saved and no built-in macro has the trigger.
- A collection made from a macro's Collections button stays as "New collection" if the name box closes without a name.
