using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Screens: the display map, then the audience and stage groups with a card for each screen.</summary>
public sealed partial class ScreensSettingsPage : Page
{
    public LiveState Live { get; } = LiveState.Current;

    public ScreensSettingsPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Live.OutputChanged += Refresh;
            Live.ServiceChanged += Rebind;
            Rebind();
        };
        Unloaded += (_, _) => { Live.OutputChanged -= Refresh; Live.ServiceChanged -= Rebind; };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Screens);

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
}
