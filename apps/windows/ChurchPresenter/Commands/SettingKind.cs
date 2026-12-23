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
    static readonly string[] Presets = ["Push", "Wipe", "Fade through black", "Zoom", "Flip"];

    sealed record AppPart(ElementTheme Theme = ElementTheme.Default);
    sealed record ShowPart(bool PlayThrough = false, bool Shuffle = false, ScriptureOptions? Scripture = null);
    sealed record ScreensPart(ScreenSetting[] Screens);
    sealed record LayerPart(string? Key = null, string? Name = null, LayerKind? Kind = null, string? Content = null, double Opacity = 1);
    sealed record LayersPart(LayerPart[] Layers);
    sealed record MacrosPart(string[] Collections);
    sealed record TransitionPart(TransitionKind Kind = TransitionKind.Dissolve, string Advanced = "Push", double Seconds = 0.2);
    sealed record TransitionsPart(TransitionPart Slides, TransitionPart Media);

    sealed record Part(string Key, string Help, Type Type, Func<object> Now, Func<object, object, Action<string>, object> Check, Action<object> Put);

    static LiveState Live => LiveState.Current;
    static readonly Part[] Parts =
    [
        new("screens", "Each screen: its layer set or stage layout (Look), and whether it is on (Enabled)", typeof(ScreensPart),
            () => new ScreensPart([.. Live.Screens.Select(s => new ScreenSetting(s.Key, s.Look, s.IsEnabled))]), CheckScreens, next =>
            {
                foreach (var s in ((ScreensPart)next).Screens) if (Live.Screens.FirstOrDefault(x => x.Key == s.Key) is { } screen) (screen.Look, screen.IsEnabled) = (s.Look, s.Enabled);
            }),
        new("layers", "The stack of layers, top first. Add a layer without a Key: Kind Text, Shader, Color or Video, and what it shows in Content. Leave out a layer of your own to remove it", typeof(LayersPart),
            () => new LayersPart([.. Live.Layers.Select(l => new LayerPart(l.Key, l.Name, l.Kind, l.IsCustom ? l.Content : null, l.Opacity))]), CheckLayers,
            next => Live.ArrangeLayers(((LayersPart)next).Layers.Select(l => new LayerSetting(l.Key!, l.Name!, l.Kind!.Value, l.Content ?? "", l.Opacity)).ToList())),
        new("transitions", $"How slides and media change. Kind is Cut, Dissolve or Advanced. Advanced is {string.Join(", ", Presets)}", typeof(TransitionsPart),
            () => new TransitionsPart(Transition("Slides"), Transition("Media")), CheckTransitions, next =>
            {
                var t = (TransitionsPart)next;
                TransitionControl.Restore(new Dictionary<string, TransitionSetting>(TransitionControl.All) { ["Slides"] = Stored(t.Slides), ["Media"] = Stored(t.Media) });
            }),
        new("macros", "The collections of macros on the Show page, in order", typeof(MacrosPart), () => new MacrosPart([.. Live.MacroCollections]), CheckCollections, next =>
        {
            var names = ((MacrosPart)next).Collections;
            Live.MacroCollections.Clear();
            foreach (var n in names) Live.MacroCollections.Add(n);
        }),
        new("audio", "The channels, the outputs with their device, volume, delay and routes, and the channel pair of each source", typeof(AudioSettings), () => LibrarySettings.Audio, CheckAudio, next => LibrarySettings.Apply((AudioSettings)next)),
        new("show", "How the audio bin plays on, and how a passage becomes slides", typeof(ShowPart), () => new ShowPart(Live.PlayThrough, Live.Shuffle, ScriptureOptions.Last), (next, _, wrong) =>
        {
            if (((ShowPart)next).Scripture is { VersesPerSlide: < 1 or > 3 }) wrong("content.Scripture.VersesPerSlide goes from 1 to 3");
            return next;
        }, next => { var s = (ShowPart)next; (Live.PlayThrough, Live.Shuffle, ScriptureOptions.Last) = (s.PlayThrough, s.Shuffle, s.Scripture ?? new()); }),
        new("app", "The theme of the app: Default follows Windows, or Light or Dark", typeof(AppPart), () => new AppPart(App.Theme), (next, _, _) => next, next => App.Theme = ((AppPart)next).Theme),
    ];

    static Part Of(string id) => Parts.First(p => p.Key == id);

    public override Type ContentType => typeof(object);
    public static Type TypeOf(string id) => Of(id).Type;
    public override IEnumerable<Listed> List() => Parts.Select(p => new Listed(p.Key, p.Key, "", p.Help));
    public override JsonObject Content(string id) => Json.Of(Of(id).Now());
    public override JsonObject? Info(string id)
    {
        if (id != "screens") return null;
        var info = Json.Object();
        foreach (var s in Live.Screens) info[s.Key] = $"{s.Name}, {s.Group}, {s.Device}";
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
        // To turn a screen on or off is a live action also when nothing is on it.
        if (next is ScreensPart s && s.Screens.Any(x => Live.Screens.First(y => y.Key == x.Key).IsEnabled != x.Enabled))
            change = new() { Kind = change.Kind, Id = change.Id, Name = change.Name, Verb = change.Verb, Redo = change.Redo, Undo = change.Undo, Differences = change.Differences, Notes = change.Notes, OnAir = "It turns a screen on or off.", IsLiveAction = true };
        if (next is LayersPart l) foreach (var v in l.Layers.Where(v => v.Kind == LayerKind.Video && v.Content is { Length: > 0 } && SourceCatalog.Find(v.Content) is null)) change.Notes.Add($"No media has the name \"{v.Content}\".");
        return change;
    }

    static object CheckScreens(object value, object before, Action<string> wrong)
    {
        var next = ((ScreensPart)value).Screens ?? [];
        foreach (var s in next)
        {
            if (Live.Screens.FirstOrDefault(x => x.Key == s.Key) is not { } screen) { wrong($"content.Screens: no screen has the key \"{s.Key}\". The keys are {string.Join(", ", Live.Screens.Select(x => x.Key))}"); continue; }
            if (!screen.LookOptions.Contains(s.Look)) wrong($"content.Screens[{s.Key}].Look: \"{s.Look}\" is not one of {string.Join(", ", screen.LookOptions)}");
        }
        if (next.Select(s => s.Key).Distinct().Count() < next.Length) wrong("content.Screens has a screen twice");
        // A screen that is left out stays as it is: the screens belong to the computer, so a document cannot remove one.
        return new ScreensPart([.. ((ScreensPart)before).Screens.Select(s => next.FirstOrDefault(n => n.Key == s.Key) ?? s)]);
    }

    static object CheckLayers(object value, object before, Action<string> wrong)
    {
        var next = ((LayersPart)value).Layers ?? [];
        var done = new List<LayerPart>();
        foreach (var l in next)
        {
            if (l.Opacity is < 0 or > 1) wrong($"content.Layers: Opacity goes from 0 to 1, not {l.Opacity}");
            var now = Live.Layers.FirstOrDefault(x => x.Key == l.Key);
            if (l.Key is not null && now is null) wrong($"content.Layers: no layer has the key \"{l.Key}\". Leave out the Key of a new layer");
            if (now is not null && done.Any(d => d.Key == l.Key)) wrong($"content.Layers has \"{l.Key}\" twice");
            if (now is not null && l.Kind is { } kind && kind != now.Kind) wrong($"content.Layers: the Kind of {now.Name} cannot change");
            if (now is { IsCustom: false }) { if (l.Name is { } n && n != now.Name || l.Content is { Length: > 0 }) wrong($"content.Layers: {now.Name} is a built-in layer, so only its place and its Opacity can change"); done.Add(l with { Name = now.Name, Kind = now.Kind, Content = null }); continue; }
            var type = now?.Kind ?? l.Kind ?? LayerKind.Messages;
            if (type < LayerKind.Text) wrong("content.Layers: a new layer needs a Kind: Text, Shader, Color or Video");
            var content = l.Content ?? now?.Content ?? type switch { LayerKind.Shader => ShaderCatalog.All[0].Name, LayerKind.Color => "#000000", LayerKind.Text => "Text", _ => "" };
            if (type == LayerKind.Shader && ShaderCatalog.Find(content) is null) wrong($"content.Layers: no shader has the name \"{content}\"");
            if (type == LayerKind.Color && !(content.Length == 7 && content[0] == '#' && content[1..].All(char.IsAsciiHexDigit))) wrong($"content.Layers: \"{content}\" is not a color. Write #RRGGBB");
            var name = (l.Name ?? now?.Name ?? $"{type} layer").Trim();
            if (name.Length == 0) wrong("content.Layers: a layer needs a Name");
            done.Add(new(l.Key ?? Live.FreeLayerKey(done.Select(d => d.Key!)), name, type, content, l.Opacity));
        }
        if (Live.Layers.FirstOrDefault(x => !x.IsCustom && done.All(d => d.Key != x.Key)) is { } gone) wrong($"content.Layers: the built-in layer {gone.Key} is missing. Only a layer of your own can go");
        // Audio draws nothing, so it is always last.
        return new LayersPart([.. done.OrderBy(d => d.Key == "audio")]);
    }

    static TransitionPart Transition(string layer) => TransitionControl.All.TryGetValue(layer, out var s) ? new((TransitionKind)Math.Clamp(s.Kind, 0, 2), s.Advanced, s.Seconds) : new();
    static TransitionSetting Stored(TransitionPart t) => new((int)t.Kind, t.Advanced, t.Seconds);

    static object CheckTransitions(object value, object before, Action<string> wrong)
    {
        var was = (TransitionsPart)before;
        var next = (TransitionsPart)value;
        next = new(next.Slides ?? was.Slides, next.Media ?? was.Media);
        foreach (var t in new[] { next.Slides, next.Media })
        {
            if (!Presets.Contains(t.Advanced)) wrong($"content: \"{t.Advanced}\" is not one of {string.Join(", ", Presets)}");
            if (t.Seconds is < 0 or > 3) wrong("content: Seconds goes from 0 to 3");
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
        foreach (var o in next.Outputs ?? [])
        {
            if (AudioSetup.Current.Outputs.FirstOrDefault(x => x.Key == o.Key) is not { } output) { wrong($"content.Outputs: no output has the key \"{o.Key}\""); continue; }
            if (output.Devices.All(d => d.Name != o.Device)) wrong($"content.Outputs[{o.Key}].Device: \"{o.Device}\" is not one of {string.Join(", ", output.Devices.Select(d => d.Name))}");
            if (o.Routes is null || o.Routes.Any(r => r.Split('>') is not [var a, var b] || !int.TryParse(a, out _) || !int.TryParse(b, out _))) wrong($"content.Outputs[{o.Key}].Routes: write each route as \"1>2\", from an app channel to a device channel");
        }
        return next with { Names = next.Names ?? was.Names, Pairs = next.Pairs ?? was.Pairs, Outputs = [.. was.Outputs.Select(o => (next.Outputs ?? []).FirstOrDefault(n => n.Key == o.Key) ?? o)] };
    }
}
