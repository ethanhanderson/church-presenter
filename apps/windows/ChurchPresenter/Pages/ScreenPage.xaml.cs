using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Screens › one screen. The parameter is the <see cref="Screen"/>.</summary>
public sealed partial class ScreenPage : Page
{
    Screen _s = null!;
    bool _filling;
    readonly LiveState _live = LiveState.Current;
    static readonly string[] Fits = ["Fill with the background", "Black bars", "Stretch the picture"];
    static readonly string[] FitHelp = ["The words keep their shape, and the background goes to every edge.", "The whole picture is 16:9, with bars beside it.", "Nothing is cut off, but people and letters look wide or thin."];
    static readonly (string Name, string Hex)[] Colors = [("Black", "#000000"), ("Green", "#00B140"), ("Blue", "#0047BB"), ("White", "#FFFFFF")];

    public ScreenPage()
    {
        InitializeComponent();
        FitBox.ItemsSource = Fits;
        AddOutput.Flyout = OutputPicker.Make(() => _s, offerNone: false, o => { if (o is not null) Put(_s.Outputs.Append(o)); });
        foreach (var (name, hex) in Colors)
        {
            var b = new Button { Content = name };
            b.Click += (_, _) => BackgroundPicker.Color = Ui.ParseColor(hex);
            BackgroundPresets.Children.Add(b);
        }
        Loaded += (_, _) => { _live.OutputChanged += Refresh; OutputWindows.Changed += Refresh; Refresh(); };
        Unloaded += (_, _) => { _live.OutputChanged -= Refresh; OutputWindows.Changed -= Refresh; };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _s = e.Parameter as Screen ?? _live.Screens[0];
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Screens, SettingsNav.Screen(_s));
        LookCard.Header = _s.LookHeader;
        LookCard.Description = _s.LookDescription;
        AutomationProperties.SetName(LookBox, _s.LookHeader);
        BackgroundCard.Visibility = Ui.Vis(_s.Group == ScreenGroup.Audience);
        NameBox.Text = _s.Name;
        Preview.Screen = _s;
        Refresh();
    }

    /// <summary>The page follows the screen: the title bar, a macro or an agent can change it while this is open.</summary>
    void Refresh()
    {
        if (!_live.Screens.Contains(_s))
        {
            // Removed somewhere else, or another library opened.
            if (IsLoaded) SettingsNav.Open(Frame, SettingsNav.Screens);
            return;
        }
        _filling = true;
        OnSwitch.IsOn = _s.IsEnabled;
        if (NameBox.FocusState == FocusState.Unfocused) NameBox.Text = _s.Name;
        var looks = _s.LookOptions;
        if (LookBox.ItemsSource is not string[] shown || !shown.SequenceEqual(looks)) LookBox.ItemsSource = looks;
        LookBox.SelectedItem = _s.Look;
        var color = Ui.ParseColor(_s.Background);
        BackgroundSwatch.Background = Ui.Brush(color);
        BackgroundText.Text = Colors.FirstOrDefault(c => c.Hex == _s.Background).Name ?? _s.Background;
        AutomationProperties.SetName(BackgroundButton, $"Background color, {BackgroundText.Text}");
        if (BackgroundPicker.Color != color) BackgroundPicker.Color = color;
        var a = _s.Arrangement;
        FitBox.SelectedIndex = (int)a.Fit;
        FitCard.Description = FitHelp[(int)a.Fit];
        WallCard.Visibility = Ui.Vis(_s.Outputs.Count(o => o.Kind == OutputKind.Display) > 1);
        WallSwitch.IsOn = a.IsWide;
        int count = _s.Outputs.Count(o => o.Kind == OutputKind.Display);
        var rows = Enumerable.Range(1, Math.Clamp(count, 1, Arrangement.MaxRows)).Select(r => RowsText(new Arrangement(Rows: r).Split(count))).ToArray();
        if (RowsBox.ItemsSource is not string[] had || !had.SequenceEqual(rows)) RowsBox.ItemsSource = rows;
        RowsBox.SelectedIndex = Math.Min(a.Rows, rows.Length) - 1;
        RowsBox.IsEnabled = a.IsWide;
        OverlapSlider.Value = a.Overlap * 100;
        OverlapText.Text = $"{a.Overlap * 100:0.#} %";
        CurveSlider.Value = a.Curve;
        CurveText.Text = $"{a.Curve:0.0}";
        CurveSlider.IsEnabled = a.IsWide && a.Overlap > 0;
        OverlapSlider.IsEnabled = a.IsWide;
        RemoveCard.IsEnabled = _live.Screens.Count > 1;
        RemoveCard.Description = _live.Screens.Count > 1 ? "Ctrl+Z brings it back." : "The app needs one screen.";
        _filling = false;
        ShowPreview();
        ShowOutputs();
    }

    /// <summary>"1 row of 4", "2 rows of 2", or "2 rows: 3 and 2".</summary>
    static string RowsText(int[] rows) => rows.Length == 1 ? $"1 row of {rows[0]}"
        : rows.Distinct().Count() == 1 ? $"{rows.Length} rows of {rows[0]}"
        : $"{rows.Length} rows: {string.Join(", ", rows[..^1])}{(rows.Length > 2 ? "," : "")} and {rows[^1]}";

    void ShowPreview()
    {
        double shape = _s.Shape, w = Math.Min(900, 220 * shape), h = w / shape;
        (PreviewHost.Width, PreviewHost.Height) = (w, h);
        WallEdges.Children.Clear();
        if (!_s.IsWall) return;
        foreach (var o in _s.Outputs.Where(o => o.Kind == OutputKind.Display))
        {
            var slice = _s.Slice(o);
            double one = h / slice.High;
            var edge = new Rectangle { Width = Screen.ShapeOf(o) * one, Height = one, Style = (Style)Application.Current.Resources["WallEdgeStyle"] };
            Canvas.SetLeft(edge, slice.X * one);
            Canvas.SetTop(edge, slice.Y * one);
            WallEdges.Children.Add(edge);
        }
    }

    string _shownOutputs = "";

    /// <summary>One card for each output: what it is, its state, and what can be done with it. A display opens its own page.</summary>
    void ShowOutputs()
    {
        var now = string.Join("|", _s.Outputs.Select(o => $"{o.Id}{o.Label}{OutputWindows.StateOf(_s, o)}{Adjusted(o)}")) + _s.IsWall + _s.Arrangement.Rows;
        if (now == _shownOutputs) return;
        _shownOutputs = now;
        NoOutputs.Visibility = Ui.Vis(_s.Outputs.Count == 0);
        OutputCards.Children.Clear();
        foreach (var o in _s.Outputs) OutputCards.Children.Add(CardOf(o));
    }

    static string Adjusted(ScreenOutput o) => (o.Key switch { OutputKey.Fill => " · fill for a mixer", OutputKey.Key => " · key for a mixer", _ => "" }) + (o.DelayMs > 0 ? $" · {o.DelayMs} ms later" : "") + (o.Corners is { IsStraight: false }, o.Color is { } c && c != OutputColor.None) switch
    {
        (true, true) => " · corners and color set",
        (true, false) => " · corners set",
        (false, true) => " · color set",
        _ => "",
    };

    SettingsCard CardOf(ScreenOutput o)
    {
        var state = OutputWindows.StateOf(_s, o);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        void Action(string glyph, string name, string id, Action act, bool enabled = true)
        {
            var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 14 }, Height = 32, IsEnabled = enabled };
            ToolTipService.SetToolTip(b, name);
            AutomationProperties.SetName(b, $"{name}, {o.ShortName}");
            AutomationProperties.SetAutomationId(b, id);
            b.Click += (_, _) => act();
            row.Children.Add(b);
        }
        if (state == OutputState.Closed)
        {
            var open = new Button { Content = "Open window" };
            AutomationProperties.SetAutomationId(open, "OpenOutputWindow");
            open.Click += (_, _) => OutputWindows.OpenAgain(o);
            row.Children.Add(open);
        }
        if (_s.IsWall && o.Kind == OutputKind.Display) Action("\uE72B", _s.PlaceOf(o).Row == 0 ? "Move to the left" : "Move back one place", "MoveOutput", () => MoveBack(o), _s.Outputs.First(x => x.Kind == OutputKind.Display) != o);
        Action("\uE74D", "Remove this output", "RemoveOutput", () =>
        {
            _live.EditOutputs($"Remove {o.ShortName}", _s, _s.Outputs.Where(x => x.Id != o.Id));
            _live.Announce($"{o.ShortName} is not an output of {_s.Name} any more. Press Ctrl+Z to undo.");
        });
        var card = new NavCard();
        card.Header = o.Label;
        card.Description = state switch
        {
            OutputState.Off => "The screen is off",
            OutputState.Waits => "Not connected. The picture comes when this display does",
            OutputState.Closed => "You closed this window",
            _ => o.Kind == OutputKind.Window ? "A window to rehearse with. Move it anywhere" : "Shows the screen now",
        } + PlaceText(o) + Adjusted(o);
        card.HeaderIcon = new FontIcon { Glyph = state == OutputState.Waits ? "\uE7BA" : o.Kind == OutputKind.Window ? "\uE737" : "\uE7F4" };
        card.Content = row;
        AutomationProperties.SetName(card, o.Label);
        AutomationProperties.SetAutomationId(card, "OutputCard");
        card.Opened += (_, _) => SettingsNav.Open(Frame, typeof(OutputPage), new OutputPage.Of(_s, o.Id));
        return card;
    }

    /// <summary>Where a display is on a wall with rows.</summary>
    string PlaceText(ScreenOutput o) => _s.IsWall && _s.Arrangement.Rows > 1 && o.Kind == OutputKind.Display && _s.PlaceOf(o) is var (row, at) ? $" · row {row + 1}, place {at + 1}" : "";

    void MoveBack(ScreenOutput o)
    {
        var list = _s.Outputs.ToList();
        int at = list.IndexOf(o), before = list.FindLastIndex(Math.Max(0, at - 1), x => x.Kind == OutputKind.Display);
        if (at < 1 || before < 0) return;
        (list[at], list[before]) = (list[before], list[at]);
        Put(list);
    }

    void Put(IEnumerable<ScreenOutput> outputs) => _live.SetOutputs(_s, outputs);

    void OnOnToggled(object sender, RoutedEventArgs e) { if (!_filling) _s.IsEnabled = OnSwitch.IsOn; }

    void OnLookChanged(object sender, SelectionChangedEventArgs e) { if (!_filling && LookBox.SelectedItem is string look) _live.UseLook(_s, look); }

    void OnBackgroundPicked(ColorPicker sender, ColorChangedEventArgs e) { if (!_filling) _s.Background = $"#{e.NewColor.R:X2}{e.NewColor.G:X2}{e.NewColor.B:X2}"; }

    void OnSlider(object sender, RangeBaseValueChangedEventArgs e) => OnArrangement(sender, e);

    void OnArrangement(object sender, RoutedEventArgs e)
    {
        if (_filling || _s is null || FitBox.SelectedIndex < 0 || RowsBox.SelectedIndex < 0) return;
        // Read the controls first: each change of the screen fills them again.
        var next = new Arrangement((PictureFit)FitBox.SelectedIndex, WallSwitch.IsOn, OverlapSlider.Value / 100, CurveSlider.Value, RowsBox.SelectedIndex + 1);
        // Fewer displays now than rows: the number stays, for when the others come back.
        if (_s.Arrangement.Rows > RowsBox.Items.Count && next.Rows == RowsBox.Items.Count) next = next with { Rows = _s.Arrangement.Rows };
        if (next.IsWide && !_s.Arrangement.IsWide)
        {
            var (outputs, rows) = _s.AsTheyStand();
            next = next with { Rows = rows };
            Put(outputs);
            WallCard.IsExpanded = true;
        }
        _s.Arrangement = next;
    }

    void OnNameLeft(object sender, RoutedEventArgs e) => Rename();
    void OnNameKey(object sender, KeyRoutedEventArgs e) { if (e.Key == Windows.System.VirtualKey.Enter) { Rename(); e.Handled = true; } }

    /// <summary>An empty name keeps the old one, and a name that another screen has gets a number.</summary>
    void Rename()
    {
        var before = _s.Name;
        NameBox.Text = _live.RenameScreen(_s, NameBox.Text);
        if (_s.Name != before) SettingsNav.Name(Crumbs, _s.Name);
    }

    void OnRemove(object sender, RoutedEventArgs e)
    {
        if (_live.RemoveScreen(_s)) SettingsNav.Open(Frame, SettingsNav.Screens);
    }
}
