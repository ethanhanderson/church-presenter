using System.Collections.ObjectModel;

namespace ChurchPresenter.Data;

/// <summary>
/// A named set of layers the operator clears with one button. Clear all is not a group: it is always there and always
/// means every unlocked layer. Groups are edited from the clear panel's right-click menu and in Settings.
/// </summary>
public sealed class ClearGroup : Observable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    string _glyph = ClearGroups.Glyphs[0];
    public string Glyph { get => _glyph; set => Set(ref _glyph, value); }
    /// <summary>Layer keys, in no order; the stack order decides how they show.</summary>
    [Stored] public ObservableCollection<string> Keys { get; } = [];
    bool _takesNew;
    /// <summary>When a layer is added later, it joins this group. "Everything but audio" wants every new visual layer.</summary>
    public bool TakesNewLayers { get => _takesNew; set => Set(ref _takesNew, value); }
}

public static class ClearGroups
{
    /// <summary>Icons an operator can give a group. Segoe Fluent glyphs, chosen to read at 16 px.</summary>
    public static readonly string[] Glyphs =
    [
        "\uE8D2", "\uE8BD", "\uECA5", "\uE8A5", "\uE714", "\uEC4F", "\uE789", "\uE706",
        "\uE790", "\uEB9F", "\uE734", "\uE8F2", "\uE81E", "\uE7C3", "\uE8B9", "\uE80F",
    ];

    /// <summary>A new, empty group with an icon no other group uses yet, so its button can be told apart at once.</summary>
    public static ClearGroup Create(LiveState live)
    {
        var used = live.ClearGroups.Select(g => g.Glyph).ToHashSet();
        return new ClearGroup { Name = "New group", Glyph = Glyphs.FirstOrDefault(g => !used.Contains(g)) ?? Glyphs[^1] };
    }

    /// <summary>The groups a new install starts with: the three the old Clear all menu had, kept as data now.</summary>
    public static IEnumerable<ClearGroup> Seed(IEnumerable<Layer> layers)
    {
        var all = layers.ToList();
        ClearGroup Make(string name, string glyph, Func<Layer, bool> which, bool takesNew = false)
        {
            var g = new ClearGroup { Name = name, Glyph = glyph, TakesNewLayers = takesNew };
            foreach (var l in all.Where(which)) g.Keys.Add(l.Key);
            return g;
        }
        yield return Make("Text", "\uE8D2", l => l.Kind is LayerKind.Slide or LayerKind.Messages or LayerKind.Text or LayerKind.Slides);
        yield return Make("Graphics", "\uEB9F", l => l.Kind is LayerKind.Props or LayerKind.Messages or LayerKind.Announcements);
        yield return Make("Everything but audio", "\uE7F4", l => l.Kind != LayerKind.Audio, takesNew: true);
    }
}
