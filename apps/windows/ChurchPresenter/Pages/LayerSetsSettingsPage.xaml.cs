using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>
/// One row of the look matrix. Each box turns a layer on or off for the look; screens using it change at once,
/// so the operator can, for example, take media off the lobby mid-service without touching the main screens.
/// </summary>
public sealed class LookRow
{
    public Look Look { get; init; } = null!;
    public string Name => Look.Name;
    public string Note => Look.Note;
    public string MoreName => $"More options for {Look.Name}";
    public string UsedBy
    {
        get
        {
            var names = LiveState.Current.Screens.Where(s => s.Group == ScreenGroup.Audience && s.Look == Look.Name).Select(s => s.Name).ToList();
            return names.Count == 0 ? "Not used" : string.Join(", ", names);
        }
    }
    bool Get(string key) => Look.ShowsLayer(key);
    void Put(string key, bool value) { Look.Set(key, value); LiveState.Current.NotifyOutput(); }
    public bool Msg { get => Get("msg"); set => Put("msg", value); }
    public bool Props { get => Get("props"); set => Put("props", value); }
    public bool Ann { get => Get("ann"); set => Put("ann", value); }
    public bool Slide { get => Get("slide"); set => Put("slide", value); }
    public bool Media { get => Get("media"); set => Put("media", value); }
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

    void OnAddLook(object sender, RoutedEventArgs e)
    {
        LookCatalog.All.Add(new Look(Library.FreeName("New layer set", LookCatalog.All.Select(l => l.Name)), "Every visual layer to start", "msg", "props", "ann", "slide", "media"));
        Fill();
    }
}
