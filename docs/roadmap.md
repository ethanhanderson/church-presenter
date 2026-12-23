# Roadmap for the systems that are not real yet

This file says how the next large systems fit into the app: real audience and stage screens, a GPU output pipeline, flexible layers, custom shaders, the ProPresenter features that are missing, MCP and cloud sync. It describes a plan. None of it is built, unless a section says so.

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

Today `Screen` is sample data: its name, device and size are fixed, and the picture is only in the app window.

- **Model.** A screen becomes content with an id: name, group, layer set or stage layout, size, and a list of outputs. An output is a display, a window for rehearsal, or NDI. One screen can have several outputs, for example two projectors with an edge blend.
- **Displays.** `DisplayArea.FindAll` lists them and `DisplayAreaWatcher` reports changes. An output remembers its display by a stable identity and not by its number. When a display goes away, the output waits, and the operator sees it at once. It must never move to the operator's display by itself.
- **Windows.** One borderless full-screen window for each display output. Microsoft recommends a flip-model swap chain in a borderless window; exclusive full screen is not necessary.
- **Setting `screens`.** It gets the new properties. The rule that a screen needs the live permission is there now (`Change.IsLiveAction`).
- **Command** `render screen` stays the same, so an agent can check a screen before and after this work.

Do this first with the drawing code of today (`OutputView` in the output window). Operators then have real screens early, and the GPU work changes only what is inside the window.

## 2. The GPU output pipeline

Today `OutputView` makes XAML elements for each layer. That is right for a preview. For real output it shares the UI thread, so a slow page can delay a frame.

```
LiveState → OutputSnapshot → FramePlan (one for each screen) → compositor → outputs
             frozen now       plain values, tested              GPU          display, window, NDI, record, preview
```

- **`FramePlan`** is new: an ordered list of layers with source, place, opacity, mask, blend and transition. It holds only values. `OutputView.Plan` has the first form of it (`Sig` and `Build`).
- **The compositor** draws a plan on one Direct3D 11 device, on its own thread. Use Win2D, which the app has already: `CanvasRenderTarget` for each layer, `CanvasSwapChain` for each output, and Direct2D effects for blends and masks.
- **Video.** `MediaPlayer` in frame server mode copies each frame to a GPU surface (`CopyFrameToVideoSurface`). It becomes one more layer source, and also gives the app its first real playback.
- **Text and shapes** are drawn once into a texture and kept until the slide changes.
- **The previews** become small copies of the screen's picture. Win2D warns against more than one or two swap chains on a page, so a page with many cards uses image sources.
- **Lost device.** A driver update can remove the device. The compositor must make everything again from the plan, so a plan never holds GPU objects.

Decide these before the first line of code:

- `OutputSnapshot` is not safe on another thread yet. `Follow` changes its dictionaries after a rename, and `Carried` is a slide that a person can edit. Make the plan on the UI thread and give only the plan to the compositor.
- Each output has its own refresh rate. Draw once for each screen and frame, not once for all.

**How to change over.** Build the compositor next to `OutputView`. Draw the same snapshots with both through `cpres render` and compare the pictures. Move the output windows first, then the previews, then `OffscreenHost`. Remove the XAML drawing when no caller is left.

## 3. Flexible layers

The stack stays data: an ordered list in the setting `layers`. ProPresenter has a fixed set, and the operator's own layers are a strength of this app.

- New properties go on the layer, each with a default: place and size, mask, blend mode, transition. An old library then opens without a change.
- New kinds of layer are new sources for the compositor: a camera or capture input, an NDI input, a second slide layer.
- A layer that the operator adds can play in every layer set and clear group, as now. The renderer must not depend on a name. `OutputView` still does: a layer set with the name "Lower third" gets another slide layout. That choice becomes a property of the layer set.

## 4. Custom shaders

`cpres get shader` works now, but only to read. To make shaders content:

- Add the kind `shader`: HLSL text, a note, two colors and named number inputs with a range. The four built-in shaders become its first items.
- Compile when the item is saved, with `D3DCompile`. A shader that does not compile is refused with the line and the message, as a macro script is now. Store the text; the compiled form is a cache.
- Draw a new shader off-screen before it can go live. A shader that is too slow can make Windows reset the GPU, and that takes every screen away for a moment.

## 5. ProPresenter features, in order

| Step | Features (numbers of the gap catalog) | What it adds to the model and commands |
| --- | --- | --- |
| A | S1 slide actions, T1 groups and labels, T2 key mappings, E7 new from text | Kinds `group` and `label`; the setting `shortcuts`. Slide actions are macro steps already. `cpres set-text` has the text rules that E7 needs. |
| B | T6 and T8 screens, windowed outputs, test patterns | Part of real screens (section 1). |
| C | Video and audio playback, S2 continuous playlist, T10 media | Playback comes with the compositor (section 2). An item gets an end action. |
| D | T5 inputs, T7 edge blend, corner pin, color, alpha key, E4 masks | A kind `input`, a kind `mask`; the rest are properties of an output. All are steps in the compositor. |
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

Missing: a log of changes with a time and a device, a rule for two edits of one item, and a list of what belongs to one computer only. Screens, displays, audio devices and the agent permissions must not sync. Settle that list when section 1 changes the screen model, because that is the moment when the two parts of a screen (its role and its device) can be separated.

## Order

1. Real screens with the drawing of today.
2. Step A, beside it: it needs no new system.
3. The compositor, with video playback.
4. Layer properties, custom shaders and step D on the compositor.
5. MCP at any time. Cloud sync after the screen model is settled.

## Sources

- [Use the DXGI flip model](https://learn.microsoft.com/windows/win32/direct3ddxgi/for-best-performance--use-dxgi-flip-model)
- [Win2D without the built-in controls](https://learn.microsoft.com/windows/apps/develop/win2d/using-win2d-without-built-in-controls) and [lost devices](https://learn.microsoft.com/windows/apps/develop/win2d/handling-device-lost)
- [MediaPlayer in frame server mode](https://learn.microsoft.com/windows/apps/develop/media-playback/play-audio-and-video-with-mediaplayer#use-mediaplayer-in-frame-server-mode)
- [DisplayArea.FindAll](https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.windowing.displayarea.findall)
- [D3DCompile](https://learn.microsoft.com/windows/win32/api/d3dcompiler/nf-d3dcompiler-d3dcompile) and [effect shader linking](https://learn.microsoft.com/windows/win32/direct2d/effect-shader-linking)
- [MCP C# SDK](https://learn.microsoft.com/dotnet/ai/get-started-mcp)
