using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Screens: the display map, then the audience and stage groups with a card for each screen.</summary>
public sealed partial class ScreensSettingsPage : Page
{
    public LiveState Live { get; } = LiveState.Current;
    bool _filling;

    public ScreensSettingsPage()
    {
        InitializeComponent();
        AddAudience.Flyout = AddMenu(ScreenGroup.Audience);
        AddStage.Flyout = AddMenu(ScreenGroup.Stage);
        foreach (var (kind, name, use) in TestPattern.All) PatternGallery.Items.Add(PatternTile(kind, name, use));
        PatternColorBox.ItemsSource = Solids.Select(c => c.Name).ToArray();
        Loaded += (_, _) =>
        {
            Live.OutputChanged += Refresh;
            Live.Screens.CollectionChanged += OnScreensChanged;
            OutputWindows.Changed += ShowPattern;
            Rebind();
        };
        Unloaded += (_, _) => { Live.OutputChanged -= Refresh; Live.Screens.CollectionChanged -= OnScreensChanged; OutputWindows.Changed -= ShowPattern; };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Screens);

    void OnScreensChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => DispatcherQueue.TryEnqueue(Rebind);

    void Rebind()
    {
        AudienceScreens.ItemsSource = Live.ScreensIn(ScreenGroup.Audience).ToList();
        StageScreens.ItemsSource = Live.ScreensIn(ScreenGroup.Stage).ToList();
        _map = "";
        Refresh();
        ShowPattern();
    }

    void Refresh()
    {
        AudienceCard.Description = $"Slides, media, props and messages · {Live.GroupSummary(ScreenGroup.Audience)}";
        StageCard.Description = $"Stage layouts with current and next slide, clock and timers · {Live.GroupSummary(ScreenGroup.Stage)}";
        DrawMap();
    }

    void OnScreenOpened(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is Screen s) SettingsNav.Open(Frame, typeof(ScreenPage), s);
    }

    /// <summary>Adds a screen on the display that the operator chooses, and opens its page.</summary>
    Flyout AddMenu(ScreenGroup group) => OutputPicker.Make(() => null, offerNone: true, output =>
    {
        var s = Live.AddScreen(group);
        if (output is not null) Live.SetOutputs(s, new[] { output });
        SettingsNav.Open(Frame, typeof(ScreenPage), s);
    });

    // ---- Display map ----
    string _map = "";

    /// <summary>
    /// The displays to scale, as Windows has them side by side. The output changes many times in a service, and the map only when a
    /// display or a screen does, so a menu that is open here stays open.
    /// </summary>
    void DrawMap()
    {
        var here = App.Window is { } w ? Displays.Of(w.AppWindow) : null;
        var now = string.Join("|", Displays.All.Select(d => $"{d}{d == here}{Live.ScreenOn(d.Id) is { } s}{Live.ScreenOn(d.Id)?.Name}{Live.ScreenOn(d.Id)?.IsEnabled}"));
        if (now == _map) return;
        _map = now;
        DisplayMap.Children.Clear();
        if (Displays.All.Count == 0) return;
        int left = Displays.All.Min(d => d.Bounds.X), top = Displays.All.Min(d => d.Bounds.Y);
        double wide = Displays.All.Max(d => d.Bounds.X + d.Bounds.Width) - left, high = Displays.All.Max(d => d.Bounds.Y + d.Bounds.Height) - top;
        double k = Math.Min(760 / wide, 220 / high);
        (DisplayMap.Width, DisplayMap.Height) = (wide * k, high * k);
        foreach (var d in Displays.All)
        {
            var tile = Tile(d, d == here, d.Bounds.Width * k - 4, d.Bounds.Height * k - 4);
            Canvas.SetLeft(tile, (d.Bounds.X - left) * k + 2);
            Canvas.SetTop(tile, (d.Bounds.Y - top) * k + 2);
            DisplayMap.Children.Add(tile);
        }
    }

    Button Tile(Display d, bool here, double w, double h)
    {
        var res = Application.Current.Resources;
        var screen = Live.ScreenOn(d.Id);
        var use = screen?.Name ?? (here ? "This window" : "No screen");
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        // A flat display has room for one line of text beside its number.
        bool flat = h < 64;
        if (flat) (text.Orientation, text.Spacing, text.HorizontalAlignment) = (Orientation.Horizontal, 8, HorizontalAlignment.Center);
        void Line(string t, string style) => text.Children.Add(new TextBlock { Text = t, Style = (Style)res[style], HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        Line(d.Number.ToString(), flat ? "BodyStrongTextBlockStyle" : "SubtitleTextBlockStyle");
        Line(use, "BodyStrongTextBlockStyle");
        if (h > 100) Line($"{d.Name} · {d.Size}", "CaptionTextBlockStyle");
        var tile = new Button
        {
            Width = w, Height = h, Content = text,
            Style = (Style)Resources[screen is { IsEnabled: true } ? screen.Group == ScreenGroup.Audience ? "AudienceTileStyle" : "StageTileStyle" : "DisplayTileStyle"],
        };
        var state = $"{d.Label}: {(screen is null ? "no screen" : $"{screen.Name}{(Live.OffReason(screen) is { } r ? $", {r}" : "")}")}{(here ? ". This window is here" : "")}";
        ToolTipService.SetToolTip(tile, state);
        AutomationProperties.SetName(tile, state);
        AutomationProperties.SetAutomationId(tile, $"DisplayTile{d.Number}");
        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Bottom };
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            var user = Live.ScreenOn(d.Id);
            void Choice(string name, Screen? s)
            {
                var item = new RadioMenuFlyoutItem { Text = name, GroupName = "Tile" + d.Id, IsChecked = s == user };
                item.Click += (_, _) => Choose(d, s);
                menu.Items.Add(item);
            }
            Choice("No screen", null);
            menu.Items.Add(new MenuFlyoutSeparator());
            foreach (var s in Live.Screens) Choice(s.Name, s);
        };
        tile.Flyout = menu;
        return tile;
    }

    /// <summary>Gives a display to a screen. Its other outputs stay, so one screen can go to two displays.</summary>
    void Choose(Display d, Screen? to)
    {
        var from = Live.ScreenOn(d.Id);
        if (from == to) return;
        if (to is null) Live.SetOutputs(from!, from!.Outputs.Where(o => o.Display != d.Id));
        else Live.SetOutputs(to, to.Outputs.Append(OutputPicker.On(d)));
    }

    void OnIdentify(object sender, RoutedEventArgs e) => OutputWindows.Identify();

    // ---- Test pattern ----
    sealed record Entry(string Key, string Name) { public override string ToString() => Name; }
    static readonly (string Name, string Hex)[] Solids = [("White", "#FFFFFF"), ("Gray", "#808080"), ("Black", "#000000"), ("Red", "#FF0000"), ("Green", "#00FF00"), ("Blue", "#0000FF")];

    static GridViewItem PatternTile(PatternKind kind, string name, string use)
    {
        var res = Application.Current.Resources;
        var tile = new StackPanel { Width = 128, Padding = new Thickness(4, 4, 4, 8), Spacing = 2 };
        tile.Children.Add(new Border { Style = (Style)res["CardBorderStyle"], Width = 120, Height = 67.5, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 0, 4), Child = new TestPattern(kind, "", kind == PatternKind.Words ? "" : name).Draw(name, PictureSlice.Normal, "") });
        tile.Children.Add(new TextBlock { Text = name, Style = (Style)res["BodyTextBlockStyle"] });
        tile.Children.Add(new TextBlock { Text = use, Style = (Style)res["SecondaryCaptionTextStyle"], TextWrapping = TextWrapping.Wrap });
        var item = new GridViewItem { Content = tile, Tag = kind, VerticalContentAlignment = VerticalAlignment.Top };
        AutomationProperties.SetName(item, $"{name}, {use}");
        AutomationProperties.SetAutomationId(item, $"Pattern{kind}");
        return item;
    }

    PatternKind ChosenKind => (PatternGallery.SelectedItem as GridViewItem)?.Tag is PatternKind k ? k : PatternKind.Grid;

    /// <summary>The choices follow the pattern that is on, because the bar at the top of the window or another page can change it.</summary>
    void ShowPattern()
    {
        _filling = true;
        var p = OutputWindows.Pattern;
        if (p is not null || PatternGallery.SelectedIndex < 0) PatternGallery.SelectedIndex = Array.FindIndex(TestPattern.All, x => x.Kind == (p?.Kind ?? PatternKind.Grid));
        if (p is not null || PatternColorBox.SelectedIndex < 0) PatternColorBox.SelectedIndex = Math.Max(0, Array.FindIndex(Solids, c => c.Hex == p?.Color));
        var was = p?.Screen ?? (PatternScreenBox.SelectedItem as Entry)?.Key ?? "";
        var entries = Live.Screens.Select(s => new Entry(s.Key, s.Name)).Prepend(new Entry("", "Every screen")).ToList();
        if (PatternScreenBox.ItemsSource is not List<Entry> old || !old.SequenceEqual(entries)) PatternScreenBox.ItemsSource = entries;
        PatternScreenBox.SelectedItem = ((List<Entry>)PatternScreenBox.ItemsSource).FirstOrDefault(x => x.Key == was) ?? entries[0];
        if (p is not null && PatternTextBox.Text != p.Text) PatternTextBox.Text = p.Text;
        PatternSwitch.IsOn = p is not null;
        ShowPatternChoices();
        _filling = false;
    }

    void ShowPatternChoices()
    {
        PatternColorCard.Visibility = Ui.Vis(ChosenKind == PatternKind.Solid);
        PatternTextCard.Visibility = Ui.Vis(ChosenKind != PatternKind.Solid);
        PatternTextCard.Description = ChosenKind == PatternKind.Words ? "The words to read. Empty shows a Bible verse." : "In the middle of the pattern. Empty shows the name of the screen.";
    }

    void OnPattern(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        ShowPatternChoices();
        OutputWindows.Pattern = PatternSwitch.IsOn ? new(ChosenKind, (PatternScreenBox.SelectedItem as Entry)?.Key ?? "", PatternTextBox.Text, Solids[Math.Max(0, PatternColorBox.SelectedIndex)].Hex) : null;
    }
}
