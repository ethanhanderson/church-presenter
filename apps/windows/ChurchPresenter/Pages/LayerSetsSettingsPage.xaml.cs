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

/// <summary>Settings › Layer sets. The title bar's "Edit looks…" opens this page.</summary>
public sealed partial class LayerSetsSettingsPage : Page
{
    public LayerSetsSettingsPage()
    {
        InitializeComponent();
        Fill();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.LayerSets);

    void Fill() => LookList.ItemsSource = LookCatalog.All.Select(l => new LookRow { Look = l }).ToList();

    void OnAddLook(object sender, RoutedEventArgs e)
    {
        int n = LookCatalog.All.Count(l => l.Name.StartsWith("New layer set", StringComparison.Ordinal)) + 1;
        LookCatalog.All.Add(new Look(n == 1 ? "New layer set" : $"New layer set {n}", "Every visual layer to start", "msg", "props", "ann", "slide", "media"));
        Fill();
    }
}
