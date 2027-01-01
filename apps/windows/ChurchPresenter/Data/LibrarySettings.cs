using System.Text.Json;
using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;

namespace ChurchPresenter.Data;

public sealed record LayerSetting(string Key, string Name, LayerKind Kind, string Content, double Opacity, LayerArea? Area = null, [property: SkipEmpty] PictureBlend Blend = PictureBlend.Normal, [property: SkipUsual(false)] bool Fills = false, [property: SkipEmpty] Transition? Transition = null);
/// <summary>What a screen is for. A library from before screens could be added has only the first three.</summary>
sealed record ScreenSetting(string Key, string Look, bool Enabled, string? Name = null, ScreenGroup Group = ScreenGroup.Audience, string[]? OldNames = null, string Background = "#000000");
/// <summary>
/// Where each screen shows on this computer, by the key of the screen. It has a row of its own, because another computer with the
/// same library has other displays: a sync must leave this row out.
/// </summary>
sealed record ComputerScreens(bool OnAtStart, Dictionary<string, ScreenOutput[]> Outputs, Dictionary<string, Arrangement>? Arrangements = null);
/// <summary>The MIDI devices of this computer. Another computer has other ones, as with <see cref="ComputerScreens"/>.</summary>
sealed record ComputerMidi(string[] Inputs, string[] Outputs);
/// <summary>The second folder for backups, on the computer that has it.</summary>
sealed record ComputerBackup(string Computer, string Folder);
/// <param name="Name">Only for an output that the user added.</param>
sealed record OutputSetting(string Key, string Device, double Volume = 100, double Delay = 0, bool On = true, string[]? Routes = null, string? Name = null);
/// <param name="Plays">The keys of the outputs of each source that does not play on Main alone.</param>
sealed record AudioSettings(int Channels, string[] Names, double Transition, OutputSetting[] Outputs, Dictionary<string, int> Pairs, Dictionary<string, string[]>? Plays = null);

/// <summary>
/// The choices that are not content: the screens, the layer stack, the audio setup, the transitions and what was open. Each
/// key is one row in the library. A row that cannot be read is left out, and its part starts with its default.
/// What is on the air is not here: the app always starts with nothing on the screens.
/// </summary>
static class LibrarySettings
{
    /// <summary>The transitions with a star and the last ones that were used.</summary>
    sealed record Gallery(string[] Favorites, string[] Recent);
    /// <param name="LiveShare">See <see cref="ShowSpace.LiveShare"/>.</param>
    sealed record AppSettings(ElementTheme Theme, double? LiveShare = null);
    /// <param name="LeftOut">See <see cref="LibraryFonts.LeftOut"/>.</param>
    sealed record FontSettings(string[] LeftOut);
    /// <summary>How the last song from text was made.</summary>
    sealed record SongSettings(int Lines, bool TitleSlide, Guid? Folder);
    sealed record ShowSettings(Guid Plan, bool PlayThrough, bool Shuffle, ScriptureOptions Scripture, string[] Passages, bool Continuous = false);
    /// <summary>The audio setup as it is now.</summary>
    public static AudioSettings Audio
    {
        get
        {
            var audio = AudioSetup.Current;
            return new(audio.ChannelCount, [.. audio.Channels.Select(c => c.Name)], audio.TransitionSeconds,
                [.. audio.Outputs.Select(o => new OutputSetting(o.Key, o.Device.Name, o.Volume, o.DelayMs, o.IsOn, [.. o.Routes.Order().Select(r => $"{r.App}>{r.Device}")], o.IsAdded ? o.Title : null))],
                audio.Pairs.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value),
                audio.Plays is { Count: > 0 } plays ? plays.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value.ToArray()) : null);
        }
    }

    /// <summary>Every setting as it is now.</summary>
    public static IEnumerable<StoredSetting> Read()
    {
        var live = LiveState.Current;
        StoredSetting Row(string key, object value) => new() { Key = key, Json = ContentJson.Write(value) };
        yield return Row("app", new AppSettings(App.Theme, ShowSpace.LiveShare));
        yield return Row("show", new ShowSettings(Plans.Current.Id, live.PlayThrough, live.Shuffle, ScriptureOptions.Last, [.. Scripture.Recent], live.Continuous));
        yield return Row("media", MediaSettings.Current);
        yield return Row("screens", live.ScreenStates.Select(s => new ScreenSetting(s.Key!, s.Look, s.Enabled, s.Name, s.Group, s.OldNames, s.Background)).ToArray());
        yield return Row("outputs", new ComputerScreens(live.ScreensOnAtStart, live.Screens.Where(s => s.Outputs.Count > 0).ToDictionary(s => s.Key, s => s.Outputs.ToArray()),
            live.Screens.Where(s => s.Arrangement != new Arrangement()).ToDictionary(s => s.Key, s => s.Arrangement)));
        yield return Row("layers", live.Layers.Select(l => new LayerSetting(l.Key, l.Name, l.Kind, l.TakesContent ? l.Content : "", l.Opacity, l.Area, l.Blend, l.Fills, l.Transition)).ToArray());
        yield return Row("macros", live.MacroCollections.ToArray());
        yield return Row("transitions", TransitionSettings.All.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value));
        yield return Row("audio", Audio);
        yield return Row("agents", AgentAccess.Now);
        yield return Row("remote", Remote.Now);
        yield return Row("shortcuts", Shortcuts.Changes.OrderBy(c => c.Key, StringComparer.Ordinal).ToDictionary(c => c.Key, c => c.Value));
        yield return Row("midi", Midi.Controls);
        yield return Row("mididevices", new ComputerMidi([.. Midi.Inputs], [.. Midi.Outputs]));
        yield return Row("backup", new ComputerBackup(Environment.MachineName, AppLibrary.BackupFolder));
        yield return Row("groups", "made"); // An update of the library sets this to "make": see AppLibrary.
        yield return Row("shaders", "made");
        yield return Row("setup", Setup.IsWaiting ? "wait" : "done");
        yield return Row("canvas", CanvasGuides.Now);
        yield return Row("songs", new SongSettings(SongStart.Last.Lines, SongStart.Last.TitleSlide, SongStart.Last.Folder));
        yield return Row("gallery", new Gallery([.. TransitionSettings.Favorites], [.. TransitionSettings.Recent]));
        yield return Row("fonts", new FontSettings([.. LibraryFonts.LeftOut.Order(StringComparer.OrdinalIgnoreCase)]));
    }

    /// <summary>
    /// Puts the stored settings back. Requires: the library's content is loaded. Returns the service that was open. Ensures: what has no row goes back to
    /// its start, except for the color mode, the width of the live column and the sound, which belong to the computer.
    /// </summary>
    public static Guid? Apply(IReadOnlyDictionary<string, string> rows)
    {
        var live = LiveState.Current;
        T? Get<T>(string key) where T : class
        {
            if (!rows.TryGetValue(key, out var json)) return null;
            try { return ContentJson.Read<T>(json); } catch (Exception e) when (e is JsonException or NotSupportedException) { return null; }
        }
        if (Get<AppSettings>("app") is { } app) { App.Theme = app.Theme; ShowSpace.Restore(app.LiveShare); }
        ApplyScreens(Get<ScreenSetting[]>("screens") ?? [], Get<ComputerScreens>("outputs") ?? new(true, []));
        if (Get<LayerSetting[]>("layers") is { } layers) live.RestoreLayers(layers);
        foreach (var name in Get<string[]>("macros") ?? []) live.MacroCollections.Add(name);
        TransitionSettings.Restore(Get<Dictionary<string, TransitionSetting>>("transitions") ?? []);
        TransitionSettings.Favorites.Clear(); TransitionSettings.Recent.Clear();
        SongStart.Last = Get<SongSettings>("songs") is { } songs ? new() { Lines = Math.Clamp(songs.Lines, 0, SongStart.MostLines), TitleSlide = songs.TitleSlide, Folder = songs.Folder } : new();
        if (Get<Gallery>("gallery") is { } gallery) { TransitionSettings.Favorites.AddRange(gallery.Favorites ?? []); TransitionSettings.Recent.AddRange(gallery.Recent ?? []); }
        LibraryFonts.LeftOut = new(Get<FontSettings>("fonts")?.LeftOut ?? [], StringComparer.OrdinalIgnoreCase);
        if (Get<AudioSettings>("audio") is { } a) Apply(a);
        MediaSettings.Current = Get<MediaSettings>("media") is { } media ? media with { Images = media.Images ?? new(), Videos = media.Videos ?? new() } : MediaSettings.Default;
        Shortcuts.Changes = Get<Dictionary<string, string>>("shortcuts") ?? [];
        Midi.SetControls(Get<MidiControl[]>("midi") ?? []);
        var devices = Get<ComputerMidi>("mididevices") ?? new([], []);
        Midi.SetDevices(devices.Inputs ?? [], devices.Outputs ?? []);
        // A library from before the setup has no row, and its user has made these choices long ago.
        Setup.IsWaiting = Get<string>("setup") == "wait";
        CanvasGuides.Now = Get<CanvasGuides.Setting>("canvas") ?? new(false, null);
        // A library that came from another PC names a folder of that PC.
        AppLibrary.SetBackupFolder(Get<ComputerBackup>("backup") is { Folder: { } folder } b && b.Computer == Environment.MachineName ? folder : "");
        AgentAccess.Now = Get<AgentAccess.Setting>("agents") ?? new(Edit: true, Live: false);
        Remote.Now = Get<Remote.Setting>("remote") ?? Remote.Usual;
        var show = Get<ShowSettings>("show") ?? new(default, false, false, new(), []);
        (live.PlayThrough, live.Shuffle, live.Continuous, ScriptureOptions.Last) = (show.PlayThrough, show.Shuffle, show.Continuous, show.Scripture ?? new());
        Scripture.Recent.Clear();
        foreach (var p in show.Passages ?? []) Scripture.Recent.Add(p);
        return rows.ContainsKey("show") ? show.Plan : null;
    }

    static void ApplyScreens(ScreenSetting[] rows, ComputerScreens here)
    {
        var live = LiveState.Current;
        live.ScreensOnAtStart = here.OnAtStart;
        // An old library knows only the built-in screens, so its rows change those. Else the rows are all the screens there are.
        var now = live.ScreenStates;
        var screens = rows.Length > 0 && rows.All(r => r.Name is not null)
            ? rows.Select(r => new ScreenState(r.Key, r.Name!, r.Group, r.Look, r.Enabled, r.OldNames, [], null, r.Background))
            : now.Select(s => rows.FirstOrDefault(r => r.Key == s.Key) is { } r ? s with { Look = r.Look, Enabled = r.Enabled } : s);
        live.SetScreens([.. screens.Select(s => s with { Enabled = s.Enabled && here.OnAtStart, Outputs = here.Outputs?.GetValueOrDefault(s.Key!) ?? [], Arrangement = here.Arrangements?.GetValueOrDefault(s.Key!) })]);
    }

    public static void Apply(AudioSettings a)
    {
        var audio = AudioSetup.Current;
        audio.ChannelCount = a.Channels;
        for (int i = 0; i < Math.Min(a.Names.Length, audio.Channels.Count); i++) audio.Channels[i].Name = a.Names[i];
        audio.TransitionSeconds = a.Transition;
        foreach (var gone in audio.Outputs.Where(o => o.IsAdded && a.Outputs.All(s => s.Key != o.Key)).ToList()) audio.Remove(gone);
        foreach (var s in a.Outputs)
        {
            if (s.Name is { } name && audio.Outputs.FirstOrDefault(o => o.Key == s.Key) is var own)
            {
                own ??= audio.Add(name, AudioDevice.None, s.Key);
                if (own.Title != name) own.Title = audio.FreeName(name, own);
            }
            if (audio.Outputs.FirstOrDefault(o => o.Key == s.Key) is not { } o) continue;
            o.Want(s.Device, (s.Routes ?? []).Select(r => int.TryParse(r.Split('>')[^1], out var to) ? to : 0).DefaultIfEmpty().Max());
            (o.Volume, o.DelayMs, o.IsOn) = (s.Volume, s.Delay, s.On);
            o.ClearRoutes();
            foreach (var r in s.Routes ?? [])
                if (r.Split('>') is [var from, var to] && int.TryParse(from, out var app) && int.TryParse(to, out var dev)) o.SetRoute(app, dev, true);
        }
        audio.RestorePairs(a.Pairs);
        audio.RestorePlays(a.Plays);
    }
}
