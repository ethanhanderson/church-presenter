using System.Text.Json.Nodes;
using ChurchPresenter.Data;
using ChurchPresenter.Pages.Macros;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Commands;

/// <summary>
/// Every kind of thing that agents can read and edit. To add one, such as a mask or a calendar event, add an entry here: the
/// commands, the checks for conflicts, undo and help then work for it.
/// </summary>
static class Kinds
{
    static LiveState Live => LiveState.Current;
    static readonly string[] VisualLayers = ["msg", "props", "ann", "slide", "media"];

    /// <summary>True when a layer shows or plays something, so a change can be seen or heard.</summary>
    public static bool AnyOn => Live.Layers.Any(l => l.IsOn);

    const string GroupsHelp = "An object of the Kind Group holds the objects whose Within is its GroupKey. It comes after them in Objects. Stack is None, Row or Column, with Gap and StackAlign (Start, Middle, End): the app then works out the places from the X and Y of the group. HoldX and HoldY say what an object does on a screen that is wider or higher than 16:9: Usual, Start, Middle, End, or Both to reach from side to side.";

    static string? ShownOn(ScreenGroup group, string name) => AnyOn && Live.ScreensIn(group).FirstOrDefault(s => s.IsEnabled && s.Look == name) is { } screen ? $"The screen {screen.Name} uses it now." : null;

    public static MediaKindOfAgents Media { get; } = new MediaKindOfAgents
    {
        Key = "media", Order = 1, Folders = FolderKind.Media, CanCreate = false, Help = "A video, an image or a sound in the bins",
        Rules = ["A new item comes from a file: use import.", "Start and End are seconds in the file. End 0 is the end of the file.", "AtEnd is what it does when it is over: Hold keeps the last picture, Loop starts again, Stop clears the layer, and Next goes to the next slide of the service, the next song of the playlist, or the next item of its folder.", "Foreground true takes the words off the screens when it comes on. False plays it under them.", "Volume goes from 0 to 1. Scale is Fill, Fit or Stretch.", "Transition is how it comes on, as on a slide. Leave it out for the setting transitions.", "Filters change its picture everywhere it shows: a list of {\"Name\": \"Film grain\", \"Values\": {\"Amount\": 0.3}}. A name is that of a filter or a preset, see list effect and list shader.", "A moving background from code is of the kind shader."],
    };

    public static PresentationKind Presentation { get; } = new()
    {
        Key = "presentation", Order = 3, Folders = FolderKind.Presentations, Hidden = ["KnownGroups", "Glyph", "Detail"],
        Help = "A song, a scripture reading, a presentation or a media item, with its slides",
        Rules =
        [
            "For words only, the commands text and set-text are shorter.",
            "Kind is Song, Presentation, Scripture, Media or Cue. It cannot change later.",
            "A Cue is one card with no words: {\"Kind\": \"Cue\", \"Slides\": [{\"Actions\": […]}]}. Its actions run in order when it goes live, and each layer that they do not name stays as it is. Use it for a loop with a look and a timer.",
            "A slide needs Group and Text. The app gives a new slide the color of its group. See the kinds group and label for the names that the library has. Keep the Id of a slide that stays, and leave out the Id of a new one.",
            "A song plays its groups in the Order of an arrangement. Put a new group in the arrangements too, or the show does not play it.",
            "Width and Height are the size of all slides, 1920×1080 when they are left out. A screen shows a slide in its own shape. To change the size of a presentation that is there, use resize, which moves the objects too.",
            "Objects are the boxes on the slide, on a frame of that size, the top one last. Leave out Objects for the default words box. One text object has IsSlideText true: it shows the slide's Text.",
            "Transition is how the slides come on: {\"Name\": \"Push\", \"Seconds\": 0.6, \"Values\": {\"Direction\": \"Up\"}}. A slide can have its own, which goes before the one of the presentation, and that one goes before the setting transitions. Leave it out for the level above. See the kind effect.",
            "ComesIn and GoesOut of an object are its builds: it comes after the slide, or leaves before it. {\"ComesIn\": {\"Start\": \"Click\", \"Delay\": 0.5, \"Move\": {\"Name\": \"Push\", \"Seconds\": 0.6}, \"ByLine\": true, \"Order\": 1}}. Start is Click for the next arrow, With for together with the build before it, or After for the end of that one. ByLine is for words: each line waits for its own click. Order is the place among all builds of the slide. Leave out both for an object that shows with the slide.",
            "Shader is a shader of the library behind the objects of a slide. An object can also be of the Kind Shader or Filter, and each object can have Filters. See describe shader.",
            GroupsHelp,
            "Versions of an object says what is not the same on the screens of a layer set: {\"Lower third\": {\"Y\": 820, \"FontSize\": 56}}. Text, Name and Kind cannot differ. The Show Never takes an object off: an object with the Show Never and a version with the Show Always is only on those screens. A slide with a version for a layer set does not take the Theme and the LowerThird of the set.",
            "Destination is the layer of the slides: Slide; Announcements for a presentation that goes on above the slides, such as a loop in the lobby; Stage for slides that only the stage screens show, such as notes for the band; or Own for a layer of slides of the user, with the Key of that layer in OwnLayer: see the layers in the setting layers. A layer set can show a layer on some screens only. The Media of a slide for the stage does not play.",
            "Seconds is how long each slide stays before the next one comes by itself, up to 3600; 0 waits for the operator. A slide can have its own Seconds, also 0. Loops true starts again after the last slide, as announcements before a service do.",
            "Media of a slide is its media action: it plays on the media layer, below the slides, and the operator can clear it alone. Use it for a background picture or video, with no opaque box over it. An object of the Kind Media is a part of the slide.",
            "Theme only names the theme. Use apply-theme to give the slides its style. \"Theme\" gives each slide the theme slide that is for its Group or for the Kind, and \"Theme/Slide\" gives all of them this one. The Theme of a slide is \"Theme/Slide\" too, and goes before that.",
            "HotKey is one letter or digit that takes this slide live on the Show page, or empty. It works in its own presentation only, and there it goes before the key of a group. Two slides can share one: each press goes to the next.",
            "Song is an id that the versions of one song share, such as the versions of two music groups. Each version is a presentation of its own in its own folder. They have one title, and VersionName names what the folder does not say. Use the command versions to join, split and make them.",
            "IsToDo true on a cue without Actions keeps the place of something that is not ready, such as the song of a guest. It does nothing, and the arrow keys pass it.",
            "Actions run when the slide goes live. Each one has a $type, as in a macro, but no waits and no logic.",
        ],
    };

    public static readonly Kind[] All =
    [
        new FolderKindOfAgents { Key = "folder", Order = 0, Help = "A folder for presentations, media or audio", Rules = ["Holds is Presentations, Media or Audio, and cannot change.", "A folder that is deleted leaves its items in no folder."] },
        Media,
        new ListKind<Theme>
        {
            Key = "theme", Order = 2, Stored = ContentKind.Theme, Items = () => ThemeCatalog.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = t => string.Join(", ", t.Slides.Select(s => s.Name)),
            Help = "A theme: named layouts that give slides their text style and place",
            Rules = ["The first text object of a slide is the style that apply-theme gives. Sample is the text that the editor shows in it.", "Objects are on a frame of 1920×1080, the top one last.", "apply-theme also puts the other objects of the theme slide into the slides: shapes, pictures, shaders and filters. Those that come before the first text object are below the words, and the others above them.", GroupsHelp, "Groups and Kinds of a slide say what it is for, when a presentation or a layer set uses the whole theme. Groups are names of slide groups, and \"Verse\" is also for \"Verse 2\". Kinds are Song, Scripture and Presentation. The group goes first. The slide with IsDefault, or else the first slide, is for all others.", "Background is a color under all objects. MediaAction is a media item that the slides get as their Media, unless they have one.", "Objects can have Versions for the screens of a layer set, as on a slide, and apply-theme gives them to the slides.", "A change to a theme does not change slides that have its style already. Use apply-theme for that."],
            Check = (t, wrong) =>
            {
                if (t.Name.Contains('/')) wrong("a theme's name has no /, because \"Theme/Slide\" names a slide of it.");
                if (t.Slides.Count == 0) wrong("a theme needs at least one slide.");
                if (t.Slides.Any(s => s.Name.Trim().Length == 0) || t.Slides.Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() < t.Slides.Count) wrong("each slide of a theme needs a Name of its own.");
                if (t.Slides.SelectMany(s => s.Kinds).FirstOrDefault(k => !ThemeCatalog.Kinds.Contains(k), ItemKind.Song) is not ItemKind.Song and var kind) wrong($"Kinds of a slide are {string.Join(", ", ThemeCatalog.Kinds)}, not {kind}.");
                if (t.Slides.SelectMany(s => s.Groups.Concat(s.Kinds.Select(k => k.ToString()))).GroupBy(u => u, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) wrong($"only one slide of a theme can be for {twice.Key}.");
                if (t.ForNew && ThemeCatalog.All.FirstOrDefault(o => o.ForNew && o.Id != t.Id) is { } other) wrong($"new presentations start with the theme \"{other.Name}\". Set its ForNew to false first.");
                if (t.Slides.Count(s => s.IsDefault) > 1) wrong("only one slide of a theme can have IsDefault.");
                if (t.Slides.Select(s => s.Id).Distinct().Count() < t.Slides.Count) wrong("two slides have the same Id. Leave out the Id of a new slide.");
                if (t.Slides.FirstOrDefault(s => s.Objects.All(o => o.Kind != CanvasKind.Text)) is { } bare) wrong($"the slide \"{bare.Name}\" needs an object of the Kind Text, for the words.");
            },
        },
        new ListKind<PropItem>
        {
            Key = "prop", Stored = ContentKind.Prop, Items = () => PropCatalog.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = p => p.Meta,
            Help = "A logo, a bug or a title bar on top of the slides", Live = p => p.IsLive ? "It is on the screens." : null, Changed = (p, _) => ContentLists.Publish(p), Withdrawn = ContentLists.Publish,
            Rules = ["Objects are as on a slide, on a frame of 1920×1080, the top one last. They can be words, shapes, pictures, videos, video inputs and shaders. Words can have {timer:Name}.", "HAlign and VAlign say which side of the screen the objects keep their distance to on a screen that is not 16:9: Left and Bottom for a logo in the bottom left corner.", GroupsHelp, "AutoClear is in seconds; 0 keeps the prop until it is cleared. ClearsAtEnd true clears it when its longest video is over, and the video plays once.", "Collection puts it in a group of props on the Show page.", "Transition is Cut or the name of a transition, and TransitionSeconds its length. TransitionValues sets its inputs. See list effect.",],
            Check = (p, wrong) => { if (p.Objects.Count == 0) wrong("a prop needs at least one object in content.Objects."); if (p.AutoClear < 0) wrong("content.AutoClear is 0 or more."); },
        },
        new ListKind<Mask>
        {
            Key = "mask", Stored = ContentKind.Mask, Items = () => MaskCatalog.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = m => m.Meta,
            Help = "Which part of a layer shows on a screen", Live = m => Live.ScreensIn(ScreenGroup.Audience).FirstOrDefault(s => LookCatalog.Find(s.Look).Masks.Values.Contains(m.Name)) is { } s ? ShownOn(ScreenGroup.Audience, s.Look) : null,
            Changed = (m, _) => ContentLists.Publish(m), Withdrawn = ContentLists.Publish,
            Rules =
            [
                "Objects are as on a slide, on a frame of 1920×1080 that covers the layer. The layer shows where they are, and as strongly as they are solid; their colors do not count. Give a shape a solid Fill such as #FFFFFFFF, because it has none by default. Inverted true makes them holes.",
                "The kinds Shape, Text and Media are useful here. The filter Blur gives a soft edge.",
                "A layer set chooses the mask of each layer in its Masks. A mask without objects cuts nothing.",
            ],
        },
        new ListKind<SavedStyle>
        {
            Key = "style", Order = 1, Stored = ContentKind.Style, Items = () => SavedStyles.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = s => $"{s.Use}: {s.Meta}",
            Help = "A look of letters or a list of fills with a name, that many objects share", Live = s => StyleRules.IsOnAir(s) ? "Something on the screens uses it." : null,
            Changed = (s, _) => ContentLists.Publish(s), Withdrawn = ContentLists.Publish,
            Rules =
            [
                "Use is Text or Fill, and cannot change later. A Text style has Text, with the FontFamily, FontSize, Weight and spacing of the letters. A Fill style has Fills, the lowest one first, as an object has them.",
                "An object names its styles in TextStyle, FillStyle (its box), TextColorStyle (its words) and BorderStyle. Leave out the values that must come from the style. A value that you write and that is not the one of the style is the object's own, and a change of the style leaves it alone.",
                "To give an object that has values of its own the look of a style, write the object without those values and without StyleOwn.",
                "A change of a style reaches every object that uses it, in all presentations, themes, props and layouts.",
            ],
            Check = (s, wrong) =>
            {
                if (SavedStyles.All.Find(x => x.Id == s.Id) is { } now && now.Use != s.Use) wrong($"content.Use: it is a {now.Use} style, and that cannot change.");
                if (s.Use == StyleUse.Text && s.Fills.Count > 0) wrong("a Text style has no Fills.");
                if (s.Text.FontSize is not (> 0 and <= 2000)) wrong("content.Text.FontSize goes from 1 to 2000.");
                if (s.Text.Weight is < 1 or > 999) wrong("content.Text.Weight goes from 1 to 999.");
                if (s.Text.FontWidth is < 1 or > 9) wrong("content.Text.FontWidth goes from 1 to 9.");
            },
        },
        new ListKind<VideoInput>
        {
            Key = "input", Order = 1, Stored = ContentKind.Input, NamedAs = _ => ContentKind.MediaCue, Items = () => VideoInputs.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = v => v.Line,
            Help = "A camera or a capture card, as an item of the media bin",
            // Also as an object of a slide: an edit of its sound can turn a microphone on.
            Live = v => Live.Clips().Contains(v.Name) ? "It is on the screens." : null,
            Changed = (v, _) => ContentLists.Publish(v), Withdrawn = ContentLists.Publish,
            Facts = _ => { var info = Json.Object(); info["cameras"] = new System.Text.Json.Nodes.JsonArray([.. Task.Run(VideoDevices.ListAsync).Result.Select(d => (System.Text.Json.Nodes.JsonNode)d.Name)]); return info; },
            Rules =
            [
                "Source is Device or TestPicture. A Device needs its DeviceName, or a part of it. The get of any input lists the names of the cameras of this computer in info.cameras. Device is the id that Windows gives; leave it out.",
                "Use an input as a media item: with cue media, as the Media of a slide with the Kind Input, or as an object of the Kind Media with its name in MediaFile.",
                "Scale is Fill, Fit or Stretch. Foreground true takes the words off the screens as the input comes on.",
                "Sound is the name of an audio-input that is on while this input shows on the screens. Leave it out for no sound. A preview on a settings page does not turn it on.",
                $"DelayMs shows the picture that much later, from 0 to {VideoInput.MaxDelay} milliseconds, so that it comes with the sound or with a slower camera.",
                "The camera is on only while a screen shows the input. A render shows a card with its name.",
            ],
            Check = (v, wrong) =>
            {
                if (v.Source == VideoSource.Device && v.Device.Length == 0 && v.DeviceName.Length == 0) wrong("a Device needs a name in content.DeviceName.");
                if (v.Scale is not ("Fill" or "Fit" or "Stretch")) wrong("content.Scale is Fill, Fit or Stretch.");
                if (v.DelayMs is < 0 or > VideoInput.MaxDelay) wrong($"content.DelayMs goes from 0 to {VideoInput.MaxDelay}.");
                if (MediaBin.Items.Any(i => i.Id != v.Id && i.Name.Equals(v.Name, StringComparison.OrdinalIgnoreCase))) wrong($"another media item has the name \"{v.Name}\".");
            },
        },
        new ListKind<AudioInput>
        {
            Key = "audio-input", Stored = ContentKind.AudioInput, Items = () => AudioInputs.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = a => a.Line,
            Help = "A microphone, a line in or the sound of a capture card, that plays live on the sound output",
            Live = a => Live.IsHeard(a) ? "The room hears it now." : null,
            Arrives = a => Live.RoomClips().Any(c => MediaBin.Find(c)?.Content is VideoInput v && v.Sound.Equals(a.Name, StringComparison.OrdinalIgnoreCase)) ? "A video input on the screens has it as its sound." : null,
            Changed = (a, _) => ContentLists.Publish(a), Withdrawn = ContentLists.Publish,
            Facts = a =>
            {
                var info = Json.Object();
                info["on"] = Live.IsHeard(a);
                info["muted"] = a.IsMuted;
                info["devices"] = new System.Text.Json.Nodes.JsonArray([.. Task.Run(SoundInputDevices.ListAsync).Result.Select(d => (System.Text.Json.Nodes.JsonNode)$"{d.Name} ({d.Channels} {(d.Channels == 1 ? "channel" : "channels")})")]);
                return info;
            },
            Rules =
            [
                "Source is Device or TestSound, a beep each second for a check without a microphone. A Device needs its DeviceName, or a part of it. The get of any audio-input lists the devices of this computer in info.devices. Device is the id that Windows gives; leave it out.",
                "Channel is the first channel of the device, from 1. Mono true takes only that one and plays it on both sides; without it the next channel is the right side.",
                $"Volume goes from 0 to 1. DelayMs goes from 0 to {AudioInput.MaxDelay} milliseconds, so that the sound comes with a slower picture. Pair is the pair of app channels that it plays into: 0 for 1 and 2, 1 for 3 and 4, and -1 for none. Outputs has the keys of the audio outputs that it plays on; leave it out for main alone. See get setting audio for the outputs and the routes from there.",
                "A new input is off. With the command live, input(\"Name\", true) turns it on and mute(\"Name\", true) mutes it. A microphone that the speakers of the same room play can whistle, so ask the operator first.",
                "It is also on while a video input shows that has it as its Sound. The device is off when nothing uses it, and each start of the app begins with every input off.",
            ],
            Check = (a, wrong) =>
            {
                if (a.Source == SoundSource.Device && a.Device.Length == 0 && a.DeviceName.Length == 0) wrong("a Device needs a name in content.DeviceName.");
                if (a.Channel is < 1 or > 64) wrong("content.Channel goes from 1 to 64.");
                if (a.Volume is not (>= 0 and <= 1)) wrong("content.Volume goes from 0 to 1.");
                if (a.DelayMs is < 0 or > AudioInput.MaxDelay) wrong($"content.DelayMs goes from 0 to {AudioInput.MaxDelay}.");
                if (a.Outputs?.FirstOrDefault(k => !AudioSetup.Current.Outputs.Any(o => o.TakesSources && o.Key == k)) is { } unknown) wrong($"content.Outputs: \"{unknown}\" is not one of {string.Join(", ", AudioSetup.Current.Outputs.Where(o => o.TakesSources).Select(o => o.Key))}.");
                if (a.Pair < -1 || a.Pair >= AudioSetup.Current.PairCount) wrong($"content.Pair goes from -1 to {AudioSetup.Current.PairCount - 1}.");
            },
        },
        new ListKind<CapturePreset>
        {
            Key = "capture", Stored = ContentKind.Capture, Items = () => Captures.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = c => c.Summary,
            Help = "A recording to a file, or a stream to a video service", Changed = (c, _) => ContentLists.Publish(c), Withdrawn = ContentLists.Publish,
            Facts = c =>
            {
                var info = Json.Object();
                info["state"] = Live.RunOf(c)?.Line ?? "off";
                if (c.IsStream) info["hasKey"] = StreamKeys.Has(c); else info["folder"] = c.Place;
                return info;
            },
            Rules =
            [
                "To is File or Stream. A Stream needs the Server address without the key, such as rtmps://host/app. Only the operator can enter the key, on the page of the item in Settings, Recording and streaming. info.hasKey says if there is one.",
                "Screen is the key of a screen; get status lists them. Leave it out for the first audience screen. The screen needs no display and can be off.",
                $"Height is {string.Join(", ", CapturePreset.Heights)}. Rate is {string.Join(", ", CapturePreset.Rates)} pictures a second. VideoMbit goes from {CapturePreset.LeastMbit} to {CapturePreset.MostMbit}. SoundKbit is {string.Join(", ", CapturePreset.SoundRates)}.",
                "SaveIn is the full path of the folder for a File. Leave it out for ChurchPresenter in Videos.",
                "Codec is H264 or Hevc. Hevc is only for files, and such a file is good only after a normal stop.",
                "AppSound records what the app plays. Input is the name of an audio-input that it records directly, also when the room does not hear it.",
                "With the command live, capture(\"Name\") starts it and capture(\"Name\", false) stops it. A stream can be public at once, so ask the operator first. A change counts from the next start.",
            ],
            Check = (c, wrong) =>
            {
                if (c.Screen.Length > 0 && Live.Screens.All(s => s.Key != c.Screen)) wrong($"content.Screen: no screen has the key \"{c.Screen}\". It is one of {string.Join(", ", Live.Screens.Select(s => s.Key))}.");
                if (!CapturePreset.Heights.Contains(c.Height)) wrong($"content.Height is {string.Join(", ", CapturePreset.Heights)}.");
                if (!CapturePreset.Rates.Contains(c.Rate)) wrong($"content.Rate is {string.Join(", ", CapturePreset.Rates)}.");
                if (!CapturePreset.SoundRates.Contains(c.SoundKbit)) wrong($"content.SoundKbit is {string.Join(", ", CapturePreset.SoundRates)}.");
                if (c.VideoMbit is not (>= CapturePreset.LeastMbit and <= CapturePreset.MostMbit)) wrong($"content.VideoMbit goes from {CapturePreset.LeastMbit} to {CapturePreset.MostMbit}.");
                if (c.IsStream && c.Codec == CaptureCodec.Hevc) wrong("a Stream takes only the Codec H264.");
                if (c.Server.Length > 0 && Controls.Rendering.StreamTarget.Check(c.Server) is null) wrong("content.Server starts with rtmp:// or rtmps://, and has a path after the host.");
                if (c.SaveIn.Length > 0 && !Path.IsPathFullyQualified(c.SaveIn)) wrong("content.SaveIn is a full path.");
            },
        },
        new ListKind<StageLayout>
        {
            Key = "stage-layout", Stored = ContentKind.StageLayout, Items = () => StageLayout.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = l => l.Detail,
            Help = "What a stage screen shows: slides, clock, timer, notes", Live = l => ShownOn(ScreenGroup.Stage, l.Name),
            Rules =
            [
                "Objects are on a frame of 1920×1080, the bottom one first, as on a slide. The frame stretches to the shape of the screen.",
                $"The words of a Text object can have these live parts: {string.Join(", ", LiveParts.All.Select(p => $"{p.Text} ({p.Name})"))}, {{timer:Name}} for one timer, {{clock:HH:mm:ss}} for a clock with its own format, and {{recording:Name}} for one capture.",
                "An object of the Kind Live shows a picture. Source is slide, next, or screen: and the key of a screen (get setting screens). An object of a prop can be Live too, and one of a slide with a screen.",
                GroupsHelp,
                "Show says when an object is on the screens: Always, HasWords (its live parts have something to say), TimerRuns or Captures. ShowFor is the name of one timer or capture.",
            ],
            Check = (l, wrong) => { if (l.Objects.Any(o => o.Kind != CanvasKind.Group && (o.W < 1 || o.H < 1))) wrong("each object needs a W and an H above 0."); },
        },
        new ListKind<Look>
        {
            Key = "layer-set", Stored = ContentKind.LayerSet, Items = () => LookCatalog.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = l => string.Join(", ", l.Shows),
            Help = "Which layers one audience screen shows", Live = l => ShownOn(ScreenGroup.Audience, l.Name),
            Rules = ["Shows has the keys of the built-in layers: msg, props, ann, slide, media. Hides has the keys of the layers of the user that do not show; one that is in neither shows.", "Theme is \"Theme/Slide\": on this screen the words of every slide take its style and place, and its other objects come along. \"Theme\" alone gives each slide the theme slide that is for it. Leave it empty for the look of each slide. It goes before LowerThird.", "LowerThird true puts the words of a slide on one plate at the bottom, and props at the bottom go above it.", "Masks has the name of a mask for the key of a layer. See the kind mask, and get setting layers for the keys."],
            Check = (l, wrong) => { if (l.Theme.Length > 0 && !ThemeCatalog.Exists(l.Theme)) wrong($"content.Theme: no theme and no theme slide has the name \"{l.Theme}\"."); if (l.Hides.FirstOrDefault(h => Live.Layers.All(x => x.Key != h || !x.IsCustom)) is { } hidden) wrong($"content.Hides: \"{hidden}\" is not a layer of the user. See get setting layers."); if (l.Shows.Except(VisualLayers).FirstOrDefault() is { } key) wrong($"content.Shows: \"{key}\" is not one of {string.Join(", ", VisualLayers)}."); if (l.Masks.Keys.FirstOrDefault(k => Live.Layers.FirstOrDefault(x => x.Key == k) is not { IsVisual: true }) is { } layer) wrong($"content.Masks: no layer that shows has the key \"{layer}\"."); },
        },
        new ListKind<LookPreset>
        {
            Key = "look", Order = 6, Stored = ContentKind.Look, Items = () => LookPresets.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = l => l.Describe(Live.ScreensIn(ScreenGroup.Audience)),
            Help = "The layer set of each audience screen, switched as one", Live = l => Live.LiveLook == l && AnyOn && Live.AudienceOn ? "It is the look on the screens now." : null,
            Rules = ["Layers has a layer set for the key of each audience screen. See get setting screens for the keys."],
            Changed = (l, was) => { if (was) Live.ApplyLook(l.Name); },
        },
        new ListKind<ClearGroup>
        {
            Key = "clear-group", Stored = ContentKind.ClearGroup, Items = () => Live.ClearGroups, Remove = Live.RemoveClearGroup, Detail = g => string.Join(", ", g.Keys),
            Help = "A button that clears some layers", Rules = ["Keys has the keys of layers. See get setting layers.", "Glyph is one character of the font Segoe Fluent Icons."],
            Check = (g, wrong) => { if (g.Keys.FirstOrDefault(k => Live.Layers.All(l => l.Key != k)) is { } key) wrong($"content.Keys: no layer has the key \"{key}\"."); if (g.Glyph.Length != 1) wrong("content.Glyph is one character."); },
        },
        new ListKind<ShowTimer>
        {
            Key = "timer", Stored = ContentKind.Timer, Items = () => Live.Timers, Remove = Live.RemoveTimer, Detail = t => $"{t.Kind}, {(t.Kind == TimerKind.CountdownTo ? t.TargetText : t.Text)}",
            Help = "A countdown, a countdown to a time of day, or a count up", Live = t => t.IsRunning ? "It runs now." : null, Changed = (t, _) => t.Edited(),
            Rules = ["Kind is Countdown, CountdownTo or Elapsed. Duration and CueAt are seconds. Target is a time of day, such as 09:30:00.", "Shows is a word on where the timer is seen, such as Stage."],
            Check = (t, wrong) => { if (t.Duration < 0 || t.CueAt < 0) wrong("Duration and CueAt are 0 or more."); if (t.Kind == TimerKind.Countdown && t.Duration <= 0) wrong("a Countdown needs a Duration above 0."); if (t.Target < TimeSpan.Zero || t.Target >= TimeSpan.FromDays(1)) wrong("content.Target is a time of day."); },
        },
        new ListKind<ShowMessage>
        {
            Key = "message", Order = 6, Stored = ContentKind.Message, Items = () => Live.Messages, Remove = Live.RemoveMessage, Detail = m => m.Template, Hidden = [],
            Help = "A text on the messages layer, with fields to fill in", Live = m => m.IsShowing ? "It is on the screens." : null,
            Rules = ["Template can have {Field} for a value, {timer:Name} for a timer and {var:name} for a macro variable.", "Fields follows the template: a field that the template does not have goes.", "AutoHide is in seconds; 0 keeps the message until it is hidden.",
                "Theme is the path of a theme slide, such as Notices/Countdown, and the message then has its style and place. Empty is a small line at the top left."],
            Check = (m, wrong) => { if (m.AutoHide < 0) wrong("content.AutoHide is 0 or more."); if (m.Theme.Length > 0 && ThemeCatalog.Matches(m.Theme)) wrong("content.Theme is the path of one theme slide, such as Notices/Countdown."); m.SetTemplate(m.Template); },
            Changed = (m, _) => { if (m.IsShowing) Live.RefreshMessage(m); else m.Render(Live.TimerText); },
        },
        new ListKind<AudioPlaylist>
        {
            Key = "audio-playlist", Order = 6, Stored = ContentKind.AudioPlaylist, Items = () => Live.Playlists, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = l => $"{l.Tracks.Count} tracks",
            Help = "Songs of the audio bin that play one after another", Live = l => Live.PlayingList == l ? "It plays now." : null,
            Rules = ["Tracks has the names of audio items, in order. LoopChoices says for a name whether it plays again at its end."],
        },
        new ListKind<Macro>
        {
            Key = "macro", Order = 7, Stored = ContentKind.Macro, Items = () => Live.Macros, Remove = m => MacroCommands.Delete(m), Detail = m => m.Summary, Hidden = ["RunsWhenShowOpens"],
            Help = "Steps that run as one: play, clear, looks, timers, logic and script", Live = m => m.IsRunning ? "It runs now." : null, Changed = MacroChanged,
            Rules =
            [
                "Each step has a $type: cue, clear, clearGroup, message, timer, input, prop, stage, look, lock, goto, wait, waitMedia, layer, output, capture, midi, if, else, end, repeat, set, script, macro, waitUntil or stopMacro. IsEnabled false turns a step off, with all steps of its block for an if or a repeat; Note is a text for the operator.",
                "An if or a repeat needs an end after its steps. See describe live for the functions that script, if and repeat can use.",
                "Triggers start a macro by themselves. Kind is ClockTime (Value \"8:50 AM\"), TimerEnds, MediaEnds (a layer key), ItemLive, GroupLive, ShowOpens, LookLive (a look, or empty for each one), VariableChanges (the name of a variable) or Midi (a signal, as in the setting midi). IsEnabled false turns one off. A ClockTime can have Days, such as [\"Sunday\"]; without them it is every day.",
                "WhenRunning says what happens when something starts the macro while it runs: Restart, Ignore or Both.",
                "A goto step takes a slide of Item, or of the live item when Item is empty. Pick is First, Number (with Number), Group or Label (with Name), or Next or Previous, which use no Item.",
                "A waitUntil step waits until Condition is true, for at most Limit seconds (0 is no limit). AtLimit is GoOn or StopMacro. A macro step with Wait true waits until the other macro ends. A stopMacro step without Macro stops all other macros.",
                "A midi step sends one message: Message is Press (a note on and off), NoteOn, NoteOff, Control or Program, with Number, Value and Channel, or Bytes with Data in hexadecimal. Output is the name of a device, or empty for all that are on in the setting midi.",
                "A timer step can set what the timer counts: Length is seconds, and Until is a time of day such as 10:30:00. An input step turns an audio input on or off.",
                "Shortcut is the key that runs the macro, such as Ctrl+Alt+1 or F9, or empty. The setting shortcuts has the keys of commands. Collections names the groups of macros on the Show page.",
            ],
            Check = CheckMacro,
        },
        new ListKind<SlideGroup>
        {
            Key = "group", Order = 2, Stored = ContentKind.Group, Items = () => GroupCatalog.All, Remove = ContentLists.Delete, Detail = g => ContentJson.ColorOf(g.Color),
            Help = "A slide group with its color, such as Verse 1",
            Rules =
            [
                "A slide uses a group when its Group is the name of it. A new name or a new color here reaches every slide that uses it.",
                "A Group that is not in this list is one of that presentation only, with the GroupColor of its slides.",
                "A group that is deleted leaves its slides their Group and their color.",
                "Shortcut is one letter or digit that goes to the group in the live item. When it is empty, each item picks a free one. The HotKey of a slide goes before it.",
            ],
            Check = (g, wrong) =>
            {
                if (Shortcuts.Problem(g.Shortcut, g) is { } key) wrong($"content.Shortcut: {key}.");
                if (g.Name.Contains('[') || g.Name.Contains(']')) wrong("a group's name has no [ or ], because set-text writes a group as [Name].");
                if (GroupCatalog.All.Find(x => x.Id == g.Id) is { } now && now.Name != g.Name && AppLibrary.HasBoth(now, g.Name) is { } both) wrong($"{both} uses {now.Name} and has a group \"{g.Name}\" too, so the two would become one.");
            },
        },
        new ListKind<SlideTag>
        {
            Key = "label", Order = 2, Stored = ContentKind.Label, Items = () => LabelCatalog.All, Remove = ContentLists.Delete, Detail = l => ContentJson.ColorOf(l.Color),
            Help = "A slide label with its color, such as Key change",
            Rules = ["A slide uses a label when its SlideLabel is the name of it. A new name or a new color here reaches every slide that uses it.", "A label that is deleted leaves its words on the slides, without the color."],
        },
        Presentation,
        new PlaylistKind
        {
            Key = "playlist", Order = 8, Help = "A service, or a template for one: which presentations, in which order",
            Rules =
            [
                "Date is the local time of the service, such as 2026-12-27T09:00:00. A template has IsTemplate true and no date.",
                "An item needs a Title or a Presentation id. The title can be of a presentation that the same apply makes.",
                "Arrangement is the name of the arrangement that this service plays. Leave it out for the one that the song marks.",
                "SongFolder is the folder of the music group of the service. A song that has versions then comes in the version of that folder when somebody adds it. To change it here does not change the items.",
            ],
        },
        new SettingKind { Key = "setting", Order = 9, CanCreate = false, CanDelete = false, Help = "The screens, the layer stack, transitions, audio and other choices" },
        new ListKind<Shader>
        {
            Key = "shader", Order = 1, Stored = ContentKind.Shader, NamedAs = s => s.Use == ShaderUse.Background ? ContentKind.MediaCue : ContentKind.Shader,
            Items = () => ShaderCatalog.All, Remove = ContentLists.Delete, Keep = ContentLists.Kept, Detail = s => s.Note.Length > 0 ? $"{s.Use}. {s.Note}" : $"{s.Use}",
            Help = "A background, a filter, a transition or a shape material of your own that the graphics card draws from code, or a preset of filters",
            Live = s => s.Use == ShaderUse.Background && Live.Layers.Any(l => l.IsOn && (Live.CueOn(l.Key)?.Source == s.Name || l.IsShader && l.Content == s.Name)) ? "It is on the screens." : null,
            Changed = (s, _) => ContentLists.Publish(s), Withdrawn = ContentLists.Publish,
            Rules =
            [
                "Use is Background, Filter, Transition or Shape, and cannot change later. A Filter, a Transition and a Shape have their code in Code.",
                "A preset is a Filter with Filters in place of Code. Its name then works as the name of a filter, on objects and on media items.",
                "A Background is in the media bin. Its Layers are objects as on a slide, on a frame of 1920×1080, the bottom one first: Kind Shader with Code, Text, Media, Shape, or Filter, which changes all that is below it. Each object can have Filters, an Opacity and a Blend (Normal, Add, Screen, Multiply, Overlay or SoftLight). Filters of the Background itself work on all its layers.",
                $"A Shape object has a Form ({string.Join(", ", Enum.GetNames<ShapeForm>())}), with Points (3 to 24) for a Polygon, Star or Flower and Depth (0 to 1) for how deep or thick it is. Material is the name of an effect with the Use Shape, such as Glass, and Values are for its inputs. Without a Material it has its Fill.",
                $"Fills of an object lie over its Fill or its Material, the lowest one first. TextFills lie over the TextColor of words, and StrokeFills over the StrokeColor of a border. A fill is {{\"Kind\": \"Color\", \"Color\": \"#80FF0000\"}}, {{\"Kind\": \"Linear\", \"Angle\": 90, \"Stops\": [{{\"At\": 0, \"Color\": \"#FFFFFFFF\"}}, {{\"At\": 1, \"Color\": \"#FF4C8DF6\"}}]}}, Radial with X, Y, Reach and Stops, or a Name of something: Picture with the name of a media item and a Scale ({string.Join(", ", Enum.GetNames<PictureScale>())}), Shader with a background, or Material with a shape material that only boxes and shapes can have. Each one has Opacity and Blend. To see only the fills, make the color below them clear, such as #00FFFFFF.",
                $"Words have a Weight from 1 to 999 (0 is by Bold), Italic, Underline, Strike, a FontWidth from 1 to 9, a List ({string.Join(", ", Enum.GetNames<TextList>())}), a ParagraphSpacing, and Features with OpenType names such as \"tnum\". Marks give some of the words another look: {{\"Start\": 0, \"Length\": 5, \"Color\": \"#FFFACC15\", \"Weight\": 700, \"Italic\": true, \"Underline\": true, \"Strike\": true, \"Size\": 1.3}}. Start counts the letters of Text, with a line break as one.",
                "A border has a StrokeWidth, a StrokePlace (Usual, Inside, Center or Outside), and StrokeDash and StrokeGap for dashes. The code of shapes draws no dashes: only words, a Box and an Ellipse have them.",
                "A Text layer can have {words} for the words of the live slide, {title} for its presentation and {timer:Name}.",
                "Each number in Values can change by itself. Write a text in its place: \"0.2 to 1 with time 4\" goes there and back in 4 seconds, \"0 to 1 with loop 10\" starts again each 10 seconds, \"0.3 to 0.8 with sound\" follows how loud it is, \"0 to 1 with timer Countdown\" follows that timer, and \"0 to 1 with live 1.5\" goes there one time in the 1.5 seconds after the slide goes live. This works in Values of an object, a fill and a filter, and not in a transition.",
                "Filters is a list of {\"Name\": \"Blur\", \"Values\": {\"Radius\": 20}}. See the kind effect for the backgrounds, filters, transitions and shape materials of the app, with their inputs and code. A media item has Filters too.",
                "Use a background with cue media, with Shader on a slide, or with an object of the Kind Shader that has its name in Shader and its own Values.",
                ShaderCode.Help,
            ],
        },
        new EffectKind { Key = "effect", CanCreate = false, CanDelete = false, Help = "The backgrounds, filters, transitions and shape materials that every library has", Rules = ["The name is Background/Aurora, Filter/Blur, Transition/Push or Shape/Glass here. Content uses only the part after the /.", "To make a media item from a background of the app, apply a shader with the Use Background and one layer of the Kind Shader, with the code of the effect in Code."] },
    ];

    public static Kind Of(string word)
    {
        var key = word.Trim().ToLowerInvariant().Replace('_', '-').Replace(' ', '-');
        // "themes" and "services" are what a person says.
        return All.FirstOrDefault(k => k.Key == key || k.Key.Replace("-", "") == key || k.Key + "s" == key || k.Key == "playlist" && (key is "service" or "services"))
            ?? throw CommandException.NotFound($"There is no kind \"{word}\". The kinds are {string.Join(", ", All.Select(k => k.Key))}.");
    }

    public static Kind Of(ContentKind kind) => All.First(k => k.Key == WordFor(kind));

    public static string WordFor(ContentKind kind) => kind switch
    {
        ContentKind.StageLayout => "stage-layout", ContentKind.LayerSet => "layer-set", ContentKind.ClearGroup => "clear-group", ContentKind.AudioPlaylist => "audio-playlist", ContentKind.MediaCue => "media", ContentKind.AudioInput => "audio-input",
        _ => kind.ToString().ToLowerInvariant(),
    };

    static void CheckMacro(Macro m, Action<string> wrong)
    {
        if (m.Reindent() is { } structure) wrong($"content.Steps: {structure}.");
        for (int i = 0; i < m.Steps.Count; i++)
        {
            if (SetupChecks.ProblemOf(m.Steps[i]) is { } problem) wrong($"content.Steps[{i}]: {problem}.");
        }
        for (int i = 0; i < m.Triggers.Count; i++)
        {
            if (m.Triggers[i] is { Kind: TriggerKind.Midi, Value.Length: > 0 } t && Midi.ProblemOf(t.Value) is { } problem) wrong($"content.Triggers[{i}]: {problem}.");
        }
        if (Shortcuts.Problem(m.Shortcut, m) is { } inUse) wrong($"content.Shortcut: {inUse}.");
    }

    static void MacroChanged(Macro m, bool was)
    {
        foreach (var c in m.Collections.Where(c => !Live.MacroCollections.Contains(c)).ToList()) Live.MacroCollections.Add(c);
        m.Touch();
        MacroEdits.Renew(m);
    }

    /// <summary>New ids for a copy of content, the same new one in each place. Two items must never share the id of a part.</summary>
    public static JsonObject NewIds(JsonObject json)
    {
        var ids = new HashSet<string>();
        Collect(json);
        if (ids.Count == 0) return json;
        var text = json.ToJsonString();
        foreach (var id in ids) text = text.Replace(id, Guid.CreateVersion7().ToString(), StringComparison.OrdinalIgnoreCase);
        return (JsonObject)Json.Parse(text)!;

        void Collect(JsonNode? n)
        {
            if (n is JsonArray a) foreach (var x in a) Collect(x);
            if (n is not JsonObject o) return;
            foreach (var (name, v) in o) if (name.Equals("Id", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(v?.ToString(), out _)) ids.Add(v!.ToString()); else Collect(v);
        }
    }
}
