using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>One picture of the gallery. The same effect can be in two groups, so a tile is not a record.</summary>
public sealed class EffectTile(Effect effect)
{
    public Effect Effect => effect;
    public string Name => effect.Name;
    /// <summary>What the effect does, or null, because an empty tooltip shows as an empty box.</summary>
    public string? Note => effect.Note.Length > 0 ? effect.Note : null;
    public override string ToString() => effect.Name;
}

public sealed partial class EffectGroup(string name, IEnumerable<EffectTile> tiles) : List<EffectTile>(tiles)
{
    public string Name => name;
    public override string ToString() => name;
}

/// <summary>The filters or the transitions to pick from. Ensures: Picked comes only from the user.</summary>
public sealed partial class EffectGallery : UserControl
{
    const string Every = "All", Favorites = "Favorites", Recent = "Recent";
    bool _filling;
    string _selected = "";

    public event Action<Effect>? Picked;

    public EffectGallery() => InitializeComponent();

    public ShaderUse Use { get; set; } = ShaderUse.Transition;

    /// <summary>The name of the effect that is in use.</summary>
    public string Selected { get => _selected; set { _selected = value; Mark(); } }

    /// <summary>Reads the catalog again. Call it when the gallery opens and after a change of the favorites.</summary>
    public void Fill()
    {
        _filling = true;
        var all = ShaderCatalog.Effects(Use);
        var names = new List<string> { Every, Favorites };
        if (Use == ShaderUse.Transition) names.Add(Recent);
        names.AddRange(Categories(all));
        var category = Category.SelectedItem as string ?? Every;
        if (Category.ItemsSource is not List<string> old || !old.SequenceEqual(names)) Category.ItemsSource = names;
        Category.SelectedItem = names.Contains(category) ? category : Every;
        _filling = false;
        Show(all);
    }

    /// <summary>The user's own ones come first, then the categories by name.</summary>
    static IEnumerable<string> Categories(IEnumerable<Effect> all) => all.Select(e => e.Category).Distinct().OrderBy(c => c != ShaderCatalog.Mine).ThenBy(c => c, StringComparer.CurrentCulture);

    void Show(IReadOnlyList<Effect> all)
    {
        var words = Search.Text.Trim();
        var category = Category.SelectedItem as string ?? Every;
        EffectGroup Group(string name, IEnumerable<Effect> effects) => new(name, effects.Where(e => words.Length == 0 || $"{e.Name} {e.Category}".Contains(words, StringComparison.CurrentCultureIgnoreCase)).Select(e => new EffectTile(e)));
        var groups = new List<EffectGroup>
        {
            Group(Favorites, all.Where(e => TransitionSettings.Favorites.Contains(e.Name))),
            Group(Recent, Use == ShaderUse.Transition ? TransitionSettings.Recent.Select(n => all.FirstOrDefault(e => e.Name == n)).OfType<Effect>() : []),
        };
        groups.AddRange(Categories(all).Select(c => Group(c, all.Where(e => e.Category == c))));
        // A search shows each effect one time.
        groups.RemoveAll(g => g.Count == 0 || (category == Every ? words.Length > 0 && g.Name is Favorites or Recent : g.Name != category));
        _filling = true;
        Groups.Source = groups;
        Tiles.ItemsSource = Groups.View;
        Nothing.Visibility = Ui.Vis(groups.Count == 0);
        _filling = false;
        Mark();
    }

    void Mark()
    {
        var tiles = (Groups.Source as List<EffectGroup>)?.SelectMany(g => g).ToList();
        if (tiles is null) return;
        _filling = true;
        Tiles.SelectedItem = Tiles.SelectedItem is EffectTile { Name: var now } && now == _selected ? Tiles.SelectedItem : tiles.FirstOrDefault(t => t.Name == _selected);
        _filling = false;
    }

    void OnSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) { if (!_filling) Show(ShaderCatalog.Effects(Use)); }
    void OnCategory(object sender, SelectionChangedEventArgs e) { if (!_filling) Show(ShaderCatalog.Effects(Use)); }

    void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || Tiles.SelectedItem is not EffectTile tile) return;
        _selected = tile.Name;
        Picked?.Invoke(tile.Effect);
    }
}
