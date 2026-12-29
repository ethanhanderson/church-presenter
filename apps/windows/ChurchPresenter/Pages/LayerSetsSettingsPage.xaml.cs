using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>One box of the matrix: a layer in a layer set.</summary>
public sealed class LookCell(Look look, Layer layer)
{
    public string Name => $"{layer.Name} in {look.Name}";
    public string Id => $"{look.Name}_{layer.Key}";
    public bool Shows { get => look.ShowsLayer(layer.Key); set { look.Set(layer.Key, value); LiveState.Current.NotifyOutput(); } }
}

/// <summary>
/// One row of the look matrix. Each box turns a layer on or off for the look; screens using it change at once,
/// so the operator can, for example, take media off the lobby mid-service without touching the main screens.
/// </summary>
public sealed class LookRow
{
    public Look Look { get; init; } = null!;
    public string Name => Look.Name;
    /// <summary>The note, and what is not usual about the set.</summary>
    public string Line => string.Join(" · ", new[] { UsedBy, WordsLine(Look), Look.Masks.Values.Count(m => MaskCatalog.Find(m) is not null) switch { 0 => "", 1 => "1 mask", var n => $"{n} masks" }, Look.Note }.Where(t => t.Length > 0));
    /// <summary>How the words of the slides look in a set, when it is not as on the slide.</summary>
    static string WordsLine(Look look) => look.Theme.Length > 0 ? ThemeCatalog.Exists(look.Theme) ? $"Words: {ThemeCatalog.TextOf(look.Theme)}" : $"Words: {look.Theme} (deleted)" : look.LowerThird ? "Lower third" : "";
    public List<LookCell> Cells => LiveState.Current.Layers.Where(l => l.IsVisual).Select(l => new LookCell(Look, l)).ToList();
    public string MasksName => $"Words and masks of {Look.Name}";
    public string MoreName => $"More options for {Look.Name}";
    /// <summary>The screens that have the set now. When none has it, the looks, macros and slides that can give it to a screen: it is not free to delete then.</summary>
    public string UsedBy
    {
        get
        {
            var names = LiveState.Current.Screens.Where(s => s.Group == ScreenGroup.Audience && s.Look == Look.Name).Select(s => s.Name).ToList();
            if (names.Count > 0) return string.Join(", ", names);
            var users = AppLibrary.UsedBy(Look.Id).Distinct().ToList();
            return users.Count == 0 ? "Not used" : $"Used by {string.Join(", ", users.Take(3))}{(users.Count > 3 ? $" and {users.Count - 3} more" : "")}";
        }
    }
}

/// <summary>A look, with the layer set that it gives each audience screen.</summary>
public sealed partial class PresetRow : Observable
{
    public LookPreset Look { get; }
    /// <summary>The looks that are open on the page, so a refresh does not close them.</summary>
    readonly HashSet<Guid> _open;

    public PresetRow(LookPreset look, HashSet<Guid> open)
    {
        Look = look;
        _open = open;
        Screens = LiveState.Current.ScreensIn(ScreenGroup.Audience).Select(s => new PresetScreen(look, s, () => Raise(nameof(Description)))).ToList();
    }

    public string Name => Look.Name;
    public string MoreName => $"More options for {Look.Name}";
    public string Description => Look.Describe(LiveState.Current.ScreensIn(ScreenGroup.Audience)) is { Length: > 0 } text ? text : "Changes no screen";
    public bool IsOpen { get => _open.Contains(Look.Id); set { if (value) _open.Add(Look.Id); else _open.Remove(Look.Id); } }
    public List<PresetScreen> Screens { get; }
}

/// <summary>One screen of a look. The first choice leaves the screen as it is.</summary>
public sealed class PresetScreen(LookPreset look, Screen screen, Action changed)
{
    public string Name => screen.Name;
    public string BoxName => $"Layer set of {screen.Name} in {look.Name}";
    public List<string> Choices { get; } = LookCatalog.All.Select(l => l.Name).Prepend("Leave as it is").ToList();
    /// <summary>What the box shows when the layer set of the look was deleted.</summary>
    public string Gone => look.Layers.TryGetValue(screen.Key, out var set) ? $"{set} (deleted)" : "";
    public int Choice
    {
        // Search after the first choice, so a layer set that has the same name does not count as it.
        get => look.Layers.TryGetValue(screen.Key, out var set) ? Choices.IndexOf(set, 1) : 0;
        set
        {
            if (value < 0 || value == Choice) return; // A box sends -1 while its list loads.
            LiveState.Current.SetLookLayers(look, screen.Key, value == 0 ? null : Choices[value]);
            changed();
        }
    }
}

/// <summary>Settings › Looks and layer sets. The title bar's "Edit looks…" opens this page.</summary>
public sealed partial class LayerSetsSettingsPage : Page
{
    public LayerSetsSettingsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { Library.Changed += Fill; Fill(); };
        Unloaded += (_, _) => Library.Changed -= Fill;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.LayerSets);

    readonly HashSet<Guid> _open = [];

    void Fill()
    {
        PresetList.ItemsSource = LookPresets.All.Select(l => new PresetRow(l, _open)).ToList();
        LayerNames.ItemsSource = LiveState.Current.Layers.Where(l => l.IsVisual).Select(l => l.Name).ToList();
        LookList.ItemsSource = LookCatalog.All.Select(l => new LookRow { Look = l }).ToList();
    }

    void OnPresetMore(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PresetRow { Look: var look } } b) return;
        var menu = new MenuFlyout();
        menu.Items.Add(BinMenu.Command("Rename…", "\uE8AC", true, () => Ask.Name(b, "Name", look.Name, "Rename", name => ContentLists.Rename(look, name))));
        menu.Items.Add(BinMenu.Command("Duplicate", "\uE8C8", true, () => ContentLists.Duplicate(look)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(BinMenu.Command("Delete", "\uE74D", true, () => Ask.Delete(b, look, () => ContentLists.Delete(look))));
        UndoMenu.Fill(menu, "library");
        menu.ShowAt(b);
    }

    /// <summary>A new look holds what the screens show now, so adding one changes no screen.</summary>
    void OnAddPreset(object sender, RoutedEventArgs e)
    {
        _open.Add(LiveState.Current.SaveLook(Library.FreeName("New look", LookPresets.All.Select(l => l.Name))).Id);
        Fill();
    }

    void OnMore(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LookRow { Look: var look } } b) return;
        var menu = new MenuFlyout();
        menu.Items.Add(BinMenu.Command("Rename…", "\uE8AC", true, () => Ask.Name(b, "Name", look.Name, "Rename", name => ContentLists.Rename(look, name))));
        menu.Items.Add(BinMenu.Command("Duplicate", "\uE8C8", true, () => ContentLists.Duplicate(look)));
        menu.Items.Add(new MenuFlyoutSeparator());
        var kept = ContentLists.Kept(look);
        menu.Items.Add(BinMenu.Command(kept.Length > 0 ? $"Delete ({kept})" : "Delete", "\uE74D", kept.Length == 0, () => Ask.Delete(b, look, () => ContentLists.Delete(look))));
        UndoMenu.Fill(menu, "library");
        menu.ShowAt(b);
    }

    const string AsOnSlide = "As on each slide", OnPlate = "Lower third plate";

    /// <summary>Every theme, and after it each of its slides as "Theme/Slide", in the order of the library.</summary>
    static IEnumerable<string> ThemePaths => ThemeCatalog.All.SelectMany(t => t.Slides.Select(s => ThemeCatalog.PathOf(t, s)).Prepend(t.Name));
    static string Named(string path) => ThemeCatalog.Matches(path) ? $"{path} › match each slide" : ThemeCatalog.TextOf(path);

    /// <summary>A form in a flyout: how the words of a slide look in this set, and the mask of each layer. The screens follow at once.</summary>
    void OnMasks(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LookRow { Look: var look } } b) return;
        var form = new StackPanel { Width = 288, Spacing = 12, Margin = new(0, 0, 16, 0) };
        var themes = ThemePaths.ToList();
        var words = new ComboBox
        {
            Header = "Words of the slides", HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = themes.Select(Named).Prepend(OnPlate).Prepend(AsOnSlide).ToArray(),
            PlaceholderText = look.Theme.Length > 0 ? $"{look.Theme} (deleted)" : "", SelectedIndex = look.Theme.Length > 0 ? themes.IndexOf(look.Theme) is >= 0 and var t ? t + 2 : -1 : look.LowerThird ? 1 : 0,
        };
        AutomationProperties.SetAutomationId(words, "WordsOfSlides");
        words.SelectionChanged += (_, _) =>
        {
            if (words.SelectedIndex < 0) return;
            look.Theme = words.SelectedIndex > 1 ? themes[words.SelectedIndex - 2] : "";
            look.LowerThird = words.SelectedIndex == 1;
            LiveState.Current.NotifyOutput();
        };
        form.Children.Add(words);
        const string none = "No mask";
        foreach (var layer in LiveState.Current.Layers.Where(l => l.IsVisual))
        {
            var key = layer.Key;
            look.Masks.TryGetValue(key, out var now);
            var box = new ComboBox { Header = $"Mask of {layer.Name}", HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = MaskCatalog.All.Select(m => m.Name).Prepend(none).ToArray(), PlaceholderText = now is null ? none : $"{now} (deleted)" };
            // Search after the first choice, so a mask that has the same name does not count as it.
            box.SelectedIndex = now is null ? 0 : MaskCatalog.All.FindIndex(m => m.Name == now) is >= 0 and var i ? i + 1 : -1;
            AutomationProperties.SetAutomationId(box, $"Mask_{key}");
            box.SelectionChanged += (_, _) =>
            {
                if (box.SelectedIndex < 0) return;
                if (box.SelectedIndex == 0) look.Masks.Remove(key); else look.Masks[key] = (string)box.SelectedItem;
                LiveState.Current.NotifyOutput();
            };
            form.Children.Add(box);
        }
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var make = new Button { Content = MaskCatalog.All.Count == 0 ? "New mask…" : "Edit masks…" };
        make.Click += (_, _) =>
        {
            flyout.Hide();
            var mask = MaskCatalog.All.FirstOrDefault(m => look.Masks.ContainsValue(m.Name)) ?? MaskCatalog.All.FirstOrDefault();
            if (mask is null) ContentLists.Add("New mask", mask = Mask.Blank());
            EditPage.Open(mask);
        };
        // The button stays in view when the layers scroll.
        flyout.Content = new StackPanel { Spacing = 16, Children = { new ScrollViewer { Content = form, MaxHeight = 440 }, make } };
        flyout.Closed += (_, _) => Fill();
        flyout.ShowAt(b);
    }

    void OnAddLook(object sender, RoutedEventArgs e)
    {
        LookCatalog.All.Add(new Look(Library.FreeName("New layer set", LookCatalog.All.Select(l => l.Name)), "Every visual layer to start", "msg", "props", "ann", "slide", "media"));
        Fill();
    }
}
