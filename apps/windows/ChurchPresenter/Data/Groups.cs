using System.Text.RegularExpressions;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>A name with a color that slides carry: a group or a label. The library keeps both kinds in the order that lists show them.</summary>
public abstract class SlideMark : Observable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "";
    Color _color = GroupPalette.Slate;
    public string Name { get => _name; set => Set(ref _name, value); }
    public Color Color { get => _color; set => Set(ref _color, value); }
    /// <summary>Whether a key can go to it, and what the list shows for that key.</summary>
    public virtual bool TakesKey => false;
    public virtual string KeyText => "";
    public override string ToString() => Name;
}

/// <summary>
/// A slide group of the library, such as "Verse 1". Slides, arrangements and macros name their group; a slide that names one of
/// these follows its new name and its new color. A name that is not in the library is a group of that presentation only.
/// </summary>
public sealed class SlideGroup : SlideMark
{
    string _key = "";
    /// <summary>The letter or digit that goes to the group in the live item; empty for the one that the item gives it.</summary>
    public string Shortcut { get => _key; set { if (Set(ref _key, value)) Raise(nameof(KeyText)); } }
    public override bool TakesKey => true;
    public override string KeyText => $"Key: {(Shortcut.Length > 0 ? Shortcut : "auto")}";
}

/// <summary>A slide label of the library, such as "Key change". A slide shows its label in this color.</summary>
public sealed class SlideTag : SlideMark;

/// <summary>The groups of the library, in the order that lists show them.</summary>
public static partial class GroupCatalog
{
    public static List<SlideGroup> All { get; } = [];

    public static SlideGroup? Find(string name) => All.Find(g => g.Name == name);

    /// <summary>The name of a group without its number: "Verse" for "Verse 2".</summary>
    public static string Family(string name) => name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') is { Length: > 0 } family && family != name ? family.TrimEnd() : name;

    /// <summary>True for the group of a passage, whose name is its reference.</summary>
    public static bool IsReference(string name) => Reference().IsMatch(name);

    /// <summary>The names that an item can take a group from: its own, then the others of the library.</summary>
    public static List<string> Choices(ServiceItem item) => SongEdit.Groups(item).Union(All.Select(g => g.Name)).ToList();

    /// <summary>The color that a new slide of a group gets.</summary>
    public static Color ColorOf(string name) => Find(name)?.Color ?? GroupPalette.Slate;

    /// <summary>The groups that a new library has.</summary>
    public static List<SlideGroup> Samples() =>
    [
        G("Intro", GroupPalette.Slate), G("Verse 1", GroupPalette.Blue), G("Verse 2", GroupPalette.Sage), G("Verse 3", GroupPalette.Teal), G("Verse 4", GroupPalette.Plum),
        G("Verse 5", GroupPalette.Blue), G("Verse 6", GroupPalette.Sage), G("Pre-Chorus", GroupPalette.Teal), G("Chorus", GroupPalette.Ochre), G("Bridge", GroupPalette.Violet),
        G("Tag", GroupPalette.Plum), G("Interlude", GroupPalette.Slate), G("Ending", GroupPalette.Violet), G("Slide", GroupPalette.Slate),
    ];
    static SlideGroup G(string name, Color color) => new() { Name = name, Color = color };

    /// <summary>
    /// The groups and labels for a library from before it had them: the usual groups, and each name that its presentations use.
    /// A group has the color that most of its slides have. It uses no names of loaded content, so it can run on any thread.
    /// </summary>
    public static (List<SlideGroup> Groups, List<SlideTag> Labels) FromContent(IEnumerable<string> presentations)
    {
        var colors = new Dictionary<string, Dictionary<Color, int>>();
        var labels = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var json in presentations)
        {
            ServiceItem item;
            // A document that this version cannot read stays as it is, and the library says so when it opens.
            try { item = ContentLinks.ReadContent<ServiceItem>(json); } catch (Exception e) when (e is not OutOfMemoryException) { continue; }
            foreach (var s in item.Slides)
            {
                if (s.SlideLabel.Length > 0) labels.Add(s.SlideLabel);
                // A passage is no group that other presentations share: its name is its reference.
                if (item.Kind is ItemKind.Scripture || !item.HasWords || s.Group.Length == 0 || Reference().IsMatch(s.Group)) continue;
                if (!colors.TryGetValue(s.Group, out var used)) colors[s.Group] = used = [];
                used[s.GroupColor] = used.GetValueOrDefault(s.GroupColor) + 1;
            }
        }
        Color? Most(string name) => colors.TryGetValue(name, out var used) ? used.MaxBy(u => u.Value).Key : null;
        var groups = Samples();
        foreach (var g in groups) g.Color = Most(g.Name) ?? g.Color;
        groups.AddRange(colors.Keys.Except(groups.Select(g => g.Name)).Order(StringComparer.CurrentCultureIgnoreCase).Select(name => G(name, Most(name)!.Value)));
        return (groups, [.. labels.Select(name => new SlideTag { Name = name })]);
    }

    [GeneratedRegex(@"\d+:\d+")] private static partial Regex Reference();
}

/// <summary>The slide labels of the library, in the order that lists show them.</summary>
public static class LabelCatalog
{
    public static List<SlideTag> All { get; } = [];

    public static SlideTag? Find(string name) => All.Find(l => l.Name == name);

    /// <summary>The labels that a new library has.</summary>
    public static List<SlideTag> Samples() =>
    [
        new() { Name = "Key change", Color = GroupPalette.Ochre }, new() { Name = "Repeat", Color = GroupPalette.Blue }, new() { Name = "Hold", Color = GroupPalette.Violet },
        new() { Name = "Band only", Color = GroupPalette.Teal }, new() { Name = "Blank", Color = GroupPalette.Slate },
    ];
}

/// <summary>
/// The colors that the app offers for groups and labels. Each is muted (saturation about 40%, mid value), while a Windows accent
/// and the live red are vivid: a selection or live outline then stands apart from any card by saturation, whatever its hue.
/// None is red, so the live outline never matches a card.
/// </summary>
static class GroupPalette
{
    public static readonly Color Blue = C(0x5476a8), Ochre = C(0xa08445), Sage = C(0x4f8a6c), Violet = C(0x7b67a3),
        Teal = C(0x468a8a), Plum = C(0x8a5f86), Slate = C(0x66707e);

    /// <summary>In the order that new groups take them.</summary>
    public static readonly (string Name, Color Color)[] All =
        [("Blue", Blue), ("Ochre", Ochre), ("Sage", Sage), ("Violet", Violet), ("Teal", Teal), ("Plum", Plum), ("Slate", Slate)];

    /// <summary>The first color that is not used, for a new group.</summary>
    public static Color Next(IEnumerable<Color> used)
    {
        var taken = used.ToHashSet();
        return All.Select(p => (Color?)p.Color).FirstOrDefault(c => !taken.Contains(c!.Value)) ?? All[taken.Count % All.Length].Color;
    }

    static Color C(uint rgb) => Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
