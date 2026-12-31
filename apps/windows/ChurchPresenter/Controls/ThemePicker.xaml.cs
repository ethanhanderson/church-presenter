using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>One choice of the picker. With no theme slide, each slide gets the one that is for it.</summary>
public sealed class ThemeTile(Theme theme, ThemeSlide? slide, string name, string use)
{
    public Theme Theme => theme;
    public ThemeSlide? Slide => slide;
    public string Name => name;
    public string Use => use;
    public string FullName => $"{theme.Name}, {name}, {use}";
    public string Tip => $"{name}\n{use}";
    readonly IReadOnlyList<ThemeSlide> _looks = slide is null ? theme.Slides.Take(theme.Slides.Count < 4 ? 1 : 4).ToList() : new List<ThemeSlide> { slide };
    /// <summary>The place of the other pictures; nothing when there is only one.</summary>
    public GridLength Second => new(_looks.Count > 1 ? 1 : 0, GridUnitType.Star);
    public object? LookAt(int i) => i < _looks.Count ? _looks[i] : null;
    public override string ToString() => FullName;
}

public sealed partial class ThemeTiles(string name, IEnumerable<ThemeTile> tiles) : List<ThemeTile>(tiles)
{
    public string Name => name;
    public override string ToString() => name;
}

/// <summary>The themes of the library as pictures, for a presentation or for some of its slides.</summary>
public sealed partial class ThemePicker : UserControl
{
    readonly Action<Theme, ThemeSlide?>? _pick;

    ThemePicker(string title, IReadOnlyList<ThemeTiles> groups, ThemeTile? now, Action<Theme, ThemeSlide?>? pick)
    {
        InitializeComponent();
        TitleText.Text = title;
        _pick = pick;
        Groups.Source = groups;
        Tiles.ItemsSource = Groups.View;
        Tiles.SelectedItem = now;
        Tiles.Loaded += (_, _) => { if (now is not null) Tiles.ScrollIntoView(now); };
    }

    void OnClick(object sender, ItemClickEventArgs e) { if (e.ClickedItem is ThemeTile tile) _pick?.Invoke(tile.Theme, tile.Slide); }

    /// <summary>A look for a presentation with no theme.</summary>
    static readonly Theme s_none = new() { Name = "No theme", Slides = { new() { Name = "Plain", Sample = "White words\nand no background", Objects = { new() { Kind = CanvasKind.Text, X = 160, Y = 300, W = 1600, H = 480 } } } } };

    /// <summary>The picker as a part of a dialog: a click selects, and the dialog asks for <see cref="Chosen"/>. It starts with the theme of new presentations.</summary>
    internal static ThemePicker ForNew()
    {
        var groups = ThemeCatalog.All.Where(t => t.Slides.Count > 0).Select(t => Group(t, new(t, null, "Match each slide", "By its group and its kind"))).Append(new("No theme", new[] { new ThemeTile(s_none, s_none.Slides[0], "Plain", "The usual words") })).ToList();
        var usual = ThemeCatalog.ForNew;
        var picker = new ThemePicker("", groups, usual is null ? groups[^1][0] : groups.SelectMany(g => g).First(t => t.Theme == usual), null);
        (picker.TitleText.Text, picker.TitleText.Style, picker.Root.MaxHeight, picker.Root.Width, picker.Root.RowSpacing) = ("Theme", (Style)Application.Current.Resources["BodyTextBlockStyle"], double.PositiveInfinity, double.NaN, 4);
        return picker;
    }

    internal (Theme? Theme, ThemeSlide? Slide) Chosen => Tiles.SelectedItem is ThemeTile tile && tile.Theme != s_none ? (tile.Theme, tile.Slide) : (null, null);

    static ThemeTiles Group(Theme theme, ThemeTile? first) =>
        new(theme.Name, theme.Slides.Select(s => new ThemeTile(theme, s, s.Name, ThemeCatalog.UseText(theme, s))).Prepend(first).OfType<ThemeTile>());

    /// <summary>Opens the picker for a whole presentation.</summary>
    public static void Open(FrameworkElement at, ServiceItem item, FlyoutPlacementMode side = FlyoutPlacementMode.Right)
    {
        var groups = ThemeCatalog.All.Select(t => Group(t, new(t, null, "Match each slide", "By its group and its kind"))).ToList();
        var now = groups.SelectMany(g => g).FirstOrDefault(t => item.Theme == (t.Slide is null ? t.Theme.Name : ThemeCatalog.PathOf(t.Theme, t.Slide)));
        Show(at, side, $"Theme of {item.Title}", groups, now, (theme, slide) => ThemeCatalog.ApplyTo(item, theme, slide));
    }

    /// <summary>Opens the picker for some slides of presentations with words. Requires: slides is not empty.</summary>
    /// <param name="changed">Called after the choice.</param>
    public static void Open(FrameworkElement at, IReadOnlyList<Slide> slides, Action? changed = null, FlyoutPlacementMode side = FlyoutPlacementMode.Right)
    {
        var own = ThemeCatalog.ThemeOf(slides[0].Item.Theme);
        // The theme of the presentation comes first, with the way back to it.
        var groups = ThemeCatalog.All.OrderBy(t => t != own).Select(t => Group(t, t == own ? new(t, null, "As the presentation", ThemeCatalog.TextOf(slides[0].Item.Theme)) : null)).ToList();
        var theme = slides.All(s => s.Theme == slides[0].Theme) ? slides[0].Theme : null;
        var now = theme is null ? null : groups.SelectMany(g => g).FirstOrDefault(t => theme == (t.Slide is null ? "" : ThemeCatalog.PathOf(t.Theme, t.Slide)));
        Show(at, side, slides.Count == 1 ? "Theme slide" : $"Theme slide of {slides.Count} slides", groups, now, (t, slide) => { ThemeCatalog.ApplyTo(slides, t, slide); changed?.Invoke(); });
    }

    static void Show(FrameworkElement at, FlyoutPlacementMode side, string title, IReadOnlyList<ThemeTiles> groups, ThemeTile? now, Action<Theme, ThemeSlide?> pick)
    {
        Flyout flyout = null!;
        var picker = new ThemePicker(title, groups, now, (t, s) => { WideFlyout.Leave(flyout); pick(t, s); });
        flyout = WideFlyout.Make(picker, side, () => picker.Tiles.Focus(FocusState.Programmatic));
        // A menu item asks: the menu closes first, or it would take this flyout down with it.
        at.DispatcherQueue.TryEnqueue(() => { if (at.XamlRoot is not null) flyout.ShowAt(at); });
    }
}
