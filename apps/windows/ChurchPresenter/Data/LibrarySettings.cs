using System.Text.Json;
using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;

namespace ChurchPresenter.Data;

public sealed record LayerSetting(string Key, string Name, LayerKind Kind, string Content, double Opacity);
sealed record ScreenSetting(string Key, string Look, bool Enabled);
sealed record OutputSetting(string Key, string Device, double Volume, double Delay, bool On, string[] Routes);
sealed record AudioSettings(int Channels, string[] Names, double Transition, OutputSetting[] Outputs, Dictionary<string, int> Pairs);

/// <summary>
/// The choices that are not content: the screens, the layer stack, the audio setup, the transitions and what was open. Each
/// key is one row in the library. A row that cannot be read is left out, and its part starts with its default.
/// What is on the air is not here: the app always starts with nothing on the screens.
/// </summary>
static class LibrarySettings
{
    sealed record AppSettings(ElementTheme Theme);
    sealed record ShowSettings(Guid Plan, bool PlayThrough, bool Shuffle, ScriptureOptions Scripture, string[] Passages);
    /// <summary>The audio setup as it is now.</summary>
    public static AudioSettings Audio
    {
        get
        {
            var audio = AudioSetup.Current;
            return new(audio.ChannelCount, [.. audio.Channels.Select(c => c.Name)], audio.TransitionSeconds,
                [.. audio.Outputs.Select(o => new OutputSetting(o.Key, o.Device.Name, o.Volume, o.DelayMs, o.IsOn, [.. o.Routes.Order().Select(r => $"{r.App}>{r.Device}")]))],
                audio.Pairs.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value));
        }
    }

    /// <summary>Every setting as it is now.</summary>
    public static IEnumerable<StoredSetting> Read()
    {
        var live = LiveState.Current;
        StoredSetting Row(string key, object value) => new() { Key = key, Json = ContentJson.Write(value) };
        yield return Row("app", new AppSettings(App.Theme));
        yield return Row("show", new ShowSettings(Plans.Current.Id, live.PlayThrough, live.Shuffle, ScriptureOptions.Last, [.. Scripture.Recent]));
        yield return Row("screens", live.Screens.Select(s => new ScreenSetting(s.Key, s.Look, s.IsEnabled)).ToArray());
        yield return Row("layers", live.Layers.Select(l => new LayerSetting(l.Key, l.Name, l.Kind, l.IsCustom ? l.Content : "", l.Opacity)).ToArray());
        yield return Row("macros", live.MacroCollections.ToArray());
        yield return Row("transitions", TransitionControl.All.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value));
        yield return Row("audio", Audio);
        yield return Row("agents", AgentAccess.Now);
    }

    /// <summary>Puts the stored settings back. Requires: the library's content is loaded. Returns the service that was open.</summary>
    public static Guid? Apply(IReadOnlyDictionary<string, string> rows)
    {
        var live = LiveState.Current;
        T? Get<T>(string key) where T : class
        {
            if (!rows.TryGetValue(key, out var json)) return null;
            try { return ContentJson.Read<T>(json); } catch (Exception e) when (e is JsonException or NotSupportedException) { return null; }
        }
        if (Get<AppSettings>("app") is { } app) App.Theme = app.Theme;
        foreach (var s in Get<ScreenSetting[]>("screens") ?? [])
            if (live.Screens.FirstOrDefault(x => x.Key == s.Key) is { } screen) { screen.Look = s.Look; screen.IsEnabled = s.Enabled; }
        if (Get<LayerSetting[]>("layers") is { } layers) live.RestoreLayers(layers);
        foreach (var name in Get<string[]>("macros") ?? []) live.MacroCollections.Add(name);
        TransitionControl.Restore(Get<Dictionary<string, TransitionSetting>>("transitions") ?? []);
        if (Get<AudioSettings>("audio") is { } a) Apply(a);
        AgentAccess.Now = Get<AgentAccess.Setting>("agents") ?? new(Edit: true, Live: false);
        if (Get<ShowSettings>("show") is not { } show) return null;
        (live.PlayThrough, live.Shuffle, ScriptureOptions.Last) = (show.PlayThrough, show.Shuffle, show.Scripture ?? new());
        Scripture.Recent.Clear();
        foreach (var p in show.Passages ?? []) Scripture.Recent.Add(p);
        return show.Plan;
    }

    public static void Apply(AudioSettings a)
    {
        var audio = AudioSetup.Current;
        audio.ChannelCount = a.Channels;
        for (int i = 0; i < Math.Min(a.Names.Length, audio.Channels.Count); i++) audio.Channels[i].Name = a.Names[i];
        audio.TransitionSeconds = a.Transition;
        foreach (var s in a.Outputs)
        {
            if (audio.Outputs.FirstOrDefault(o => o.Key == s.Key) is not { } o) continue;
            // A device that is not in this PC now leaves the output on the device it has.
            if (o.Devices.FirstOrDefault(d => d.Name == s.Device) is { } device) o.Device = device;
            (o.Volume, o.DelayMs, o.IsOn) = (s.Volume, s.Delay, s.On);
            o.ClearRoutes();
            foreach (var r in s.Routes)
                if (r.Split('>') is [var from, var to] && int.TryParse(from, out var app) && int.TryParse(to, out var dev)) o.SetRoute(app, dev, true);
        }
        audio.RestorePairs(a.Pairs);
    }
}
