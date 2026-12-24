# Roadmap for the systems that are not real yet

This file says how the next large systems fit into the app: a GPU output pipeline, flexible layers, custom shaders, the ProPresenter features that are missing, MCP and cloud sync. It describes a plan. Section 1, the screens, is built. The first stage of section 2, the GPU output, and step A of section 5 are built too. The rest is not.

`propresenter-gap-catalog.md` has the full list of missing features and their design. This file has their order and their place in the code.

## What is in place

| Part | Where | Why the next systems can use it |
| --- | --- | --- |
| Content by id, with links | `Data/ContentLinks.cs`, `Storage` | A new kind of content is one model class and one value of `ContentKind`. Saving, renames and Recently deleted then work. |
| Commands | `Commands` | A new kind of content is one line in `Kinds.All`. Then `cpres` can list, read, change, check and undo it. |
| `OutputSnapshot` | `Data/Output.cs` | One record says what every screen shows at one moment. The preview, a macro's dry run, the history and `cpres render` draw from it. |
| The layer stack | `LiveState.Layers`, `ArrangeLayers` | The operator and agents add, order and remove layers. A layer set and a clear group use the layer's key. |

Three rules keep this true:

1. Content lives only in the library. Files that agents edit are copies.
2. A new feature gets its content kind, its command and its page in one change. A feature that only a page can use is not finished.
3. Only `LiveState` changes what is live. A renderer reads a snapshot and never decides anything.

## 1. Real screens

Built. The compositor of section 2 draws the windows.

| Part | Where | What it does |
| --- | --- | --- |
| Model | `Data/Screens.cs` | A screen has a group, a look and a list of outputs. An output is a display or a rehearsal window. |
| Picture | `Data/OutputPicture.cs` | How displays share the picture (the same picture, or one wide picture with an overlap), the corners and the color. |
| Displays | `Data/Displays.cs` | An output remembers the device path of its display and its shape, and not its number. |
| Windows | `Controls/Rendering/OutputWindows.cs` | One borderless window for each output. It never takes the focus and never moves to another display by itself. While the screen is off, the window is hidden and black, and its device stays ready. |
| Test patterns | `Controls/Rendering/TestPattern.cs` | Six patterns that cover the outputs. They are never saved. |

The setting `screens` has all of it for agents. A change to a screen that is on needs the live permission.

Left for the compositor: alpha key, video delay, bit depth and HDR, NDI, performance numbers, and one display that shows several screens.

## 2. The GPU output pipeline

The first stage is built: the output windows draw through the compositor and play video. The previews in the app still make XAML elements with `OutputView`.

```
LiveState → OutputSnapshot → FramePlan (one for each screen) → compositor → outputs
             UI thread        plain values, UI thread      a thread for each output    display and window now; NDI, record and preview later
```

| Part | Where (`Controls/Rendering`) | What it does |
| --- | --- | --- |
| Plan | `FramePlan.cs`, `PlanBuilder.cs` | Plain values for one picture: ordered layers with source, place, opacity and transition. The UI thread makes it from the snapshot. |
| Drawing | `PlanPainter.cs` | Draws a plan with Win2D on Direct3D 11. Text and shapes stay in textures until the slide changes. |
| Output | `OutputRenderer.cs`, `WaitableSwapChain.cs` | One thread, one graphics device and one swap chain for each output. After an error it makes them again from the last plan. |
| Video | `VideoDeck.cs` | One `MediaPlayer` for each layer, in frame server mode. Each output gets a copy of each frame. |

Decisions, with the reason from measurements on three displays (240, 60 and 60.26 Hz):

- **Each output draws at the rate of its own display.** One clock for all displays repeats or drops pictures on every display with another rate. A display that is faster than 60 Hz shows each picture for 2, 3 or 4 refreshes.
- **One device for each output.** Win2D lets one thread at a time into a device, so on a shared device one slow display makes all of them slow.
- **The displays of one wide picture share the plan and the clock** (`FrameClock`), so a fade starts at the same time on all of them.
- **`CopyFrameToVideoSurface` must hold the lock of the device.** Without it the player and the output use the device at the same time, and the graphics driver fails. That can hang the whole computer. The same is true for each encoder that will read textures, for a recording or for NDI.
- **`OutputSnapshot` stays on the UI thread.** `Follow` changes its dictionaries after a rename, and `Carried` is a slide that a person can edit. Give only the plan to another thread, and never put a GPU object into a plan.

**Speed.** Measured on the development computer at 4K and 60 Hz, from the action to the changed pixels on the display. ProPresenter 22.2 is the baseline, and it opened a larger library than the app, which had the samples.

| Action | ChurchPresenter | ProPresenter |
| --- | --- | --- |
| Start until the service shows | 0.9 s | 13.8 s |
| Click on a slide | 24 to 50 ms | 110 to 230 ms |
| Audience screens on | 17 to 31 ms | 22 to 46 ms |
| Audience screens off | 12 to 25 ms | 24 to 44 ms |

What keeps the start short: the app is compiled ahead (`PublishReadyToRunComposite`), another thread reads the library while the UI thread makes the window, and the page comes before the title bar. Do not read the library in the constructor of a page or the window.

Next stages:

- **Blend and mask** of a layer, with Direct2D effects.
- **The previews** become small copies of the screen's picture. Win2D warns against more than one or two swap chains on a page, so a page with many cards uses image sources.

**How to change over.** `cpres render` draws with XAML, and `cpres render --output` draws with the compositor, so the two pictures can be compared. The output windows have moved. Next come the previews, then `OffscreenHost`. Remove the XAML drawing when no caller is left. Until then, a new kind of layer or object needs both `OutputView` and `PlanBuilder`.

## 3. Flexible layers

The stack stays data: an ordered list in the setting `layers`. ProPresenter has a fixed set, and the operator's own layers are a strength of this app.

- New properties go on the layer, each with a default: place and size, mask, blend mode, transition. An old library then opens without a change.
- New kinds of layer are new sources for the compositor: a camera or capture input, an NDI input, a second slide layer.
- A layer that the operator adds can play in every layer set and clear group, as now. The renderer must not depend on a name. `OutputView` and `PlanBuilder` still do: a layer set with the name "Lower third" gets another slide layout. That choice becomes a property of the layer set.

## 4. Custom shaders

`cpres get shader` works now, but only to read. To make shaders content:

- Add the kind `shader`: HLSL text, a note, two colors and named number inputs with a range. The four built-in shaders become its first items.
- Compile when the item is saved, with `D3DCompile`. A shader that does not compile is refused with the line and the message, as a macro script is now. Store the text; the compiled form is a cache.
- Draw a new shader off-screen before it can go live. A shader that is too slow can make Windows reset the GPU, and that takes every screen away for a moment.

## 5. ProPresenter features, in order

| Step | Features (numbers of the gap catalog) | What it adds to the model and commands |
| --- | --- | --- |
| A | T1 groups and labels, T2 key mappings, E7 new from text | Built, with S1, the slide actions. Kinds `group` and `label`; the setting `shortcuts`; `cpres set-text --headings`. `Data/Shortcuts.cs` has every command that can have a key. The hot key of a slide is saved, but it does nothing yet. |
| B | T6 and T8 screens, windowed outputs, test patterns | Built (section 1), but for performance numbers and bit depth. |
| C | Video and audio playback, S2 continuous playlist, T10 media | Video plays on the outputs (section 2). The audio bin does not play yet. An item gets an end action. |
| D | T5 inputs, T7 alpha key, output target and video delay, E4 masks | A kind `input`, a kind `mask`; the rest are properties of an output. Edge blend, corners and color are built (section 1). All are steps in the compositor. |
| E | S5 and T9 record and stream, S6 timecode | One more output of the compositor. |
| F | S3 and S4 quick format and theme, E1, E2 presentation details, T3 Bibles, T4 network, C1 calendar, F1 and F3 export and import | Properties and kinds, with no new system. S4 needs only a page, because `cpres apply-theme` has the command. An export can use the document form that `cpres get` writes. |
| G | E3 builds, E5 chord charts, E6 guides, T11 MIDI, T12 language, F2 print | When the app needs them. |

F has no link with the other steps, so parts of it can go at any time.

## 6. MCP

MCP is one more way in to `AgentCommands`, with no code of its own for content. Add `cpres mcp`: a stdio server that makes a tool for each command, built with the official C# SDK (`ModelContextProtocol`). The permissions in Settings apply to it without a change.

Add a few tools and not one for each kind: `describe` already teaches the format of a kind.

## 7. Cloud sync

The library stays in the local folder, and sync sends changes. Do not put `library.db` in a synced folder: a copy that is taken during a write can be damaged, and two computers cannot merge a file.

In place now: ids that never collide, links by id, deleted items that stay for 30 days, one item in one row, a revision made from the content, and media files known by their hash.

Missing: a log of changes with a time and a device, a rule for two edits of one item, and a list of what belongs to one computer only. Audio devices and the agent permissions must not sync. Of a screen, the name, look and background color can sync; the outputs, corners, color and wide picture must not. The library keeps these two parts apart now (`ComputerScreens` in `Data/LibrarySettings.cs`).

## Order

1. Real screens with the drawing of today. Built.
2. Step A, beside it: it needs no new system. Built.
3. The compositor, with video playback. Built for the output windows. The previews come next.
4. Layer properties, custom shaders and step D on the compositor.
5. MCP and cloud sync at any time.

## Sources

- [Use the DXGI flip model](https://learn.microsoft.com/windows/win32/direct3ddxgi/for-best-performance--use-dxgi-flip-model)
- [Win2D without the built-in controls](https://learn.microsoft.com/windows/apps/develop/win2d/using-win2d-without-built-in-controls) and [lost devices](https://learn.microsoft.com/windows/apps/develop/win2d/handling-device-lost)
- [MediaPlayer in frame server mode](https://learn.microsoft.com/windows/apps/develop/media-playback/play-audio-and-video-with-mediaplayer#use-mediaplayer-in-frame-server-mode)
- [DisplayArea.FindAll](https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.windowing.displayarea.findall)
- [D3DCompile](https://learn.microsoft.com/windows/win32/api/d3dcompiler/nf-d3dcompiler-d3dcompile) and [effect shader linking](https://learn.microsoft.com/windows/win32/direct2d/effect-shader-linking)
- [MCP C# SDK](https://learn.microsoft.com/dotnet/ai/get-started-mcp)
