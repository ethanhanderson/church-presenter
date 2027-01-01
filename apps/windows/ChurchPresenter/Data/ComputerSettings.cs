using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>
/// The settings that belong to this computer and not to a workspace: the displays, the sound devices, the MIDI devices, the remote control, the
/// color mode and the width of the live column. All workspaces of the computer share them, so a new one shows on the same projector at once. They
/// are in one file in the home of the workspaces. Each library keeps a copy, which counts on a computer that has no such file yet.
///
/// A library that is opened by its folder, as a test does, neither reads nor changes the file. The stream keys are in Windows, by the id of the
/// stream, so a stream of one workspace has no key in another one. UI thread.
/// </summary>
static class ComputerSettings
{
    static readonly string[] Keys = ["app", "outputs", "audio", "mididevices", "remote"];
    const string Screens = "outputs";

    static string FileName => Path.Combine(Workspaces.Home, "computer.json");
    static bool _on;
    static readonly Dictionary<string, string> _saved = [];
    /// <summary>The rows that are in the file as they are. They come each second, and most of the time none is new.</summary>
    static readonly Dictionary<string, string> _seen = [];

    /// <summary>True when this computer was set up in some workspace, so a new one needs no questions about it.</summary>
    public static bool AreSet => File.Exists(FileName);

    /// <summary>Nothing of the library that opens next counts before <see cref="Over"/>.</summary>
    public static void Close() { _on = false; _saved.Clear(); _seen.Clear(); }

    /// <summary>The settings of a library, with those of this computer in their place.</summary>
    public static IReadOnlyDictionary<string, string> Over(IReadOnlyDictionary<string, string> rows, LibraryPaths paths)
    {
        Close();
        if (!paths.IsListed) return rows;
        _on = true;
        var all = new Dictionary<string, string>(rows);
        if (Workspaces.ReadObject(FileName) is not { } file) return all;
        foreach (var key in Keys)
        {
            if (file[key] is not { } here) continue;
            _saved[key] = here.ToJsonString();
            try
            {
                all[key] = key != Screens || Read(_saved[key]) is not { } computer ? _saved[key]
                    // The library has screens that no other workspace has. Those keep their own displays.
                    : ContentJson.Write(computer with { Outputs = Shown(Read(rows.GetValueOrDefault(key))?.Outputs, computer.Outputs), Arrangements = With(Read(rows.GetValueOrDefault(key))?.Arrangements, computer.Arrangements) });
            }
            catch (JsonException) { } // A damaged part leaves the one of the library.
        }
        return all;
    }

    static ComputerScreens? Read(string? json)
    {
        try { return json is null ? null : ContentJson.Read<ComputerScreens>(json); } catch (Exception e) when (e is JsonException or NotSupportedException) { return null; }
    }

    static Dictionary<string, T> With<T>(Dictionary<string, T>? under, Dictionary<string, T>? over)
    {
        var all = new Dictionary<string, T>(under ?? []);
        foreach (var (key, value) in over ?? []) all[key] = value;
        return all;
    }

    /// <summary>The outputs of both. Ensures: a display is on one screen only, as everywhere in the app; what is in <paramref name="over"/> keeps it.</summary>
    static Dictionary<string, ScreenOutput[]> Shown(Dictionary<string, ScreenOutput[]>? under, Dictionary<string, ScreenOutput[]>? over)
    {
        var taken = (over ?? []).Values.SelectMany(o => o).Where(o => o.Kind == OutputKind.Display).Select(o => o.Display).ToHashSet();
        return With((under ?? []).ToDictionary(p => p.Key, p => p.Value.Where(o => o.Kind != OutputKind.Display || !taken.Contains(o.Display)).ToArray()), over);
    }

    /// <summary>Writes what is different from the file. An error of the disk is no loss: the library has the setting too, and the next look tries it again.</summary>
    public static void Keep(IReadOnlyList<StoredSetting> rows)
    {
        if (!_on) return;
        var changed = new Dictionary<string, string>();
        var fresh = rows.Where(r => Keys.Contains(r.Key) && _seen.GetValueOrDefault(r.Key) != r.Json).ToList();
        foreach (var r in fresh)
        {
            var json = JsonNode.Parse(r.Key == Screens ? Shared(r.Json) : r.Json)!.ToJsonString();
            if (_saved.GetValueOrDefault(r.Key) != json) changed[r.Key] = json;
        }
        try
        {
            if (changed.Count > 0) Write(changed);
            foreach (var r in fresh) _seen[r.Key] = r.Json;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static void Write(Dictionary<string, string> changed)
    {
        var file = Workspaces.ReadObject(FileName) ?? [];
        foreach (var (key, json) in changed) file[key] = JsonNode.Parse(json);
        Directory.CreateDirectory(Workspaces.Home);
        Workspaces.WriteWhole(FileName, file.ToJsonString());
        foreach (var (key, json) in changed) _saved[key] = json;
    }

    /// <summary>
    /// The displays of the screens here, next to those of screens that only another workspace has. A screen with no display is in it too, with an empty
    /// list, so that a display that was taken away does not come back from the copy in another library.
    /// </summary>
    static string Shared(string json)
    {
        var (own, file) = (Read(json)!, Read(_saved.GetValueOrDefault(Screens)));
        var outputs = Shown(file?.Outputs, LiveState.Current.Screens.ToDictionary(s => s.Key, s => own.Outputs.GetValueOrDefault(s.Key) ?? []));
        var places = With(file?.Arrangements, LiveState.Current.Screens.ToDictionary(s => s.Key, s => own.Arrangements?.GetValueOrDefault(s.Key) ?? new Arrangement()));
        return ContentJson.Write(own with { Outputs = Sorted(outputs), Arrangements = Sorted(places) });
    }

    static Dictionary<string, T> Sorted<T>(Dictionary<string, T> of) => of.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value);
}
