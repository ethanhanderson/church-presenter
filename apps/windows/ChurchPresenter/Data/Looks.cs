namespace ChurchPresenter.Data;

/// <summary>
/// A look: which visual layers a screen shows. Screens pick a look by name; a macro can change a screen's look live.
/// Audio is never drawn, so it is not part of a look. Settings › Layer sets edits the layers; the screens follow at once.
/// </summary>
public sealed class Look
{
    public Look(string name, string note, params string[] shows) { Name = name; Note = note; foreach (var s in shows) _shows.Add(s); }
    readonly HashSet<string> _shows = [];
    public string Name { get; set; }
    public string Note { get; set; }
    static readonly string[] BuiltIn = ["msg", "props", "ann", "slide", "media"];
    /// <summary>Audio always plays; a layer the operator added shows in every look.</summary>
    public bool ShowsLayer(string key) => key == "audio" || !BuiltIn.Contains(key) || _shows.Contains(key);
    public void Set(string key, bool show) { if (show) _shows.Add(key); else _shows.Remove(key); }
}

public static class LookCatalog
{
    public static readonly List<Look> All =
    [
        new("Full", "Every visual layer", "msg", "props", "ann", "slide", "media"),
        new("Lyrics only", "Text on black", "slide"),
        new("Lower third", "Text over camera, for the stream", "msg", "props", "slide"),
        new("Announcements only", "Loops between services", "ann", "media"),
        new("Clean feed", "Media without text", "media"),
    ];

    public static Look Find(string name) => All.FirstOrDefault(l => l.Name == name) ?? All[0];

    /// <summary>The layers a look hides; the clear bar marks them for the previewed screen.</summary>
    public static string[] Hides(string look) => new[] { "msg", "props", "ann", "slide", "media" }.Where(k => !Find(look).ShowsLayer(k)).ToArray();
}

/// <summary>
/// A look: the layer set for each audience screen, switched as one. ProPresenter calls this a look preset; the title
/// bar shows the live one by name. A screen the look does not name keeps its layer set.
/// </summary>
public sealed class LookPreset(string name, string note, Dictionary<string, string> layers)
{
    public string Name { get; set; } = name;
    public string Note { get; set; } = note;
    /// <summary>Screen key → layer set name (see <see cref="LookCatalog"/>).</summary>
    public Dictionary<string, string> Layers { get; } = layers;

    /// <summary>True when every named screen that exists shows this look's layer set, and at least one exists.</summary>
    public bool IsLive(IEnumerable<Screen> audience)
    {
        int seen = 0;
        foreach (var s in audience)
        {
            if (!Layers.TryGetValue(s.Key, out var set)) continue;
            if (set != s.Look) return false;
            seen++;
        }
        return seen > 0;
    }

    /// <summary>"Main projectors: Full · Lobby: Lyrics only", for the screens that exist.</summary>
    public string Describe(IEnumerable<Screen> audience) =>
        string.Join(" · ", audience.Where(s => Layers.ContainsKey(s.Key)).Select(s => $"{s.Name}: {Layers[s.Key]}"));
}

public static class LookPresets
{
    /// <summary>Default matches the screens as they start, so the title bar names a look from the first frame.</summary>
    public static readonly System.Collections.ObjectModel.ObservableCollection<LookPreset> All =
    [
        new("Default", "Worship: full screens in the room, lyrics in the lobby, lower thirds on the stream",
            new() { ["main"] = "Full", ["lobby"] = "Lyrics only", ["stream"] = "Lower third", ["kids"] = "Full" }),
        new("Teaching", "Sermon: everything in the room and lobby, lower thirds on the stream",
            new() { ["main"] = "Full", ["lobby"] = "Full", ["stream"] = "Lower third", ["kids"] = "Lyrics only" }),
        new("Pre-service", "Before and after: announcement loops everywhere, a clean feed on the stream",
            new() { ["main"] = "Announcements only", ["lobby"] = "Announcements only", ["stream"] = "Clean feed", ["kids"] = "Announcements only" }),
        new("Media only", "Video and backgrounds with no text on any screen",
            new() { ["main"] = "Clean feed", ["lobby"] = "Clean feed", ["stream"] = "Clean feed", ["kids"] = "Clean feed" }),
    ];

    public static LookPreset? Find(string name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
    public static LookPreset? LiveFor(IEnumerable<Screen> audience) { var list = audience.ToList(); return All.FirstOrDefault(p => p.IsLive(list)); }
}
