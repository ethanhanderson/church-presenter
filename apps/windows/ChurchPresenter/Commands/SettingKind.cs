using System.Text.Json.Nodes;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;

namespace ChurchPresenter.Commands;

/// <summary>
/// The choices that are not content. Each part has a name in place of an id. The switches for agents are not here, so an agent
/// cannot give itself a permission.
/// </summary>
sealed class SettingKind : Kind
{
    enum TransitionKind { Cut, Dissolve, Advanced }

    sealed record AppPart(ElementTheme Theme = ElementTheme.Default);
    sealed record ShowPart(bool PlayThrough = false, bool Shuffle = false, bool Continuous = false, ScriptureOptions? Scripture = null);
    /// <summary>Name is what a display is called. The app fills it in, and an agent does not have to write it.</summary>
    sealed record OutputPart(OutputKind Kind = OutputKind.Display, string? Display = null, string? Name = null, Guid? Id = null, CornerPin? Corners = null, OutputColor? Color = null, int Bits = 8, OutputKey Key = OutputKey.None, int DelayMs = 0);
    sealed record ScreenPart(string? Key = null, string? Name = null, ScreenGroup? Group = null, string? Look = null, bool Enabled = false, OutputPart[]? Outputs = null, Arrangement? Arrangement = null, string? Background = null);
    sealed record ScreensPart(ScreenPart[] Screens, bool OnAtStart = true);
    sealed record LayerPart(string? Key = null, string? Name = null, LayerKind? Kind = null, string? Content = null, double Opacity = 1, LayerArea? Area = null, PictureBlend Blend = PictureBlend.Normal, bool Fills = false, Transition? Transition = null);
    sealed record LayersPart(LayerPart[] Layers);
    sealed record MacrosPart(string[] Collections);
    sealed record TransitionPart(TransitionKind Kind = TransitionKind.Dissolve, string Advanced = "Push", double Seconds = 0.2, ShaderValues? Values = null);
    sealed record TransitionsPart(TransitionPart Slides, TransitionPart Media);

    sealed record MidiPart(string[]? Inputs = null, string[]? Outputs = null, MidiControl[]? Controls = null);

    sealed record Part(string Key, string Help, Type Type, Func<object> Now, Func<object, object, Action<string>, object> Check, Action<object> Put);

    static LiveState Live => LiveState.Current;
    static readonly Part[] Parts =
    [
        new("screens", "The audience and stage screens. Look is a layer set, or a stage layout on a stage screen. Outputs says where the screen shows: Kind Display with the number, name or identity of a display in Display, or Kind Window for a rehearsal window. Add a screen without a Key; leave one out to remove it. Corners moves the corners of the picture on a display, as a part of its width and height, and Color sets Red, Green and Blue (0 to 1), Gamma and Black. Bits is 8, or 10 for softer gradients on a display that gets 10 bits from Windows. Arrangement says how the displays share the picture: Fit is Fill, Bars or Stretch; IsWide makes one large picture of the displays, with an Overlap of 0 to 0.5, in 1 to 4 Rows that the outputs fill from left to right and from the top down. OnAtStart false starts the app with every screen off", typeof(ScreensPart),
            ScreensNow, CheckScreens, next =>
            {
                var part = (ScreensPart)next;
                Live.ScreensOnAtStart = part.OnAtStart;
                Live.SetScreens([.. part.Screens.Select(s => new ScreenState(s.Key, s.Name!, s.Group!.Value, s.Look!, s.Enabled, Live.FindScreen(s.Key!)?.OldNames.ToArray(),
                    [.. s.Outputs!.Select(o => new ScreenOutput(o.Id!.Value, o.Kind, o.Display ?? "", o.Name ?? "", o.Corners, o.Color, Bits: o.Bits, Key: o.Key, DelayMs: o.DelayMs))], s.Arrangement, s.Background!))]);
            }),
        new("layers", "The stack of layers, top first. Add a layer without a Key: Kind Text, Shader, Color or Video, and what it shows in Content, or Kind Slides for the presentations that have its Key in OwnLayer. Leave out a layer of your own to remove it. Transition is the usual one of what comes on a layer of the Kind Announcements, Slides, Video or Shader; leave it out for the one of all slides or all media. Area puts a layer on a part of the screen: X, Y, Width and Height from 0 to 1. Leave it out for the whole screen. Blend is Normal, Add, Screen, Multiply, Overlay or SoftLight. A layer set has the mask of a layer", typeof(LayersPart),
            () => new LayersPart([.. Live.Layers.Select(l => new LayerPart(l.Key, l.Name, l.Kind, l.TakesContent ? l.Content : null, l.Opacity, l.Area, l.Blend, l.Fills, l.Transition))]), CheckLayers,
            next => Live.ArrangeLayers(((LayersPart)next).Layers.Select(l => new LayerSetting(l.Key!, l.Name!, l.Kind!.Value, l.Content ?? "", l.Opacity, l.Area, l.Blend, l.Fills, l.Transition)).ToList())),
        new("transitions", "How slides and media change when they have no Transition of their own. Slides is also for the media that a slide or a media card of a service brings; Media is for media that plays from the bin or a macro. Kind is Cut, Dissolve or Advanced. Advanced is the name of a transition, and Values sets its inputs: see the kind effect", typeof(TransitionsPart),
            () => new TransitionsPart(Transition("Slides"), Transition("Media")), CheckTransitions, next =>
            {
                var t = (TransitionsPart)next;
                TransitionSettings.Restore(new Dictionary<string, TransitionSetting>(TransitionSettings.All) { ["Slides"] = Stored(t.Slides), ["Media"] = Stored(t.Media) });
            }),
        new("macros", "The collections of macros on the Show page, in order", typeof(MacrosPart), () => new MacrosPart([.. Live.MacroCollections]), CheckCollections, next =>
        {
            var names = ((MacrosPart)next).Collections;
            Live.MacroCollections.Clear();
            foreach (var n in names) Live.MacroCollections.Add(n);
        }),
        new("audio", "The channels, the outputs with their device, volume, delay and routes, and the channel pair of each source. Main is the sound of the room, and preview is for the headphones of the operator. Add an output for another device without a Key: a Name and a Device. Leave out an output of your own to remove it, or leave out Outputs to keep all. Without Routes an output gets the usual ones. Plays has the keys of the outputs of each source that does not play on main alone, such as {\"media\": [\"main\", \"own-1a2b3c4d\"]}, and an empty list is no output. Only main plays on the Windows default while its device is gone; the others are silent", typeof(AudioSettings), () => LibrarySettings.Audio, CheckAudio, next => LibrarySettings.Apply((AudioSettings)next)),
        new("media", "How a new image or video starts in the bin, and whether a video in the foreground fades the audio bin out. Scale is Fill, Fit or Stretch. AtEnd is Hold, Loop, Stop or Next", typeof(MediaSettings), () => MediaSettings.Current, (next, _, wrong) =>
        {
            var m = (MediaSettings)next;
            m = m with { Images = m.Images ?? new(), Videos = m.Videos ?? new() };
            foreach (var (name, scale) in new[] { ("Images", m.Images.Scale), ("Videos", m.Videos.Scale) }) if (scale is not ("Fill" or "Fit" or "Stretch")) wrong($"content.{name}.Scale is Fill, Fit or Stretch");
            return m;
        }, next => MediaSettings.Current = (MediaSettings)next),
        new("show", "How the audio bin plays on, whether the service goes on by itself, and how a passage becomes slides. With Continuous, the next item starts when the video or the song of a media card ends; everything else waits for the operator", typeof(ShowPart), () => new ShowPart(Live.PlayThrough, Live.Shuffle, Live.Continuous, ScriptureOptions.Last), (next, _, wrong) =>
        {
            if (((ShowPart)next).Scripture is { VersesPerSlide: < 1 or > 3 }) wrong("content.Scripture.VersesPerSlide goes from 1 to 3");
            return next;
        }, next => { var s = (ShowPart)next; (Live.PlayThrough, Live.Shuffle, Live.Continuous, ScriptureOptions.Last) = (s.PlayThrough, s.Shuffle, s.Continuous, s.Scripture ?? new()); }),
        new("shortcuts", "The key of each command: Ctrl, Alt and Shift with a key, as Ctrl+Shift+K, or F1 to F24, PageUp or PageDown alone. An empty text is no key, and null is the key that the command starts with. A macro has its key in its Shortcut, and so does a group", typeof(Dictionary<string, string?>),
            () => Shortcuts.Commands.Where(c => !c.IsFixed).ToDictionary(c => c.Id, c => (string?)Shortcuts.KeyOf(c)), CheckShortcuts, next =>
                Shortcuts.Changes = Shortcuts.Commands.Where(c => !c.IsFixed && ((Dictionary<string, string?>)next)[c.Id] != c.Default).ToDictionary(c => c.Id, c => ((Dictionary<string, string?>)next)[c.Id]!)),
        new("midi", "The MIDI devices that this computer uses, by name, and the controls. Info lists the devices that are connected. Signal is a text such as \"Note 36, channel 10\" or \"Control 7, from Launchpad\"; the kinds are Note, Control and Program, and without a channel or a device it is every one. Does is the id of a command, or opacity: with the key of a layer, or volume: with the key of an audio output, which need a Control. To run a macro, give the macro a trigger of the Kind Midi", typeof(MidiPart),
            () => new MidiPart([.. Midi.Inputs], [.. Midi.Outputs], [.. Midi.Controls]), (next, was, wrong) =>
            {
                var (m, now) = ((MidiPart)next, (MidiPart)was);
                m = new(m.Inputs ?? now.Inputs, m.Outputs ?? now.Outputs, m.Controls ?? now.Controls);
                for (int i = 0; i < m.Controls!.Length; i++) if (Midi.Problem(m.Controls[i]) is { } problem) wrong($"content.Controls[{i}]: {problem}");
                return m with { Controls = [.. m.Controls.Select(c => c with { Signal = MidiSignal.Parse(c.Signal)!.ToString() })] };
            }, next => { var m = (MidiPart)next; Midi.SetControls(m.Controls!); Midi.SetDevices(m.Inputs!, m.Outputs!); }),
        new("app", "The theme of the app: Default follows Windows, or Light or Dark", typeof(AppPart), () => new AppPart(App.Theme), (next, _, _) => next, next => App.Theme = ((AppPart)next).Theme),
    ];

    static Part Of(string id) => Parts.First(p => p.Key == id);

    public override Type ContentType => typeof(object);
    public static Type TypeOf(string id) => Of(id).Type;
    public override IEnumerable<Listed> List() => Parts.Select(p => new Listed(p.Key, p.Key, "", p.Help));
    public override JsonObject Content(string id) => Json.Of(Of(id).Now());
    public override JsonObject? Info(string id)
    {
        if (id == "midi")
        {
            var found = Json.Object();
            found["devices"] = new JsonArray([.. (Midi.Devices ?? []).Select(d => (JsonNode)$"{d.Name}, {(d.IsInput ? "input" : "output")}{(d.IsOpen ? ", open" : d.Problem.Length > 0 && Midi.IsChosen(d.Name, d.IsInput) ? ", could not be opened" : "")}")]);
            if (Midi.Missing.Select(d => d.Name).Distinct().ToList() is { Count: > 0 } gone) found["notConnected"] = string.Join(", ", gone);
            return found;
        }
        if (id != "screens") return null;
        var info = Json.Object();
        info["displays"] = new JsonArray([.. Displays.All.Select(d => (JsonNode)$"{d.Label}{(d.IsPrimary ? ", the main display" : "")}{(Live.ScreenOn(d.Id) is { } s ? $", shows {s.Name}" : "")}")]);
        if (Live.Screens.Where(s => s.MissingDisplays.Length > 0).ToList() is { Count: > 0 } missing) info["notConnected"] = string.Join(", ", missing.Select(s => $"{s.Name}: {s.MissingDisplays}"));
        return info;
    }
    public override string? OnAir(string id) => id switch
    {
        "screens" or "layers" when Kinds.AnyOn => "Something is on the screens now.",
        "audio" or "show" when Live.L("audio").IsOn => "Audio plays now.",
        _ => null,
    };

    public override Change Prepare(Document doc, Batch batch)
    {
        var now = Target(doc, batch)!;
        if (doc.Name is { } name && name != now.Name) throw CommandException.Invalid($"{doc.Where}: a setting keeps its name.");
        if (doc.Folder is { Length: > 0 }) throw CommandException.Invalid($"{doc.Where}: a setting is in no folder.");
        // A screen or a layer that has a key has its name in the content, so the check for a name in the content is not for these.
        var part = Of(now.Id);
        var before = part.Now();
        var next = part.Check(Parse(Json.Merge(Content(now.Id), doc.Content), part.Type, doc.Where), before, problem => throw CommandException.Invalid($"{doc.Where}: {problem}."));
        // A layer that goes also leaves its clear groups.
        var groups = Live.ClearGroups.Select(g => (g, g.Keys.ToList())).ToList();
        void Back()
        {
            part.Put(before);
            if (now.Id != "layers") return;
            foreach (var (g, keys) in groups) { if (g.Keys.SequenceEqual(keys)) continue; g.Keys.Clear(); foreach (var k in keys) g.Keys.Add(k); }
            Live.NotifyClearGroups();
        }
        var change = Change(doc, now, now.Id, now.Name, "", Json.Of(next), () => part.Put(next), Back, OnAir(now.Id));
        // A change of where a screen that is on shows is a live action also when nothing is on it.
        if (next is ScreensPart s && ChangesScreens((ScreensPart)before, s))
            change = new() { Kind = change.Kind, Id = change.Id, Name = change.Name, Verb = change.Verb, Redo = change.Redo, Undo = change.Undo, Differences = change.Differences, Notes = change.Notes, OnAir = "It turns a screen on or off, or changes where it shows.", IsLiveAction = true };
        if (next is LayersPart l) foreach (var v in l.Layers.Where(v => v.Kind == LayerKind.Video && v.Content is { Length: > 0 } && SourceCatalog.Find(v.Content) is null)) change.Notes.Add($"No media has the name \"{v.Content}\".");
        return change;
    }

    static ScreensPart ScreensNow() => new([.. Live.Screens.Select(s => new ScreenPart(s.Key, s.Name, s.Group, s.Look, s.IsEnabled,
        [.. s.Outputs.Select(o => new OutputPart(o.Kind, o.Kind == OutputKind.Display ? o.Display : null, o.Kind == OutputKind.Display ? o.Connected?.Name ?? o.DisplayName : null, o.Id, o.Corners, o.Color, o.Bits, o.Key, o.DelayMs))], s.Arrangement, s.Background))], Live.ScreensOnAtStart);

    static object CheckScreens(object value, object before, Action<string> wrong)
    {
        var was = (ScreensPart)before;
        var next = ((ScreensPart)value).Screens ?? [];
        if (next.Length == 0) wrong("content.Screens needs at least one screen");
        var keys = was.Screens.Select(s => s.Key!).ToHashSet();
        var done = new List<ScreenPart>();
        foreach (var s in next)
        {
            var now = was.Screens.FirstOrDefault(x => x.Key == s.Key && s.Key is not null);
            if (s.Key is not null && now is null) wrong($"content.Screens: no screen has the key \"{s.Key}\". The keys are {string.Join(", ", keys)}. Leave out the Key of a new screen");
            if (done.Any(d => d.Key == s.Key && s.Key is not null)) wrong("content.Screens has a screen twice");
            var name = (s.Name ?? now?.Name ?? "").Trim();
            if (name.Length == 0) wrong("content.Screens: a screen needs a Name");
            if (done.Any(d => d.Name!.Equals(name, StringComparison.OrdinalIgnoreCase))) wrong($"content.Screens: two screens have the name \"{name}\"");
            if (now is not null && s.Group is { } g && g != now.Group) wrong($"content.Screens[{s.Key}].Group cannot change. Add a new screen");
            if ((s.Group ?? now?.Group) is not { } group) { wrong($"content.Screens: the new screen \"{name}\" needs a Group: Audience or Stage"); continue; }
            var looks = group == ScreenGroup.Stage ? StageLayout.All.Select(l => l.Name).ToArray() : [.. LookCatalog.All.Select(l => l.Name)];
            var look = s.Look ?? now?.Look ?? looks.FirstOrDefault() ?? "";
            // The look of now can be one that was deleted. That is no reason to refuse another change.
            if (!looks.Contains(look) && look != now?.Look) wrong($"content.Screens[{name}].Look: \"{look}\" is not one of {string.Join(", ", looks)}");
            var arrangement = s.Arrangement ?? now?.Arrangement ?? new();
            if (arrangement.Rows is < 1 or > Arrangement.MaxRows) wrong($"content.Screens[{name}].Arrangement: Rows goes from 1 to {Arrangement.MaxRows}");
            if (arrangement is not { Overlap: >= 0 and <= Arrangement.MaxOverlap, Curve: >= Arrangement.MinCurve and <= Arrangement.MaxCurve }) wrong($"content.Screens[{name}].Arrangement: Overlap goes from 0 to {Arrangement.MaxOverlap} and Curve from {Arrangement.MinCurve} to {Arrangement.MaxCurve}");
            var background = (s.Background ?? now?.Background ?? "#000000").ToUpperInvariant();
            if (!(background.Length == 7 && background[0] == '#' && background[1..].All(char.IsAsciiHexDigit))) wrong($"content.Screens[{name}].Background: \"{background}\" is not a color. Write #RRGGBB");
            var outputs = new List<OutputPart>();
            foreach (var o in s.Outputs ?? now?.Outputs ?? [])
            {
                var old = now?.Outputs!.FirstOrDefault(x => x.Id == o.Id && o.Id is not null);
                if (o.Corners is { IsValid: false }) wrong($"content.Screens[{name}].Outputs: a corner moves at most {CornerPin.In} to the middle and {CornerPin.Out} away from it");
                if (o.Color is { IsValid: false }) wrong($"content.Screens[{name}].Outputs: Red, Green and Blue go from 0 to 1, Gamma from {OutputColor.MinGamma} to {OutputColor.MaxGamma} and Black from 0 to {OutputColor.MaxBlack}");
                if (!ScreenOutput.Depths.Contains(o.Bits)) wrong($"content.Screens[{name}].Outputs: Bits is {string.Join(" or ", ScreenOutput.Depths)}");
                if (o.DelayMs is < 0 or > ScreenOutput.MaxDelay) wrong($"content.Screens[{name}].Outputs: DelayMs goes from 0 to {ScreenOutput.MaxDelay}");
                if (o.Kind == OutputKind.Window) { outputs.Add(new(o.Kind, null, null, old?.Id ?? Guid.CreateVersion7(), Bits: o.Bits, Key: o.Key, DelayMs: o.DelayMs)); continue; }
                var display = Displays.Match(o.Display ?? "");
                // A display that is not connected stays, and waits. A new one has to be there.
                var known = display is null ? now?.Outputs!.FirstOrDefault(x => x.Kind == OutputKind.Display && x.Display == o.Display) : null;
                if (display is null && known is null) { wrong($"content.Screens[{name}].Outputs: no display is \"{o.Display}\". The displays are {string.Join(", ", Displays.All.Select(d => d.Label))}"); continue; }
                var id = display?.Id ?? known!.Display!;
                if (done.SelectMany(d => d.Outputs!.Select(x => (x, d.Name))).Concat(outputs.Select(x => (x, (string?)name))).FirstOrDefault(x => x.x.Display == id) is { x: not null } two) wrong($"content.Screens: {display?.Label ?? known!.Name} is in two outputs, of {two.Item2} and {name}. A display shows one screen");
                // Without an Id it is the output that has this display now, so its window stays open.
                old ??= now?.Outputs!.FirstOrDefault(x => x.Display == id);
                outputs.Add(new(o.Kind, id, display?.Name ?? known!.Name, old?.Id ?? Guid.CreateVersion7(), o.Corners, o.Color, o.Bits, o.Key, o.DelayMs));
            }
            done.Add(new(s.Key ?? LiveState.FreeScreenKey(), name, group, look, s.Enabled, [.. outputs], arrangement, background));
        }
        return new ScreensPart([.. done], ((ScreensPart)value).OnAtStart);
    }

    /// <summary>Whether this opens, closes or moves a picture on a display or in a window, also when the picture is black.</summary>
    static bool ChangesScreens(ScreensPart was, ScreensPart next)
    {
        static HashSet<string> On(ScreensPart p) => [.. p.Screens.Where(s => s.Enabled).SelectMany(s => s.Outputs!.Select(o => $"{s.Key} {o}").Append($"{s.Key} {s.Arrangement} {s.Background}"))];
        return !On(was).SetEquals(On(next));
    }

    static object CheckShortcuts(object value, object before, Action<string> wrong)
    {
        // A name is found in any case, as the property names of the other settings are.
        var given = new Dictionary<string, string?>((Dictionary<string, string?>)value, StringComparer.OrdinalIgnoreCase);
        foreach (var id in given.Keys)
            if (Shortcuts.Commands.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is not { } c) wrong($"content: there is no command \"{id}\". The commands are {string.Join(", ", Shortcuts.Commands.Where(x => !x.IsFixed).Select(x => x.Id))}");
            else if (c.IsFixed) wrong($"content.{c.Id}: this key cannot change");
        string KeyOf(AppCommand c) => given.GetValueOrDefault(c.Id) ?? c.Default;
        var next = Shortcuts.Commands.Where(c => !c.IsFixed).ToList();
        foreach (var c in next) if (Shortcuts.Problem(KeyOf(c), c, KeyOf) is { } problem) wrong($"content.{c.Id}: {problem}");
        return next.ToDictionary(c => c.Id, c => (string?)KeyOf(c));
    }

    static object CheckLayers(object value, object before, Action<string> wrong)
    {
        var next = ((LayersPart)value).Layers ?? [];
        var done = new List<LayerPart>();
        foreach (var l in next)
        {
            if (l.Opacity is < 0 or > 1) wrong($"content.Layers: Opacity goes from 0 to 1, not {l.Opacity}");
            if (l.Area is { IsValid: false }) wrong($"content.Layers[{l.Key ?? l.Name}].Area: X, Y, Width and Height are parts of the screen from 0 to 1. The area must be on the screen, and at least {LayerArea.Least} wide and high");
            var now = Live.Layers.FirstOrDefault(x => x.Key == l.Key);
            if (now is { IsVisual: false } && (l.Area is not null || l.Blend != PictureBlend.Normal)) wrong($"content.Layers: {now.Name} has no picture, so it has no Area and no Blend");
            if (l.Key is not null && now is null) wrong($"content.Layers: no layer has the key \"{l.Key}\". Leave out the Key of a new layer");
            if (now is not null && done.Any(d => d.Key == l.Key)) wrong($"content.Layers has \"{l.Key}\" twice");
            if (now is not null && l.Kind is { } kind && kind != now.Kind) wrong($"content.Layers: the Kind of {now.Name} cannot change");
            if (l.Transition is not null && (now?.HasTransition ?? l.Kind is LayerKind.Slides or LayerKind.Video or LayerKind.Shader) == false) wrong($"content.Layers: {now?.Name ?? l.Name} has no usual Transition. Announcements, Slides, Video and Shader layers have one");
            if (l.Transition?.Problem is { } problem) wrong($"content.Layers[{l.Key ?? l.Name}].Transition: {problem}");
            if (now is { IsCustom: false }) { if (l.Name is { } n && n != now.Name || l.Content is { Length: > 0 }) wrong($"content.Layers: {now.Name} is a built-in layer, so only its order, Opacity, Area, Blend and Transition can change"); done.Add(l with { Name = now.Name, Kind = now.Kind, Content = null, Area = l.Area == new LayerArea() ? null : l.Area }); continue; }
            var type = now?.Kind ?? l.Kind ?? LayerKind.Messages;
            if (!Data.Layer.IsOwn(type)) wrong("content.Layers: a new layer needs a Kind: Text, Shader, Color, Video or Slides");
            if (type == LayerKind.Slides && l.Content is { Length: > 0 }) wrong("content.Layers: a Slides layer has no Content. A presentation goes there with the Destination Own and the Key of the layer in OwnLayer");
            var content = l.Content ?? now?.Content ?? type switch { LayerKind.Shader => ShaderCatalog.Backgrounds.FirstOrDefault()?.Name ?? "", LayerKind.Color => "#000000", LayerKind.Text => "Text", _ => "" };
            if (l.Fills && type != LayerKind.Video) wrong("content.Layers: only a Video layer has Fills");
            if (type == LayerKind.Shader && ShaderCatalog.Find(content) is null) wrong($"content.Layers: no shader has the name \"{content}\"");
            if (type == LayerKind.Color && !(content.Length == 7 && content[0] == '#' && content[1..].All(char.IsAsciiHexDigit))) wrong($"content.Layers: \"{content}\" is not a color. Write #RRGGBB");
            var name = (l.Name ?? now?.Name ?? $"{type} layer").Trim();
            if (name.Length == 0) wrong("content.Layers: a layer needs a Name");
            done.Add(new(l.Key ?? Live.FreeLayerKey(done.Select(d => d.Key!), type), name, type, type == LayerKind.Slides ? null : content, l.Opacity, l.Area == new LayerArea() ? null : l.Area, l.Blend, l.Fills, l.Transition));
        }
        if (Live.Layers.FirstOrDefault(x => !x.IsCustom && done.All(d => d.Key != x.Key)) is { } gone) wrong($"content.Layers: the built-in layer {gone.Key} is missing. Only a layer of your own can go");
        // The audio and the stage have no picture there, so they are always last.
        return new LayersPart([.. done.OrderBy(d => d.Key switch { "audio" => 1, "stage" => 2, _ => 0 })]);
    }

    static TransitionPart Transition(string layer) => TransitionSettings.All.TryGetValue(layer, out var s) ? new((TransitionKind)Math.Clamp(s.Kind, 0, 2), s.Advanced, s.Seconds, s.Values) : new();
    static TransitionSetting Stored(TransitionPart t) => new((int)t.Kind, t.Advanced, t.Seconds, t.Values);

    static object CheckTransitions(object value, object before, Action<string> wrong)
    {
        var was = (TransitionsPart)before;
        var next = (TransitionsPart)value;
        next = new(next.Slides ?? was.Slides, next.Media ?? was.Media);
        foreach (var t in new[] { next.Slides, next.Media })
        {
            if (new Transition(t.Advanced, t.Seconds, t.Values).Problem is { } problem) wrong($"content: {problem}. See list effect");
        }
        return next;
    }

    static object CheckCollections(object value, object before, Action<string> wrong)
    {
        var next = (((MacrosPart)value).Collections ?? []).Select(c => c.Trim()).ToArray();
        if (next.Any(c => c.Length == 0) || next.Distinct().Count() < next.Length) wrong("content.Collections needs a different name for each collection");
        if (Live.Macros.FirstOrDefault(m => m.Collections.Except(next).Any()) is { } user) wrong($"content.Collections: the macro {user.Name} is in \"{user.Collections.Except(next).First()}\". Change the macro first");
        return new MacrosPart(next);
    }

    static object CheckAudio(object value, object before, Action<string> wrong)
    {
        var (next, was) = ((AudioSettings)value, (AudioSettings)before);
        if (!AudioSetup.ChannelCounts.Contains(next.Channels)) wrong($"content.Channels is {string.Join(", ", AudioSetup.ChannelCounts)}");
        if (next.Transition is < 0 or > 10) wrong("content.Transition goes from 0 to 10 seconds");
        var own = new List<OutputSetting>();
        var known = new Dictionary<string, OutputSetting>();
        foreach (var o in next.Outputs ?? was.Outputs)
        {
            bool isNew = string.IsNullOrEmpty(o.Key);
            var output = isNew ? null : AudioSetup.Current.Outputs.FirstOrDefault(x => x.Key == o.Key);
            var where = $"content.Outputs[{(isNew ? o.Name : o.Key)}]";
            if (!isNew && output is null) { wrong($"content.Outputs: no output has the key \"{o.Key}\". Leave out the Key of a new one"); continue; }
            if (isNew && string.IsNullOrWhiteSpace(o.Name)) { wrong("content.Outputs: a new output needs a Name"); continue; }
            var devices = output?.Devices ?? AudioSetup.Current.Output("main").Devices.Where(d => d.IsConnected).ToArray();
            if (devices.FirstOrDefault(d => d.Name == o.Device) is not { } device) { wrong($"{where}.Device: \"{o.Device}\" is not one of {string.Join(", ", devices.Select(d => d.Name))}"); continue; }
            if (o.Volume is < 0 or > 100) wrong($"{where}.Volume goes from 0 to 100");
            if (o.Routes?.Any(r => r.Split('>') is not [var a, var b] || !int.TryParse(a, out _) || !int.TryParse(b, out _)) == true) wrong($"{where}.Routes: write each route as \"1>2\", from an app channel to a device channel");
            bool isOwn = output?.IsAdded ?? true;
            var done = o with
            {
                Key = isNew ? AudioOutput.NewKey() : o.Key, On = o.On || output?.CanTurnOff != true,
                Name = isOwn ? string.IsNullOrWhiteSpace(o.Name) ? output!.Title : o.Name.Trim() : null,
                Routes = o.Routes ?? [.. AudioOutput.Usual(isOwn, next.Channels, device.Channels).Select(r => $"{r.App}>{r.Device}")],
            };
            if (!known.TryAdd(done.Key, done)) wrong($"content.Outputs has the key \"{done.Key}\" twice");
            if (isOwn) own.Add(done);
        }
        if (own.GroupBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) wrong($"content.Outputs: two outputs have the name \"{twice.Key}\"");
        foreach (var (source, outputs) in next.Plays ?? [])
            if (outputs?.FirstOrDefault(k => k != "main" && own.All(o => o.Key != k)) is { } unknown) wrong($"content.Plays[{source}]: a source plays on main or on an output of your own, not on \"{unknown}\"");
        // The outputs of the app stay, also when the list leaves one out. The ones of the user come after main.
        var fixedOnes = was.Outputs.Where(o => o.Name is null).Select(o => known.GetValueOrDefault(o.Key) ?? o).ToList();
        return next with { Names = next.Names ?? was.Names, Pairs = next.Pairs ?? was.Pairs, Plays = next.Plays ?? was.Plays, Outputs = [fixedOnes[0], .. own, .. fixedOnes.Skip(1)] };
    }
}
