using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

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

public sealed partial class ScreensPage : Page
{
    /// <summary>Set before navigating here to open a tab: 0 screens, 1 layer sets, 2 stage layouts.</summary>
    public static int? PendingTab { get; set; }

    public LiveState Live { get; } = LiveState.Current;

    public ScreensPage()
    {
        InitializeComponent();
        Tabs.Wire(ScreensTabs, PanelScreens, PanelLooks, PanelLayouts);
        LookList.ItemsSource = LookCatalog.All.Select(l => new LookRow { Look = l }).ToList();
        LayoutGallery.ItemsSource = StageLayout.All;
        Loaded += (_, _) =>
        {
            Live.OutputChanged += Refresh;
            Live.ServiceChanged += Rebind;
            Rebind();
            if (PendingTab is { } tab) { PendingTab = null; ScreensTabs.SelectedItem = ScreensTabs.Items[tab]; }
        };
        Unloaded += (_, _) => { Live.OutputChanged -= Refresh; Live.ServiceChanged -= Rebind; };
    }

    void OnAddLook(object sender, RoutedEventArgs e)
    {
        int n = LookCatalog.All.Count(l => l.Name.StartsWith("New layer set", StringComparison.Ordinal)) + 1;
        LookCatalog.All.Add(new Look(n == 1 ? "New layer set" : $"New layer set {n}", "Every visual layer to start", "msg", "props", "ann", "slide", "media"));
        LookList.ItemsSource = LookCatalog.All.Select(l => new LookRow { Look = l }).ToList();
    }

    void Rebind()
    {
        AudienceScreens.ItemsSource = Live.ScreensIn(ScreenGroup.Audience).ToList();
        StageScreens.ItemsSource = Live.ScreensIn(ScreenGroup.Stage).ToList();
        Refresh();
    }

    void Refresh()
    {
        AudienceCard.Description = $"Slides, media, props and messages · {Live.GroupSummary(ScreenGroup.Audience)}";
        StageCard.Description = $"Stage layouts with current and next slide, clock and timers · {Live.GroupSummary(ScreenGroup.Stage)}";
        DrawMap();
    }

    /// <summary>Physical displays as tiles in a row, virtual outputs as chips under them. Group color only while the screen sends.</summary>
    void DrawMap()
    {
        var res = Application.Current.Resources;
        DisplayMap.Children.Clear();
        VirtualMap.Children.Clear();
        DisplayMap.Children.Add(Tile("1", "Operator", null, 140, 88));
        foreach (var s in Live.Screens.Where(s => !s.IsVirtual))
            DisplayMap.Children.Add(Tile(s.Device.Split(' ')[1], s.Name, s, s.Group == ScreenGroup.Audience ? 176 : 150, s.Group == ScreenGroup.Audience ? 108 : 92));
        foreach (var s in Live.Screens.Where(s => s.IsVirtual))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(new FontIcon { Glyph = "\uE968", FontSize = 12 });
            row.Children.Add(new TextBlock { Text = $"{s.Name} · NDI", Style = (Style)res["CaptionTextBlockStyle"], MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis });
            var chip = new ContentPresenter
            {
                Style = StateStyle(s, "ScreenChipOffStyle"), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 3, 12, 4), Content = row,
            };
            ToolTipService.SetToolTip(chip, $"{s.Name}: virtual {s.Group.ToString().ToLowerInvariant()} output{(Live.OffReason(s) is { } r ? $" · {r}" : "")}");
            VirtualMap.Children.Add(chip);
        }
    }

    FrameworkElement Tile(string number, string name, Screen? s, double w, double h)
    {
        var res = Application.Current.Resources;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0) };
        text.Children.Add(new TextBlock { Text = number, Style = (Style)res["TitleTextBlockStyle"], HorizontalAlignment = HorizontalAlignment.Center });
        text.Children.Add(new TextBlock { Text = name, Style = (Style)res["CaptionTextBlockStyle"], HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var tile = new ContentPresenter
        {
            Style = StateStyle(s, "ScreenOffStyle"), Width = w, Height = h, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = text,
        };
        ToolTipService.SetToolTip(tile, s is null ? "Display 1: this computer's screen" : $"{s.Name}: {s.Group} · {s.Device}{(Live.OffReason(s) is { } r ? $" · {r}" : "")}");
        return tile;
    }

    /// <summary>The group's color while the screen sends; otherwise the neutral style named by <paramref name="off"/>.</summary>
    Style StateStyle(Screen? s, string off) => (Style)Resources[s is not null && Live.IsSending(s)
        ? s.Group == ScreenGroup.Audience ? "ScreenAudienceOnStyle" : "ScreenStageOnStyle"
        : off];

    void OnLayoutInvoked(ItemsView sender, ItemsViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not StageLayout l) return;
        EditPage.PendingTab = 2;
        EditPage.PendingLayout = l.Name;
        if (App.Window?.Content is FrameworkElement root && root.FindName("Nav") is NavigationView nav) nav.SelectedItem = nav.MenuItems[1];
    }
}
