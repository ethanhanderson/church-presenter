using System.Text.Json.Serialization;

namespace ChurchPresenter.Data;

/// <summary>
/// A look: which visual layers a screen shows. Screens pick a look by name; a macro can change a screen's look live.
/// Audio is never drawn, so it is not part of a look. Settings › Looks edits the layers; the screens follow at once.
/// </summary>
public sealed class Look : IContent
{
    [JsonConstructor] public Look() { }
    public Look(string name, string note, params string[] shows) { Name = name; Note = note; foreach (var s in shows) Shows.Add(s); }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>The built-in visual layers that show, by key. The order has no meaning.</summary>
    [Stored] public SortedSet<string> Shows { get; } = new(StringComparer.Ordinal);
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
    /// <summary>
    /// The words of a slide come as one plate at the bottom, and props at the bottom stay above it. The stream uses it: text over a camera.
    /// </summary>
    [SkipUsual(false)] public bool LowerThird { get; set; }
    /// <summary>Layer key → the name of the mask that cuts the layer on this screen. A layer that is not here has none.</summary>
    [Stored, SkipEmpty] public Dictionary<string, string> Masks { get; } = [];
    /// <summary>The layers of the user that do not show, by key. A layer that is added later shows, because nobody hid it.</summary>
    [Stored, SkipEmpty] public SortedSet<string> Hides { get; } = new(StringComparer.Ordinal);
    /// <summary>
    /// The theme that the slides take on this screen; empty for the look that each slide has. "Theme" gives each slide the theme slide that is for it, and
    /// "Theme/Slide" gives all of them this one. So a stream can have small words at the bottom while the room has large ones. It goes before <see cref="LowerThird"/>.
    /// </summary>
    [SkipEmpty] public string Theme { get; set; } = "";
    static readonly string[] BuiltIn = ["msg", "props", "ann", "slide", "media"];
    /// <summary>Audio always plays, and what is only for the stage never shows here.</summary>
    public bool ShowsLayer(string key) => key == "audio" || key != "stage" && (BuiltIn.Contains(key) ? Shows.Contains(key) : !Hides.Contains(key));
    public void Set(string key, bool show)
    {
        if (BuiltIn.Contains(key)) { if (show) Shows.Add(key); else Shows.Remove(key); }
        else if (show) Hides.Remove(key); else Hides.Add(key);
    }
}

public static class LookCatalog
{
    public static readonly List<Look> All = [];

    /// <summary>The layer sets a new library starts with.</summary>
    public static List<Look> Samples() =>
    [
        new("Full", "Every visual layer", "msg", "props", "ann", "slide", "media"),
        new("Lyrics only", "Text on black", "slide"),
        new("Lower third", "Text over camera, for the stream", "msg", "props", "slide") { LowerThird = true },
        new("Announcements only", "Loops between services", "ann", "media"),
        new("Clean feed", "Media without text", "media"),
    ];

    static readonly Look Everything = new("Full", "Every visual layer", "msg", "props", "ann", "slide", "media");
    /// <summary>The layer set with this name. A screen whose set is gone shows every layer, so it does not go blank.</summary>
    public static Look Find(string name) => All.FirstOrDefault(l => l.Name == name) ?? Everything;

    /// <summary>The layers a look hides; the clear bar marks them for the previewed screen.</summary>
    public static string[] Hides(string look) => Find(look) is var set ? [.. new[] { "msg", "props", "ann", "slide", "media" }.Where(k => !set.ShowsLayer(k)), .. set.Hides] : [];
}

/// <summary>
/// A look: the layer set for each audience screen, switched as one. ProPresenter calls this a look preset; the title
/// bar shows the live one by name. A screen the look does not name keeps its layer set.
/// </summary>
public sealed class LookPreset : IContent
{
    [JsonConstructor] public LookPreset() { }
    public LookPreset(string name, string note, Dictionary<string, string> layers) { Name = name; Note = note; foreach (var (k, v) in layers) Layers[k] = v; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
    /// <summary>Screen key → layer set name (see <see cref="LookCatalog"/>).</summary>
    [Stored] public Dictionary<string, string> Layers { get; } = [];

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
    public static readonly System.Collections.ObjectModel.ObservableCollection<LookPreset> All = [];

    /// <summary>The looks a new library starts with. Default matches the screens as they start, so the title bar names a look from the first frame.</summary>
    public static List<LookPreset> Samples() =>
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
