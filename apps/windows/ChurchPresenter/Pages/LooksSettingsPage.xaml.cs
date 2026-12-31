using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>One audience screen in a look: a picture of what the look puts on it.</summary>
public sealed partial class LookTile(Screen screen) : Observable
{
    public Screen Screen => screen;
    public string Name => screen.Name;
    /// <summary>The layer set, and that the screen is off, because then the audience does not see the picture.</summary>
    public string Line { get; private set => Set(ref field, value); } = "";
    public OutputSnapshot? Picture { get; private set => Set(ref field, value); }

    public void Show(LookPreset look)
    {
        var set = look.Layers.GetValueOrDefault(screen.Key);
        Line = string.Join(" · ", new[] { set is null ? "Stays as it is" : LookCatalog.All.Any(l => l.Name == set) ? set : $"{set} (deleted)", screen.IsEnabled ? "" : "screen off" }.Where(t => t.Length > 0));
        Picture = LookEdits.Preview(look, screen);
        Raise(nameof(Name));
    }
}

/// <summary>One layer for the selected screens. A value that is not the same on all of them is null.</summary>
public sealed partial class LayerChoice(Layer layer) : Observable
{
    public string Key => layer.Key;
    public string Name => layer.Name;
    public string Id => $"Layer_{layer.Key}";
    public string MaskId => $"Mask_{layer.Key}";
    public bool? Shows { get; private set; }
    /// <summary>The name of the mask, or empty when there is none.</summary>
    public string? Mask { get; private set; } = "";
    public Visibility MaskVisibility => Ui.Vis(Mask != "");
    public string MaskTip => Mask is null ? $"Different masks on {Name}" : Mask.Length == 0 ? $"Mask of {Name}" : $"Mask of {Name}: {Mask}{(MaskCatalog.Find(Mask) is null ? " (deleted)" : "")}";

    public void Show(IReadOnlyList<Look> sets)
    {
        var shows = sets.Select(s => s.ShowsLayer(Key)).Distinct().ToList();
        var masks = sets.Select(s => s.Masks.GetValueOrDefault(Key) ?? "").Distinct().ToList();
        Shows = shows.Count == 1 ? shows[0] : null;
        Mask = masks.Count == 1 ? masks[0] : null;
        // The box changes itself on a click, so it gets the value also when that is the same as before.
        Raise(nameof(Shows)); Raise(nameof(Mask)); Raise(nameof(MaskVisibility)); Raise(nameof(MaskTip));
    }
}

/// <summary>Settings › Looks. The title bar's "Edit looks…" opens this page, on the look that is live.</summary>
public sealed partial class LooksSettingsPage : Page
{
    const string Leave = "Leave as it is", AsOnSlide = "As on each slide", OnPlate = "Lower third plate";

    readonly LiveState _live = LiveState.Current;
    LookPreset? _look;
    /// <summary>True while the page shows values, because the controls then raise the same events as for a person.</summary>
    bool _filling, _waiting;
    List<LookTile> _tiles = [];
    List<LayerChoice> _layers = [];
    List<string> _themes = [];

    public LooksSettingsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { Library.Changed += Fill; _live.OutputChanged += Later; Fill(); };
        Unloaded += (_, _) => { Library.Changed -= Fill; _live.OutputChanged -= Later; };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Looks);

    /// <summary>The screens that the panel changes.</summary>
    List<Screen> Selected => _tiles.Where(Tiles.SelectedItems.Contains).Select(t => t.Screen).ToList();

    // ---- Show ----

    /// <summary>The show goes on while the page is open. Only the pictures and the live mark follow it.</summary>
    void Later()
    {
        if (_waiting) return;
        _waiting = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => { _waiting = false; if (IsLoaded) { FillBar(); FillTiles(); } });
    }

    void Fill()
    {
        FillBar();
        FillTiles();
        FillPanel();
    }

    void FillBar()
    {
        _filling = true;
        var live = _live.LiveLook;
        if (_look is null || !LookPresets.All.Contains(_look)) _look = live ?? LookPresets.All.FirstOrDefault();
        if (!LookBar.Items.Select(i => i.Tag).SequenceEqual(LookPresets.All))
        {
            LookBar.Items.Clear();
            foreach (var look in LookPresets.All) LookBar.Items.Add(new SelectorBarItem { Tag = look });
        }
        foreach (var item in LookBar.Items)
        {
            var look = (LookPreset)item.Tag;
            if (item.Text != look.Name) item.Text = look.Name;
            if (item.Icon is not null != (look == live)) item.Icon = look == live ? new FontIcon { Glyph = "\uE890" } : null;
            if (look == _look && LookBar.SelectedItem != item) LookBar.SelectedItem = item;
        }
        _filling = false;
        bool isLive = _look is not null && _look == live;
        LiveDot.Visibility = Ui.Vis(isLive);
        LiveButton.Visibility = Ui.Vis(!isLive);
        var text = _look is null ? "Add a look to choose what each audience screen shows." : isLive ? "On the screens now. Each change reaches them at once." : _look.Note;
        if (StatusText.Text != text) StatusText.Text = text;
        Status.Visibility = Ui.Vis(_look is not null);
        Body.Visibility = Ui.Vis(_look is not null);
    }

    void FillTiles()
    {
        if (_look is null) return;
        var screens = _live.ScreensIn(ScreenGroup.Audience).ToList();
        if (!_tiles.Select(t => t.Screen).SequenceEqual(screens))
        {
            var before = Selected;
            _filling = true;
            _tiles = screens.Select(s => new LookTile(s)).ToList();
            Tiles.ItemsSource = _tiles;
            foreach (var t in _tiles.Where(t => before.Contains(t.Screen)).DefaultIfEmpty(_tiles.FirstOrDefault()).OfType<LookTile>().ToList()) Tiles.SelectedItems.Add(t);
            _filling = false;
            FillPanel();
        }
        foreach (var t in _tiles) t.Show(_look);
        HintText.Text = $"A layer that is empty now has a sample.{(_tiles.Count > 1 ? " Hold Ctrl and click to change several screens together." : "")}";
    }

    /// <summary>Every theme, and after it each of its slides as "Theme/Slide", in the order of the library.</summary>
    static IEnumerable<string> ThemePaths => ThemeCatalog.All.SelectMany(t => t.Slides.Select(s => ThemeCatalog.PathOf(t, s)).Prepend(t.Name));
    static string Named(string path) => ThemeCatalog.Matches(path) ? $"{path} › match each slide" : ThemeCatalog.TextOf(path);

    void FillPanel()
    {
        if (_look is not { } look) return;
        var screens = Selected;
        Panel.Visibility = Ui.Vis(screens.Count > 0);
        if (screens.Count == 0) return;
        _filling = true;
        ScreenText.Text = screens.Count == 1 ? screens[0].Name : $"{screens.Count} screens";
        var names = LookCatalog.All.Select(l => l.Name).Prepend(Leave).ToList();
        if (SetBox.ItemsSource is not List<string> had || !had.SequenceEqual(names)) SetBox.ItemsSource = names;
        var given = screens.Select(s => look.Layers.GetValueOrDefault(s.Key)).Distinct().ToList();
        // Search after the first choice, so a layer set that has the same name does not count as it.
        SetBox.SelectedIndex = given.Count > 1 ? -1 : given[0] is { } one ? names.IndexOf(one, 1) : 0;
        SetBox.PlaceholderText = given.Count > 1 ? "Different layer sets" : $"{given[0]} (deleted)";

        var sets = LookEdits.SetsOf(look, screens);
        Fields.Visibility = Ui.Vis(sets.Count > 0);
        SharedText.Text = Shared(look, screens, sets);
        SharedNote.Visibility = Ui.Vis(SharedText.Text.Length > 0);
        var visual = _live.Layers.Where(l => l.IsVisual).ToList();
        if (!_layers.Select(l => (l.Key, l.Name)).SequenceEqual(visual.Select(l => (l.Key, l.Name)))) LayerList.ItemsSource = _layers = visual.Select(l => new LayerChoice(l)).ToList();
        foreach (var l in _layers) l.Show(sets);

        _themes = ThemePaths.ToList();
        var words = _themes.Select(Named).Prepend(OnPlate).Prepend(AsOnSlide).ToList();
        if (WordsBox.ItemsSource is not List<string> old || !old.SequenceEqual(words)) WordsBox.ItemsSource = words;
        var kinds = sets.Select(s => (s.Theme, Plate: s.Theme.Length == 0 && s.LowerThird)).Distinct().ToList();
        var kind = kinds.Count == 1 ? kinds[0] : default;
        int theme = kind.Theme is { Length: > 0 } path ? _themes.IndexOf(path) : -1;
        WordsBox.SelectedIndex = kinds.Count != 1 ? -1 : kind.Theme.Length > 0 ? theme < 0 ? -1 : theme + 2 : kind.Plate ? 1 : 0;
        WordsBox.PlaceholderText = kinds.Count > 1 ? "Different on these screens" : $"{kind.Theme} (deleted)";
        _filling = false;
    }

    /// <summary>"Lobby, Kids and Stream".</summary>
    static string Joined(IReadOnlyList<string> names) => names.Count < 2 ? string.Concat(names) : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";

    /// <summary>What else a change of these layer sets reaches, in words; empty when it reaches nothing else.</summary>
    string Shared(LookPreset look, List<Screen> screens, List<Look> sets)
    {
        var parts = new List<string>();
        var here = _live.ScreensIn(ScreenGroup.Audience).Where(s => !screens.Contains(s) && sets.Any(l => l.Name == look.Layers.GetValueOrDefault(s.Key))).Select(s => s.Name).ToList();
        var others = sets.SelectMany(s => AppLibrary.UsedBy(s.Id)).Distinct().Where(n => n != look.Name).ToList();
        if (here.Count > 0) parts.Add($"on {Joined(here)}");
        if (others.Count > 0) parts.Add($"in {Joined(others.Count > 4 ? others.Take(3).Append($"{others.Count - 3} more").ToList() : others)}");
        return parts.Count == 0 ? "" : $"A change here also shows {string.Join(", and ", parts)}.";
    }

    // ---- Looks ----

    void OnLook(SelectorBar sender, SelectorBarSelectionChangedEventArgs e)
    {
        if (_filling || sender.SelectedItem?.Tag is not LookPreset look) return;
        _look = look;
        Fill();
    }

    void OnMakeLive(object sender, RoutedEventArgs e) { if (_look is not null) { _live.ApplyLook(_look.Name); FillBar(); } }

    /// <summary>A new look holds what the screens show now, on layer sets of its own. It goes live when the operator says so.</summary>
    void OnAddLook(object sender, RoutedEventArgs e)
    {
        if (Ui.IsTwice(sender)) return;
        _look = LookEdits.Add();
        Fill();
    }

    void OnLookMore(object sender, RoutedEventArgs e)
    {
        if (_look is not { } look || sender is not Button b) return;
        var menu = new MenuFlyout();
        menu.Items.Add(BinMenu.Command("Rename…", "\uE8AC", true, () => Ask.Name(b, "Name", look.Name, "Rename", name => ContentLists.Rename(look, name))));
        menu.Items.Add(BinMenu.Command("Duplicate", "\uE8C8", true, () => { _look = ContentLists.Duplicate(look); Fill(); }));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(BinMenu.Command("Delete", "\uE74D", true, () => Ask.Delete(b, look, () => ContentLists.Delete(look))));
        UndoMenu.Fill(menu, "library");
        menu.ShowAt(b);
    }

    // ---- The selected screens ----

    void OnScreens(object sender, SelectionChangedEventArgs e) { if (!_filling) FillPanel(); }

    void OnSet(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || _look is null || SetBox.SelectedIndex < 0) return;
        LookEdits.Give(_look, Selected, SetBox.SelectedIndex == 0 ? null : (string)SetBox.SelectedItem);
    }

    void OnSeparate(object sender, RoutedEventArgs e) { if (_look is not null) LookEdits.Separate(_look, Selected); }

    /// <summary>A layer that shows on some of the screens shows on all of them after the click.</summary>
    void OnLayer(object sender, RoutedEventArgs e)
    {
        if (_look is null || sender is not CheckBox { Tag: LayerChoice layer }) return;
        bool show = layer.Shows != true;
        LookEdits.Change($"{(show ? "Show" : "Hide")} {layer.Name}", _look, Selected, s => s.Set(layer.Key, show));
    }

    void OnWords(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || _look is null || WordsBox.SelectedIndex is not (>= 0 and var at)) return;
        var theme = at > 1 ? _themes[at - 2] : "";
        LookEdits.Change("Words of the slides", _look, Selected, s => (s.Theme, s.LowerThird) = (theme, at == 1));
    }

    void OnMask(object sender, RoutedEventArgs e)
    {
        if (_look is not { } look || sender is not Button { Tag: LayerChoice layer } b) return;
        var menu = new MenuFlyout();
        void Choice(string text, string mask)
        {
            var item = new RadioMenuFlyoutItem { Text = text, GroupName = "Mask", IsChecked = layer.Mask == mask };
            item.Click += (_, _) => LookEdits.Change($"Mask of {layer.Name}", look, Selected, s => { if (mask.Length == 0) s.Masks.Remove(layer.Key); else s.Masks[layer.Key] = mask; });
            menu.Items.Add(item);
        }
        Choice("No mask", "");
        foreach (var mask in MaskCatalog.All) Choice(mask.Name, mask.Name);
        menu.Items.Add(new MenuFlyoutSeparator());
        if (MaskCatalog.Find(layer.Mask ?? "") is { } now) menu.Items.Add(BinMenu.Command("Edit the mask", "\uE70F", true, () => EditPage.Open(now)));
        menu.Items.Add(BinMenu.Command("New mask", "\uE710", true, () =>
        {
            var mask = Mask.Blank();
            ContentLists.Add("New mask", mask);
            EditPage.Open(mask);
        }));
        menu.ShowAt(b);
    }

    void OnSetMore(object sender, RoutedEventArgs e)
    {
        if (_look is not { } look || sender is not Button b) return;
        var menu = new MenuFlyout();
        var sets = LookEdits.SetsOf(look, Selected);
        var set = sets.Count == 1 ? sets[0] : null;
        menu.Items.Add(BinMenu.Command("Rename…", "\uE8AC", set is not null, () => Ask.Name(b, "Name", set!.Name, "Rename", name => ContentLists.Rename(set, name))));
        menu.Items.Add(BinMenu.Command("Use a copy", "\uE8C8", sets.Count > 0, () => LookEdits.Separate(look, Selected)));
        menu.Items.Add(new MenuFlyoutSeparator());
        // A layer set that a look uses is on a screen when that look comes on, so only the free ones can go.
        var free = new MenuFlyoutSubItem { Text = "Delete a layer set", Icon = new FontIcon { Glyph = "\uE74D" } };
        foreach (var l in LookEdits.Unused) free.Items.Add(BinMenu.Command(l.Name, "", true, () => ContentLists.Delete(l)));
        if (free.Items.Count == 0) free.Items.Add(BinMenu.Command("Something uses each layer set", "", false, () => { }));
        menu.Items.Add(free);
        UndoMenu.Fill(menu, "library");
        menu.ShowAt(b);
    }
}
