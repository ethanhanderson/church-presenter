using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;

namespace ChurchPresenter.Controls.Editor;

/// <summary>One picture of the comparison: what the screens of a layer set show, or all screens that have nothing for themselves.</summary>
public sealed partial class VersionTile(Look? set, object item, string line)
{
    public Look? Set => set;
    public object Item => item;
    public string Name => set?.Name ?? "All screens";
    public string Line => line;
    // List rows and UI Automation read the name from ToString.
    public override string ToString() => Name;
}

/// <summary>
/// Chooses the screens that an editor canvas is about: all of them, or those of one layer set. An edit for a layer set changes only what
/// its screens show. It hides itself when all screens have the same layer set. The choice stays when the editor goes to another slide.
/// Requires: the editor calls Show after each change, and takes Objects for its canvas and its object list.
/// </summary>
public sealed partial class VersionBar : UserControl
{
    object? _item;
    ObservableCollection<CanvasObject>? _whole;
    bool _filling;

    public VersionBar() => InitializeComponent();

    /// <summary>The layer that the objects are on: "props", or the key of a layer that takes slides.</summary>
    public string Layer { get; set; } = "slide";

    /// <summary>The layer set that an edit is for; null for all screens.</summary>
    public Look? Set { get; private set; }

    /// <summary>The objects as the chosen screens show them.</summary>
    public ObservableCollection<CanvasObject>? Objects => _whole is null || Set is null ? _whole : VersionList.Of(_whole, Set);

    /// <summary>The same object as the chosen screens show it, or null when it is gone.</summary>
    internal CanvasObject? Here(CanvasObject? o) => o is null ? null : Objects?.FirstOrDefault(x => x.Whole == o.Whole);

    /// <summary>The user chose other screens.</summary>
    public event Action? Picked;

    /// <summary>Shows the choices for a slide, a theme slide or a prop, and marks those that have something for themselves.</summary>
    public void Show(object? item, ObservableCollection<CanvasObject>? whole)
    {
        (_item, _whole) = (item, whole);
        var sets = ScreenVersions.For(Layer, whole ?? []);
        if (Set is not null && !sets.Contains(Set)) Set = null;
        Visibility = Ui.Vis(sets.Count > 1 || whole?.Any(o => o.Versions.Count > 0) == true);
        _filling = true;
        if (!Bar.Items.Select(i => i.Tag as Look).SequenceEqual(sets.Prepend(null)))
        {
            Bar.Items.Clear();
            foreach (var set in sets.Prepend(null)) Bar.Items.Add(new SelectorBarItem { Tag = set });
        }
        foreach (var i in Bar.Items)
        {
            var set = i.Tag as Look;
            var name = set?.Name ?? "All screens";
            if (i.Text != name) i.Text = name;
            bool own = set is not null && ScreenVersions.Has(whole ?? [], set);
            if (i.Icon is not null != own) i.Icon = own ? new FontIcon { Glyph = "\uE915" } : null;
            ToolTipService.SetToolTip(i, set is null ? "An edit is for all screens" : LineOf(set, own));
            if (set == Set && Bar.SelectedItem != i) Bar.SelectedItem = i;
        }
        _filling = false;
    }

    static string LineOf(Look set, bool own) => $"{(ScreenVersions.ScreensOf(set) is { Length: > 0 } on ? on : "On no screen now")}{(own ? " · own layout" : "")}";

    void Pick(Look? set)
    {
        if (set == Set) return;
        Set = set;
        Show(_item, _whole);
        Picked?.Invoke();
    }

    /// <summary>Shows other screens, as a click on them does.</summary>
    internal void Choose(Look? set) => Pick(set);

    /// <summary>The objects as all screens have them, and as each layer set that has something for itself has them.</summary>
    internal List<(Look? Set, IReadOnlyList<CanvasObject> Objects)> Looks => _whole is not { } whole ? [] :
        ScreenVersions.For(Layer, whole).Where(l => ScreenVersions.Has(whole, l)).Select(l => ((Look?)l, (IReadOnlyList<CanvasObject>)VersionList.Of(whole, l))).Prepend((null, whole)).ToList();

    void OnPicked(SelectorBar sender, SelectorBarSelectionChangedEventArgs e) { if (!_filling && Bar.SelectedItem is { } i) Pick(i.Tag as Look); }

    // ---- What the screens show when the slide has nothing for them ----

    /// <summary>Says that the layer set changes the slide, so that nobody wonders why a screen looks different from the canvas; empty when it does not.</summary>
    public string Note
    {
        get
        {
            if (Set is not { } set || _whole is null || Layer is "ann" or "props" || ScreenVersions.Has(_whole, set)) return "";
            var slides = _item is Slide ? "this slide" : "slides that take this theme slide";
            if (_item is Slide s && ThemeCatalog.For(set.Theme, s) is { } theme) return $"These screens give every slide the look of {theme.Name}. An edit here takes its place on {slides}.";
            return set.LowerThird && !ThemeCatalog.Exists(set.Theme) ? $"These screens show the words on a plate at the bottom. An edit here takes its place on {slides}." : "";
        }
    }

    /// <summary>The words can start where the plate of the layer set has them.</summary>
    public bool HasPlate => Set is { LowerThird: true } set && !ThemeCatalog.Exists(set.Theme) && Note.Length > 0 && Words is not null;
    CanvasObject? Words => _whole?.FirstOrDefault(o => o.IsSlideText) ?? _whole?.FirstOrDefault(o => o.Kind == CanvasKind.Text);
    public void StartWithPlate() { if (Set is { } set && Words is { } words) ScreenVersions.StartWithPlate(words, set); }

    // ---- Side by side ----

    void OnCompare(object? sender, object e)
    {
        if (_item is not { } item || _whole is not { } whole) return;
        var tiles = ScreenVersions.For(Layer, whole).Select(l => new VersionTile(l, item, LineOf(l, ScreenVersions.Has(whole, l)))).Prepend(new(null, item, "What a screen shows without a layer set")).ToList();
        Tiles.ItemsSource = tiles;
        Tiles.SelectedItem = tiles.Find(t => t.Set == Set);
    }

    // The pictures follow the objects only while they show.
    void OnCompared(object? sender, object e) => Tiles.ItemsSource = null;

    void OnTile(object sender, ItemClickEventArgs e)
    {
        Compare.Hide();
        if (e.ClickedItem is VersionTile tile) Pick(tile.Set);
    }
}
