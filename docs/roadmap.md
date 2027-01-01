# Roadmap for the systems that are not real yet

This file says how the large systems fit into the app: a GPU output pipeline, flexible layers, shaders and transitions, the ProPresenter features that are missing, MCP and cloud sync. It describes a plan. Section 1, the screens, is built. The output and the previews of section 2, the layers of section 3, the shaders and transitions of section 4, and the steps A, B, C and D of section 5 are built too, and so is step E without the timecode, with the limits that each section names. The rest is not.

`propresenter-gap-catalog.md` has the full list of missing features and their design. This file has their order and their place in the code.

## What is in place

| Part | Where | Why the next systems can use it |
| --- | --- | --- |
| Content by id, with links | `Data/ContentLinks.cs`, `Storage` | A new kind of content is one model class and one value of `ContentKind`. Saving, renames and Recently deleted then work. |
| Commands | `Commands` | A new kind of content is one line in `Kinds.All`. Then `cpres` can list, read, change, check and undo it. |
| `OutputSnapshot` | `Data/Output.cs` | One record says what every screen shows at one moment. The outputs, the preview, a macro's dry run, the history and `cpres render` draw from it. |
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
| Key and delay | `OutputKey`, `DelayMs` in `Data/Screens.cs` | Each output shows the picture, the fill or the key, and can be up to 500 ms late. |
| Displays | `Data/Displays.cs` | An output remembers the device path of its display and its shape, and not its number. |
| Windows | `Controls/Rendering/OutputWindows.cs` | One borderless window for each output. It never takes the focus and never moves to another display by itself. While the screen is off, the window is hidden and black, and its device stays ready. |
| Test patterns | `Controls/Rendering/TestPattern.cs` | Seven patterns that cover the outputs, one of them for the sync of picture and sound, with text and a logo. They are never saved. |

The setting `screens` has all of it for agents. A change to a screen that is on needs the live permission.

**An output has 8 or 10 bits for each color.** Win2D cannot draw on a 10-bit buffer, so the output draws with 16 bits and Direct3D copies the picture. Frames of a video stay at 8 bits.

**Alpha key on a normal display output: fill and key.** Two outputs of one screen go to two inputs of a video mixer. One output shows the fill: the picture on black, with colors that are already multiplied with the alpha (premultiplied), so the mixer must add it and not multiply again. The other one shows the key: white where the picture is, gray where it is half transparent. The background of the screen is not in the key. Nothing holds the two outputs together in time, so one of them can be one picture late; give the earlier one a delay, or let the mixer align its inputs. For a mixer with only a chroma key, set the background of the screen to green. A display output has no alpha channel, so one cable cannot carry both.

**Decision: no output target now.** An internal key (the card puts the picture over a video signal), an SDI output with fill and key on one card, and a genlock need a card such as a Blackmagic DeckLink or an AJA, and the SDK of its maker. The app has no such SDK and the development computer has no such card. An output is a display or a window, so there is nothing to choose, and the app has no empty setting for it. When a church has a card, it is one more output of the compositor, with its own thread.

**The delay costs graphics memory.** The output keeps each picture until it is due. 500 ms at 60 Hz is 30 pictures: about 250 MB in Full HD and 1 GB in 4K, and twice that with 10 bits. An output without a delay keeps none. The delay of a video input works in the same way: each output and the live preview keep its pictures, up to about 250 MB each at 500 ms with 60 Full HD pictures each second. That memory stays in use until the input goes off. The sound has its own delay, on the page of its device.

Left for the compositor: HDR, NDI, and one display that shows several screens.

## 2. The GPU output pipeline

Built: the compositor draws the output windows with their video, each preview and small picture in the app, and `cpres render`. One picture is not from it: the card of a media item with no shader and no filter shows the picture file itself. There is one drawing code, so a new kind of layer or object needs only `PlanBuilder` and `PlanPainter`.

```
LiveState → OutputSnapshot → FramePlan (one for each screen) → compositor → outputs
             UI thread        plain values, UI thread      a thread for each output    display, window, preview and record now; NDI later
```

| Part | Where (`Controls/Rendering`) | What it does |
| --- | --- | --- |
| Plan | `FramePlan.cs`, `PlanBuilder.cs` | Plain values for one picture: ordered layers with source, place, opacity and transition. The UI thread makes it from the snapshot. |
| Drawing | `PlanPainter.cs` | Draws a plan with Win2D on Direct3D 11. Text and shapes stay in textures until the slide changes. |
| Output | `OutputRenderer.cs`, `WaitableSwapChain.cs` | One thread, one graphics device and one swap chain for each output. After an error it makes them again from the last plan. |
| Moving preview | `Controls/PlanPanel.cs` | The preview of a screen or an output, the canvas of the slide, theme, prop and shader editors, and the preview in the transition and filter pickers. It has its own renderer in a `SwapChainPanel`, with a low priority. |
| Still picture | `Controls/PlanImage.cs`, `StillPictures.cs` | Slides, props, themes, stage layouts, the effect gallery, media cards with a shader or a filter, the history and the dry run. One worker thread with its own device draws them into bitmaps. |
| Video | `VideoDeck.cs` | One `MediaPlayer` for each layer, and one for each video in the objects of a slide or a shader, in frame server mode. It plays only the pictures. Each output gets a copy of each frame. A video that loops has no stop at the end of a round: `Mp4Pictures.cs` finds the time of its first picture and hides the sound from the player, and a list with one item starts the next round. For a WMV, MKV or WebM file, `FilePictures.cs` asks Windows for the times of the first and the last picture. |
| Video input | `InputFeed.cs`, `Data/VideoInputs.cs` | A camera, a capture card or the test picture is a clip of `VideoDeck`: one player for all places that show it. The device is on only while something shows it, and until that has faded. When it stops, the operator gets a message and the app tries again every 3 seconds. After a refusal by Windows it waits until its window is active again. An input without a picture is clear, also in the fill and the key, so it does not cover the camera of a video mixer. Each input has a delay (`DelayMs`, up to 500 ms) for all places that show it. |
| Sound | `SoundDeck.cs`, `SoundDevices.cs` | Plays the audio bin, with a fade between two songs, and the test tones. A source plays on Main or on the outputs that the user added, each with its level, its delay and its routes. `PreviewSound.cs` plays one file for the operator only. |
| Mixer | `MixedSound.cs`, `SoundFile.cs`, `SoundEngine.cs` | Plays one sound. Media Foundation decodes the file, and XAudio2 sends each channel to the channels of the device. The sound of a video follows its pictures. `SpreadSound.cs` plays one source on several outputs: one sound for each device, and without a picture the others follow the first one. |
| Sound of a capture | `MainSound.cs`, `CaptureSound.cs` | Each sound on Main gives a capture the samples that its device took, with the time when the room hears them. Windows can record an app only as a whole, so that would also have the sound of the other outputs. |
| Audio input | `InputSounds.cs`, `LiveSound.cs`, `MicrophoneFeed.cs`, `Data/AudioInputs.cs` | A microphone, a line in, the sound of a capture card, or the test sound. WASAPI gives the samples in shared mode to a thread of the app, a ring buffer holds them, and a voice of XAudio2 plays them. Each input has a level, a mute, a delay (`DelayMs`, up to 1500 ms) and a pair of app channels; the level, the delay and the routes of each output come on top. The device is on only while something uses it. When it stops, the operator gets a message and the app tries again every 3 seconds, but not after a refusal by Windows. |
| Level meter | `Controls/LevelMeter.xaml` | The bar of WinUI with the colors of a level and a mark at the last peak. It asks for the level 30 times a second and gives the compositor the path between the answers with their times, so the bar moves at the rate of the display and does not need the UI thread in between. `RoomMeter.xaml` shows it upright over the preview of the Show page, one for each app channel that Main sends to its device, with the level of the loudest sound in that channel. It is always there, and empty in silence. |

Decisions, with the reason from measurements on three displays (240, 60 and 60.26 Hz):

- **Each output draws at the rate of its own display.** One clock for all displays repeats or drops pictures on every display with another rate. A display that is faster than 60 Hz shows each picture for 2, 3 or 4 refreshes.
- **One device for each output.** Win2D lets one thread at a time into a device, so on a shared device one slow display makes all of them slow.
- **The displays of one wide picture share the plan and the clock** (`FrameClock`), so a fade starts at the same time on all of them.
- **A preview never uses the device of an output.** It draws the same plan again, at about 30 pictures a second (60 on a 240 Hz display). A second preview is a second swap chain, and Microsoft advises at most four `SwapChainPanel`s, so a list of cards uses still pictures. A preview that is hidden has no renderer: the editors of the Edit page stay in memory, and only the one that shows has a swap chain.
- **A preview shows the still of a video.** The large preview of the Show page shows a video input live, because an input has no still. To show the video, the player must make one more copy of each frame while the outputs wait for theirs. The preview can then make an output late.
- **A page that appears can stop the video for a moment.** A garbage collection stops the output thread and the player. Its length grows with the XAML objects in memory, so a page that stays after it closes makes each gap longer. Do not put a `DispatcherQueueTimer` in a control: use `Ui.Pause`. Take each handler of a static event off again when the control goes away. `cpres performance` counts the pages in memory; Settings does not show that number, because an operator can do nothing with it. Three things keep the stop short: the collector works with 4 threads (`ServerGarbageCollection`), the window cleans up 400 ms after each page change, so that old pages do not wait together, and the Show page makes few cards outside the view. Measured on 26 December 2026 with a video and a page change each 2 s: a stop takes 10 to 35 ms, and it was 45 to 84 ms before.
- **Three things keep a video even while the app stands still.** First, an output has one more picture ready for one second after a page change (`OutputWindows.PageChanges`). A click in that second shows 17 ms later, so the time must stay short. An output also starts the clean-up itself, right after a picture, because it then has the most time. With several outputs that moment is right for one only. Second, `FrameTimes` in `VideoDeck.cs` learns the steps of a video. The position of the player is a running clock and not the time of the frame, so a frame that waited for a stop had a time that was 10 to 30 ms too late. Such a frame now gets its normal time, but only when `GC.GetTotalPauseDuration` shows a stop: a file with a changing frame rate has longer steps that are right. Third, the pictures of a file wait 70 ms and not 20 (`VideoFrames.Reserve`), and the sound waits with them. A video input does not wait longer. The reserve costs about 95 MB more graphics memory at 4K with 60 pictures each second, and nothing more with 24. The reserve grows during the first half second of a video, and each picture then stands a tenth longer. Without that, the first picture stood for 62 to 100 ms at each start. The sound does not change its speed for this, so it is up to 50 ms behind the picture at first.
- **Two slides with the same video share its frames on an output** (`VideoFrames.Join`). With a list for each slide, the picture stood for 67 to 100 ms at each slide change, and a transition showed the video twice for about 0.1 s. So the painter opens the frames when it makes the content of a slide, before it throws the old content away.
- **What is left of that gap comes from WinUI.** It starts its own garbage collection when it wants to, and not right after a picture. One of 33 ms made a picture of the output come 8 ms late, although one more picture was ready. The longest stop in the logs took 53 ms and changed nothing on the output. With 60 pictures each second, a stop also loses a frame: the player keeps only the newest one, and the frame before it shows for 33 ms. Neither a clean-up in the background nor one that moves no memory made the stops shorter.
- **An element with `x:Load` can get lost.** When the value is already true while the control loads, WinUI makes the element but does not put it into the control. `SlideCard` waits for its item for that reason. Look at the result in each list and in Reflow, which sets the item before the card loads.
- **`CopyFrameToVideoSurface` must hold the lock of the device.** Without it the player and the output use the device at the same time, and the graphics driver fails. That can hang the whole computer. The same is true for each encoder that will read textures, for a recording or for NDI.
- **The picture leads and the sound follows.** The sound starts at the place of the first picture, and its speed changes by at most 0.5 % to stay there. The place comes from the edit list of the MP4 file, which Windows ignores. On 25 December 2026, at an output with 60 pictures a second, the sound was within 13 ms of the picture in MP4 files, with and without B-frames, once and in a loop, and within 28 ms in an MKV file.
- **No audio input comes on by surprise.** A live microphone on the speakers of the same room can whistle. So an input is on only after a click, a macro or a command, or while a video input shows that has it as its `Sound`. A start of the app begins with every input off, and to open a page or to add an input turns none on. A button on the page of an input shows its level, and nobody hears it. ProPresenter keeps a mode that is active at launch; the app does not copy that. The Show page has one button for the inputs beside the screen picker. It has the accent color while the room can hear one, and one click then mutes them all. Its arrow opens each input with its level and its own mute.
- **A live sound waits a little, and its speed follows the clock of its device.** Two devices never have the same clock. The app holds 25 ms of sound, and 10 ms more after each gap, up to 100 ms. The speed changes by at most 0.5 %. In a simulated hour with clocks up to 1000 ppm apart, the sound had no gap and was at most 8 ms from its place in the first two minutes and 0.4 ms after that. On 26 December 2026, with the test sound and the real mixer, the counters of the app gave 63 to 98 ms from the source to the device, and the sound stayed within 6 ms of its place. There were two gaps in six minutes, both while the computer built the app. A real microphone is not checked: the capture code is checked only up to the point where Windows gives the samples.
- **`OutputSnapshot` stays on the UI thread.** `Follow` changes its dictionaries after a rename, and `Carried` is a slide that a person can edit. Give only the plan to another thread, and never put a GPU object into a plan.

**Acceptance criteria.** A change to the outputs, the start or the page load is finished when it is inside these limits. Measured on the development computer at 4K and 60 Hz, from the action to the changed pixels on the display. ProPresenter 22.2 is the baseline, and it opened a larger library than the app, which had the samples. The previews on the compositor did not change these times: the build before them gave the same in turn.

| Check | Limit | ChurchPresenter | ProPresenter |
| --- | --- | --- | --- |
| Start until the service shows | 1.5 s | 0.9 s, 1.4 s until every card has its picture | 13.8 s |
| Click on a slide | 60 ms | 12 to 38 ms, up to 47 ms in the second after a page change | 110 to 230 ms |
| Audience screens on or off | 50 ms | 9 to 41 ms | 22 to 46 ms |
| Longest gap in a video that plays | 50 ms | 50 ms at rest and at the end of a loop. At a page change 50 ms, 54 ms in 2 of 15 runs and 67 ms once, **a little over the limit** | not measured |

The row for the video was measured on 27 December 2026, in a rehearsal window (510×330 and 2560×1080) on the main display with 240 refreshes, where an output shows 60 pictures each second. The clips had 24 pictures each second, so 50 ms is the normal longest time and one late refresh is over the limit. In 321 page changes, one picture of the video came 17 ms late, and the others at most one refresh of 4 ms. One picture of the output itself showed for 33 ms. Before the change, 8 pictures in 129 page changes came late, and the longest gap was 67 ms. At the start of a video the longest gap is also 50 ms: on an empty layer, in place of another video, on a slide, and when a screen comes on. That is the same with a cut, a dissolve of 0.2 and 2 seconds and the transition Cube. A video with 60 pictures each second shows 3 to 5 of them for 33 ms in its first half second. Clips with 30 and 60 pictures each second, a clip with a changing rate and clips in 4K stayed at 50 ms or less. It is not measured on a display with 60 refreshes. There a late picture always costs a whole refresh, so expect 67 ms where this display gave 54. Two outputs with a video at the same time are not measured either.

A click on a slide took 30 ms in the middle and 35 ms at most, and 47 ms at most in the second after a page change. One click of about 130 took 258 ms, while the output itself went on without a gap. It did not come back in 36 more clicks, and its cause is not known. The sound against the picture did not change: 29 ms in the middle of 8 starts, and 30 ms with the code before it, with a tool that adds a fixed part.

The screens were measured on the same day at 2560×1440, from the release of the mouse to the changed pixels, 40 times each: on 12 to 20 ms, off 31 to 41 ms. `cpres performance` gives other numbers for the same clicks. Its time for "on" ends one picture after the window came, so it is too long: 35 to 47 ms in the middle and 50.9 ms at most in 120 times. Its time for "off" ends when Windows gets the call, so it is too short: 7 ms in the middle and 11.5 ms at most.

The first start after a publish went from 3.2 to 1.9 s on 26 December 2026.

These are also true, on a real display:

- The picture goes on while the UI thread is busy.
- The picture is right for each picture fit, with moved corners, with a changed output color, with a layer that fades, and in a rehearsal window. Look at the display itself: `cpres render screen` shows the whole picture, without the corners and the output color. The page of an output shows them.
- A slide, a prop and a stage layout look the same in the preview and on the output. A card is different on purpose: behind a slide it shows the slide's own color, or a checkerboard, and no output shows these.

Do not make unit tests of the times, because other work on the computer changes them. The app must count late frames and measure these times itself, and `cpres` must report them (T6, performance numbers). `cpres performance` and Settings › Screens › Rendering show them. Each time ends when Windows gives the picture to the display, not when the light changes. An output that another window covers has no numbers. Do not add a separate program to measure. Unit tests of the outputs are only for faults that a person sees too late, such as an output that does not start again.

What keeps the start short: the app is compiled ahead (`PublishReadyToRunComposite`), another thread reads the library while the UI thread makes the window, and the page comes before the title bar. The first start after a publish is slower, because the virus scanner of Windows reads each new file, about 20 ms for each. `Program.OpenFiles` opens the files at the same time, so the scanner works on them together. About 0.4 s of that pass before the app gets control. Do not read the library in the constructor of a page or the window.

Limits of the playback now:

- **Media with more than two channels** is mixed down to two. A source plays into one pair of channels.
- **Routes to more than two channels of a device** have only unit tests. The development computer has no such device.
- **AVI files** still stop at the end of each round: 60 to 450 ms, by the kind of the pictures in the file. Windows starts these files again slowly. MP4, MOV, WMV, MKV and WebM files do not stop (34 to 46 ms between two pictures on 26 December 2026, at 24 and 30 pictures a second). Use one of these for a loop.
- **A WMV or MKV file needs a moment at its first cue**, because the app reads its end to find the last picture: 3 to 5 ms for a small file, and about 85 ms for 4K with 80 Mbit/s and 10 seconds between whole pictures. The app stops after 100 ms, and the file then plays with a gap in its loop.

- **One real camera has been on**, a Logitech BRIO on December 26, 2026, in three rehearsal windows. `MediaSource.CreateFromMediaFrameSource` works in the player in frame server mode, although Microsoft does not say so. The picture came 1.7 seconds after the command, in Full HD with almost 60 pictures each second. No output was late, with a delay of 0, 300 and 500 ms. The time from the lens to the display is not measured, but the user moved a hand in front of the camera and the picture followed quickly enough. No capture card was tested.
- **Windows asks for permission for each app** when it uses a camera for the first time (Insider builds from autumn 2026, and soon all builds). So show each camera once on its page in Settings before a service. On the development computer, build 26340, the first try got no answer, and then Windows turned the switch of the app off without a question that somebody saw. The switch is in Settings, Privacy & security, Camera, under "Let unsigned apps access your camera", and only the user can turn it on. Windows lists an unsigned app by its path, so a copy in another folder has a switch of its own. After 6 seconds without a picture, or after a refusal, the operator gets a message.
- **A camera sends at most Full HD** to the outputs, with up to 60 pictures each second.

## 3. Flexible layers

Built, except the last two kinds of source.

The stack stays data: an ordered list in the setting `layers`. ProPresenter has a fixed set, and the operator's own layers are a strength of this app.

- Each property has a default, so an old library opens without a change and looks the same.
- **Place, size and blend mode** are on the layer (the setting `layers`, and the button of a layer in the Layers panel). They are part of the live state, so the history brings them back. A layer in a part of the screen makes its picture in the shape of that part.
- **The mask** is on the layer set (`Masks` of a `layer-set`), because one screen can crop a layer that another one shows whole. A mask is content of its own, the kind `mask`: shapes, words and pictures on the canvas of the Edit page. What they cover shows, or, with "Hide the layer", what they do not cover. An object with a blur filter gives a soft edge.
- **The transition** is on the content and not on the layer (section 4).
- **The lower third** is a property of the layer set (`LowerThird`), and no longer its name. The update of the library turns it on for a set with the old name.
- **A video input** is a source for a layer: the content of the media layer, of a layer that the operator adds, or an object of a slide or a shader.
- A layer that the operator adds can play in every layer set and clear group. The renderer depends on no name.
- Left: an NDI input and a second slide layer.

## 4. Shaders and transitions

Built. A shader is content of the library, of the kind `shader`, with one of four uses:

| Use | What it is | Where it goes |
| --- | --- | --- |
| Background | A stack of layers: shader code, words, a media item, a shape, or a filter over all that is below. A words layer can show the live slide. It can have filters over the whole picture. | The media bin, a slide, a layer of the output |
| Filter | Code that changes one object, one media item, or all that is below a filter layer. **A preset** is a filter with no code: a list of filters with their values. | The Effects tab of an object on a slide, in a theme or in a background; "Filters…" of a media item |
| Shape | The material of a shape: code that gets the form of the shape and can read what is behind it, such as glass | The Material box of a shape on a slide, in a theme or in a background |
| Transition | Code that mixes the old and the new picture | The bar of the Show page, a slide, a presentation, a media item, a shader, a prop |

| Part | Where | What it does |
| --- | --- | --- |
| Language | `Data/ShaderCode.cs` | HLSL with `float4 Draw(float2 uv)`. A line such as `input float Speed = 0.3 (0 to 2);` makes a control in the editor and a value for agents. It compiles with `D3DCompile` and gives the line of an error. The library stores the text only. |
| Shared functions | `Assets/Shaders/Functions.hlsl` | Noise, cells, color, blur and light that every shader can call. A shader gets only the functions that it calls. |
| Built-in effects | `Assets/Shaders/*.hlsl` | The backgrounds, filters, materials and transitions of the app, in the same language. They cannot change. "Make my own copy" puts one into the library. A new effect is only a new part in these files. |
| Catalog | `Data/Shaders.cs` | Finds an effect by its name: first the library, then the app. |
| Drawing | `FramePlan.cs`, `PlanPainter.cs` | A filter is an `EffectItem` of a plan layer. A transition is a `PlanMove` on the layer that comes in. |
| Choice | `Controls/EffectGallery.xaml` | The one gallery for all four uses, with search, categories and still pictures. The pickers for transitions and media filters add one moving preview. |
| Filters of an object or an item | `Controls/FilterList.xaml` | The list with switches, values, order and "Save as preset…". The slide editor, the media bin and the shader editor share it. |

Many effects follow two open projects, `shaders` and `vhs-productions`. They are written again for this pipeline. `Assets/Shaders/THIRD-PARTY-NOTICES.md` has the licenses and goes with the app.

How the effects stay fast:

- **One pass is the rule.** A filter that needs a wide blur calls `Soft`. The renderer then makes one small chain of half-size pictures, and each read of the blur costs the same for every radius. The next effect uses the same textures again.
- **`Soften` runs a part of the effect at a lower resolution first**, for a glow or a bloom. In a transition it can mix both pictures before the blur, so one blur is enough.
- **`Before` gives the picture of the last frame** to effects with a trail. A still has no last frame, so such an effect must also look right without it.
- **A shape is a distance function.** The form, the edge, the light and the bend of glass come from arithmetic. A shape has no texture, and only its own area is drawn.
- **Only an effect that asks gets more textures.** The renderer finds the calls in the code of the effect.
- **Code that only makes light has at most 1080 lines**, also with words, media or a shape in the same background. Code that reads the picture below it has all lines of the output.

Rules:

- **The nearest transition wins**, as in ProPresenter: the slide, then the presentation, then the bar for all slides. Media from the bin or from a macro: the item, then the bar for all media.
- **A slide of a service and its media change as one.** Media that a slide or a media card brings takes the transition of that slide. The slide and the presentation come first, then the media item, then the bar for all slides. The words before a media card leave with it too.
- **What does not change stays.** A background that stays the same does not take part in the transition of the words.
- **A change in the middle of a transition goes on from the picture on the screen**, so a fast operator never sees a jump.
- **Code that does not compile never stops the show.** `cpres apply` refuses it. The editor keeps the text and shows the error; a transition with an error becomes a dissolve.
- **A shader that could stop the graphics card never reaches a screen.** The app measures new code first, on a device of its own (`ShaderSpeed.cs`). Over 250 ms for one picture, the screens leave it out: a filter shows the picture without it, and a transition becomes a dissolve. The operator sees a warning. Over 85 % of one frame, it runs and has a mark, because the rest of the picture needs time too. The mark counts the size that the code really draws: 1080 lines for code that only makes light, and for the rest the size of the largest output that is set up, also while that output is off. A shape counts a third of that.
- **A loop in a shader ends after 20,000 steps.**
- **A theme brings its layers.** Applying another theme replaces them, and the slide's own objects stay. In the theme editor a new shader goes below the words.
- **A prop has filters**, with the same list as an object.
- **The picker refuses one close in its first second.** The Windows App SDK takes the focus from a flyout after the first swap chain in it, and the flyout closes. Test this again after an update of the SDK, and remove the code when the fault is gone.

**Times of the effects.** One frame at 1920×1080, measured on 25 December 2026 with no other heavy work on the computer. The memory is for all pictures of the frame. A frame at 60 Hz has 16.7 ms.

| Set | RTX 5090, slowest | RTX 5090, memory | Radeon graphics in the processor, slowest | Radeon, middle |
| --- | --- | --- | --- | --- |
| 48 backgrounds | 0.3 ms | 25 MB | 13 ms (Mountain ridges) | 3.7 ms |
| 91 filters | 1.2 ms | 34 to 73 MB | 13 ms (Compression) | 3.8 ms |
| 26 materials, five shapes at the same time | 2.9 ms | 50 to 103 MB | 16 ms (Ice) | 6.9 ms |
| 56 transitions | 2.5 ms (Blur) | 68 to 88 MB | 8 ms (Dispersion Blur) | 2.9 ms |
| Five filters and frosted glass over a picture | 1.5 ms | 86 MB | 21 ms | |

At 4K the RTX 5090 needs at most 2.9 ms and 300 MB. On the Radeon at 1080 lines each effect alone stays under one frame, but a long list of filters does not.

**4K on the Radeon.** All effects were measured on 26 December 2026, not on a screen. A frame has 16.7 ms. The times of filters and materials are for their code alone; the rest of a simple picture takes about 2 ms more.

| Set | Result |
| --- | --- |
| Backgrounds | All 48 are under one frame, because they have 1080 lines. Aurora or Mountain ridges with a picture, words and a plain shape takes 14 to 15 ms. With a glass shape too, it takes 17 to 18 ms. |
| Transitions between slides | 53 of 56 are under one frame. Noisy Zoom takes 21.5 ms, Noise Dissolve 18.2 ms and Whip 16.8 ms. These three have the mark, and also four that are near the limit: Pull Through, Dispersion Blur, Film Burn and Color Burn. |
| Filters over the whole picture | 57 of 91 are fast enough. The other 34 have the mark. The slowest are Compression (50 ms), Paper (46 ms), Outline (43 ms) and Cracked glass (41 ms). |
| Materials | All 26 are under one frame on a shape of a third of the picture. Ice is near the limit there (14 ms) and has the mark. 23 are over one frame when the shape fills the picture. The slowest is Ice (43 ms). |

A filter on a media item with fewer lines than the output takes less time than its mark says.

## 5. ProPresenter features, in order

| Step | Features (numbers of the gap catalog) | What it adds to the model and commands |
| --- | --- | --- |
| A | T1 groups and labels, T2 key mappings, E7 new from text | Built, with S1, the slide actions. Kinds `group` and `label`; the setting `shortcuts`; `cpres set-text --headings`. `Data/Shortcuts.cs` has every command that can have a key. The hot key of a slide takes it live on the Show page; `Shortcuts.SlideFor` has the order of the keys. New from text also reads a text file. Reflow makes only the text boxes and cards near the view, so 3,000 slides open in about one second or less; most of that second is the blocks on the right, when an item has hundreds of groups. |
| B | T6 and T8 screens, windowed outputs, test patterns | Built (section 1). |
| C | Video and audio playback, S2 continuous playlist, T10 media | Built. Videos and the audio bin play (section 2). Each item has an end action: hold, stop, loop or go to the next one (`Data/LiveState.Ends.cs`). "Go to the next one" takes the next slide of the service when a slide brought the video, and at the end of the service the last picture stays. For a video from the bin, it is the next one of the folder. "Go on by itself" on the Show page starts the next item of the service. Settings › Media has the choices for new files, what the audio does when a video plays in the foreground, and the media that nothing uses (`Data/UnusedMedia.cs`, `cpres list media --unused`). |
| D | T5 inputs, T7 alpha key, output target and video delay, E4 masks | Built: the kinds `input` for video, `audio-input` and `mask`, and the key and the delay of an output. Settings › Video inputs and Settings › Audio have a page for each input. A video input can have an audio input as its sound, and the two delays bring them together. Decided: no output target now (section 1). Left: a check with a real microphone and a real capture card. |
| E | S5 and T9 record and stream, S6 timecode | Record and stream are built: the kind `capture`, the step and function `capture`, and Settings › Recording and streaming. A recording is one more output of the compositor (`Controls/Rendering/CaptureDeck.cs` and the files beside it), so it needs no display. An H.264 file has fragments and stays good after a power cut; an HEVC file is good only after a normal stop, and the page says so. A stream connects again by itself. Left: a check with a real video service, because the tests used a server on the same computer. Timecode is not built. |
| E, second part | Cues, headers, canvas props, live stage layouts, a theme for each screen | Built, not in the catalog's numbers. A cue is a service item whose presentation has actions and no words. Props and stage layouts use the objects of a slide (`Data/LiveParts.cs`, `Controls/Rendering/LiveText.cs`); `Storage/PropUpgrade.cs` and `Storage/StageUpgrade.cs` change old ones when the library opens. |
| F | S3 and S4 quick format and theme, E1, E2 presentation details, T3 Bibles, T4 network, the rest of C1 calendar (dates and an "Upcoming" list), F1 and F3 export and import | Properties and kinds, with no new system. S4 needs only a page, because `cpres apply-theme` has the command. F1 and F3 are built as packages: a zip file with the documents that `cpres get` writes and the media (`Commands/Package.cs`, `PackageExport.cs`, `PackageImport.cs`). The import uses the checks of `cpres apply`. Left: text and slide pictures as an export, and PowerPoint. |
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
3. The compositor, with video playback. Built, for the output windows and the previews.
4. Shaders and transitions. Built.
5. Steps B and C. Built.
6. Layer properties and step D on the compositor. Built. A real microphone is not checked.
7. MCP and cloud sync at any time.

## Sources

- [Use the DXGI flip model](https://learn.microsoft.com/windows/win32/direct3ddxgi/for-best-performance--use-dxgi-flip-model)
- [Win2D without the built-in controls](https://learn.microsoft.com/windows/apps/develop/win2d/using-win2d-without-built-in-controls) and [lost devices](https://learn.microsoft.com/windows/apps/develop/win2d/handling-device-lost)
- [MediaPlayer in frame server mode](https://learn.microsoft.com/windows/apps/develop/media-playback/play-audio-and-video-with-mediaplayer#use-mediaplayer-in-frame-server-mode)
- [DisplayArea.FindAll](https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.windowing.displayarea.findall)
- [D3DCompile](https://learn.microsoft.com/windows/win32/api/d3dcompiler/nf-d3dcompiler-d3dcompile) and [effect shader linking](https://learn.microsoft.com/windows/win32/direct2d/effect-shader-linking)
- [MCP C# SDK](https://learn.microsoft.com/dotnet/ai/get-started-mcp)
