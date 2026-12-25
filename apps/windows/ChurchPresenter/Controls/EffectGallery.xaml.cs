using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>One picture of the gallery. The same effect can be in two groups, so a tile is not a record.</summary>
/// <param name="background">The background of the library that the tile shows; null for an effect.</param>
public sealed class EffectTile(Effect effect, Shader? background = null) : Observable
{
    public Effect Effect => effect;
    public Shader? Background => background;
    public object Look => (object?)background ?? effect;
    public string Name => effect.Name;
    string? _slow;
    /// <summary>What to know about its speed on this graphics card, or null when it is fast enough or has no time yet.</summary>
    public string? Slow { get => _slow; private set { if (Set(ref _slow, value)) { Raise(nameof(Note)); Raise(nameof(IsSlow)); Raise(nameof(FullName)); } } }
    public bool IsSlow => _slow is not null;
    public string FullName => IsSlow ? $"{Name}, slow on this graphics card" : Name;
    /// <summary>What the effect does, or null, because an empty tooltip shows as an empty box.</summary>
    public string? Note => string.Join("\n\n", new[] { effect.Note, _slow }.Where(t => !string.IsNullOrEmpty(t))) is { Length: > 0 } note ? note : null;
    public void ReadSpeed() => Slow = ShaderSpeed.Note(background is null ? ShaderCatalog.CodesOf(effect) : ShaderCatalog.CodesOf(background));
    public override string ToString() => effect.Name;
}

public sealed partial class EffectGroup(string name, IEnumerable<EffectTile> tiles) : List<EffectTile>(tiles)
{
    public string Name => name;
    public override string ToString() => name;
}

/// <summary>The effects of one use to pick from. Ensures: Picked and OwnClicked come only from the user.</summary>
public sealed partial class EffectGallery : UserControl
{
    const string Every = "All", Favorites = "Favorites", Recent = "Recent", InLibrary = "In the library";
    bool _filling;
    string _selected = "";

    public event Action<EffectTile>? Picked;
    /// <summary>The user wants to write a new one.</summary>
    public event Action? OwnClicked;

    readonly DispatcherTimer _speeds;
    bool _hears;

    public EffectGallery()
    {
        InitializeComponent();
        _speeds = Ui.Pause(300, ReadSpeeds);
        Loaded += (_, _) => { if (!_hears) { _hears = true; ShaderSpeed.Changed += OnSpeed; } ReadSpeeds(); };
        Unloaded += (_, _) => { if (_hears) { _hears = false; ShaderSpeed.Changed -= OnSpeed; } _speeds.Stop(); };
    }

    // Many times come one after the other, on the thread of the check. The marks follow a few times each second.
    void OnSpeed() => DispatcherQueue.TryEnqueue(() => { if (_hears && !_speeds.IsEnabled) _speeds.Start(); });
    void ReadSpeeds() { if (_hears) foreach (var tile in (Groups.Source as List<EffectGroup>)?.SelectMany(g => g) ?? []) tile.ReadSpeed(); }

    public ShaderUse Use { get; set; } = ShaderUse.Transition;

    /// <summary>The text of the button that makes a new one; empty for no button.</summary>
    public string OwnText { get => Own.Content as string ?? ""; set { Own.Content = value; Own.Visibility = Ui.Has(value); } }

    /// <summary>Whether the backgrounds of the library show before those of the app.</summary>
    public bool ShowsLibrary { get; set; }

    /// <summary>The background or the preset that gets what the user picks. The gallery hides what would show it in itself.</summary>
    public Shader? Within { get; set; }

    /// <summary>The name of the effect that is in use.</summary>
    public string Selected { get => _selected; set { _selected = value; Mark(); } }

    /// <summary>Whether the last one that the user picked stays marked, because it is the one in use.</summary>
    public bool Keeps { get; set; }

    /// <summary>Reads the catalog again. Call it when the gallery opens and after a change of the favorites.</summary>
    public void Fill()
    {
        _filling = true;
        var all = All();
        var names = new List<string> { Every };
        if (Use == ShaderUse.Transition) names.AddRange(new[] { Favorites, Recent });
        names.AddRange(Categories(all));
        var category = Category.SelectedItem as string ?? Every;
        if (Category.ItemsSource is not List<string> old || !old.SequenceEqual(names)) Category.ItemsSource = names;
        Category.SelectedItem = names.Contains(category) ? category : Every;
        _filling = false;
        Show(all);
    }

    List<EffectTile> All()
    {
        var all = new List<EffectTile>();
        if (Use == ShaderUse.Shape) all.Add(new(ShaderCatalog.PlainShape));
        if (ShowsLibrary)
            all.AddRange(ShaderCatalog.Backgrounds.Where(b => Within is null || b != Within && !ShaderCatalog.IsLoop(Within.Name, b.Layers)).Select(b => new EffectTile(new(b.Name, b.Use, InLibrary, "", b.Note), b)));
        all.AddRange(ShaderCatalog.Effects(Use).Where(e => Within is not { Use: ShaderUse.Filter } preset || !ShaderCatalog.IsLoop(preset.Name, new[] { new FilterUse(e.Name) })).Select(e => new EffectTile(e)));
        return all;
    }

    /// <summary>What the user has comes first, then the categories by name.</summary>
    static IEnumerable<string> Categories(IEnumerable<EffectTile> all) => all.Select(e => e.Effect.Category).Distinct()
        .OrderBy(c => c switch { InLibrary or ShaderCatalog.Presets => 0, ShaderCatalog.Mine => 1, ShaderCatalog.Plain => 2, _ => 3 }).ThenBy(c => c, StringComparer.CurrentCulture);

    void Show(IReadOnlyList<EffectTile> all)
    {
        var words = Search.Text.Trim();
        var category = Category.SelectedItem as string ?? Every;
        bool Matches(EffectTile t) => words.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => $"{t.Name} {t.Effect.Category} {t.Effect.Note}".Contains(w, StringComparison.CurrentCultureIgnoreCase));
        EffectGroup Group(string name, IEnumerable<EffectTile> tiles) => new(name, tiles.Where(Matches));
        var groups = new List<EffectGroup>();
        if (Use == ShaderUse.Transition)
        {
            groups.Add(Group(Favorites, all.Where(e => TransitionSettings.Favorites.Contains(e.Name)).Select(e => new EffectTile(e.Effect))));
            groups.Add(Group(Recent, TransitionSettings.Recent.Select(n => all.FirstOrDefault(e => e.Name == n)).OfType<EffectTile>().Select(e => new EffectTile(e.Effect))));
        }
        groups.AddRange(Categories(all).Select(c => Group(c, all.Where(e => e.Effect.Category == c))));
        // A search shows each effect one time.
        groups.RemoveAll(g => g.Count == 0 || (category == Every ? words.Length > 0 && g.Name is Favorites or Recent : g.Name != category));
        _filling = true;
        Groups.Source = groups;
        Tiles.ItemsSource = Groups.View;
        Nothing.Visibility = Ui.Vis(groups.Count == 0);
        _filling = false;
        Mark();
        ReadSpeeds();
    }

    void Mark()
    {
        var tiles = (Groups.Source as List<EffectGroup>)?.SelectMany(g => g).ToList();
        if (tiles is null) return;
        _filling = true;
        Tiles.SelectedItem = Tiles.SelectedItem is EffectTile { Name: var now } && now == _selected ? Tiles.SelectedItem : tiles.FirstOrDefault(t => t.Name == _selected);
        _filling = false;
    }

    void OnSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) { if (!_filling) Show(All()); }
    void OnCategory(object sender, SelectionChangedEventArgs e) { if (!_filling) Show(All()); }
    void OnOwn(object sender, RoutedEventArgs e) => OwnClicked?.Invoke();

    void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || Tiles.SelectedItem is not EffectTile tile) return;
        _selected = tile.Name;
        Picked?.Invoke(tile);
        // A gallery that adds things can add the same one again.
        if (!Keeps) Selected = "";
    }
}
