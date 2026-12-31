using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Screens › a screen › one display of it. The parameter is an <see cref="Of"/>.</summary>
public sealed partial class OutputPage : Page
{
    public sealed record Of(Screen Screen, Guid Id) { public ScreenOutput? Output => Screen.Outputs.FirstOrDefault(o => o.Id == Id); }

    static readonly string[] CornerNames = ["Top left", "Top right", "Bottom right", "Bottom left"];

    readonly LiveState _live = LiveState.Current;
    readonly OutputView _pane = new();
    readonly Thumb[] _corners = new Thumb[4];
    readonly NumberBox[] _x = new NumberBox[4], _y = new NumberBox[4];
    readonly List<(Slider Slider, TextBlock Text, Func<OutputColor, double> Get, Func<OutputColor, double, OutputColor> Set, Func<double, string> Say)> _colors = [];
    Of _of = null!;
    bool _filling;

    public OutputPage()
    {
        InitializeComponent();
        PaneHost.Children.Add(_pane);
        ChangeButton.Flyout = OutputPicker.Make(() => _of.Screen, offerNone: false, to => { if (to is not null && _of.Output is { } o) Put(o with { Display = to.Display, DisplayName = to.DisplayName }); }, offerWindow: false);
        for (int i = 0; i < 4; i++) AddCorner(i);
        AddColor("Red", 0, 100, 1, c => c.Red * 100, (c, v) => c with { Red = v / 100 }, v => $"{v:0} %");
        AddColor("Green", 0, 100, 1, c => c.Green * 100, (c, v) => c with { Green = v / 100 }, v => $"{v:0} %");
        AddColor("Blue", 0, 100, 1, c => c.Blue * 100, (c, v) => c with { Blue = v / 100 }, v => $"{v:0} %");
        AddColor("Middle tones", OutputColor.MinGamma, OutputColor.MaxGamma, 0.05, c => c.Gamma, (c, v) => c with { Gamma = Math.Round(v, 2) }, v => $"{v:0.00}");
        AddColor("Black level", 0, OutputColor.MaxBlack * 100, 0.5, c => c.Black * 100, (c, v) => c with { Black = v / 100 }, v => $"{v:0.#} %");
        BitsBox.ItemsSource = ScreenOutput.Depths.Select(b => $"{b} bits").ToArray();
        KeyBox.ItemsSource = new[] { "Normal picture", "Fill: the layers on black", "Key: where the layers are" };
        DelayBox.Maximum = ScreenOutput.MaxDelay;
        Loaded += (_, _) => { _live.OutputChanged += Refresh; OutputWindows.Changed += Refresh; Refresh(); };
        Unloaded += (_, _) =>
        {
            _live.OutputChanged -= Refresh;
            OutputWindows.Changed -= Refresh;
            // The grid is for this page. It must not stay on the screens when the operator goes on.
            if (GridSwitch.IsOn) OutputWindows.Pattern = null;
        };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _of = (Of)e.Parameter;
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Screens, SettingsNav.Screen(_of.Screen), SettingsNav.Output(_of));
        Refresh();
    }

    void AddCorner(int i)
    {
        var thumb = _corners[i] = new Thumb { Style = (Style)Resources["CornerStyle"] };
        AutomationProperties.SetName(thumb, $"{CornerNames[i]} corner");
        AutomationProperties.SetAutomationId(thumb, $"Corner{i}");
        ToolTipService.SetToolTip(thumb, "Drag, or use the arrow keys. Hold Shift for 10 pixels.");
        thumb.DragDelta += (_, e) => MoveBy(i, e.HorizontalChange / _pane.Width, e.VerticalChange / _pane.Height);
        thumb.KeyDown += (_, e) =>
        {
            var (x, y) = e.Key switch { VirtualKey.Left => (-1, 0), VirtualKey.Right => (1, 0), VirtualKey.Up => (0, -1), VirtualKey.Down => (0, 1), _ => (0, 0) };
            if ((x, y) == (0, 0)) return;
            int step = Ui.KeyHeld(VirtualKey.Shift) ? 10 : 1;
            MoveBy(i, x * step / Pixels.W, y * step / Pixels.H);
            e.Handled = true;
        };
        Corners.Children.Add(thumb);

        NumberBox Box(string axis)
        {
            var box = new NumberBox { MinWidth = 132, SmallChange = 1, LargeChange = 10, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten };
            AutomationProperties.SetName(box, $"{CornerNames[i]} corner, {axis}");
            AutomationProperties.SetAutomationId(box, $"Corner{i}{axis[0]}");
            box.ValueChanged += (_, _) => { if (!_filling && !double.IsNaN(_x[i].Value) && !double.IsNaN(_y[i].Value)) Move(i, _x[i].Value / Pixels.W, _y[i].Value / Pixels.H); };
            return box;
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        TextBlock Axis(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Axis("Right"));
        row.Children.Add(_x[i] = Box("X, pixels to the right"));
        row.Children.Add(Axis("Down"));
        row.Children.Add(_y[i] = Box("Y, pixels down"));
        CornersCard.Items.Add(new SettingsCard { Header = CornerNames[i], Content = row });
    }

    void AddColor(string name, double min, double max, double step, Func<OutputColor, double> get, Func<OutputColor, double, OutputColor> set, Func<double, string> say)
    {
        var slider = new Slider { Width = 240, Minimum = min, Maximum = max, StepFrequency = step, SmallChange = step, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(slider, name);
        AutomationProperties.SetAutomationId(slider, "Color" + name.Replace(" ", ""));
        slider.ValueChanged += (_, e) => { if (!_filling && _of.Output is { } o) Put(o with { Color = set(o.Color ?? OutputColor.None, e.NewValue) is var c && c == OutputColor.None ? null : c }); };
        var text = new TextBlock { MinWidth = 48, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        ColorCard.Items.Add(new SettingsCard { Header = name, Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { slider, text } } });
        _colors.Add((slider, text, get, set, say));
    }

    /// <summary>The pixels of the display. A display that is not connected counts as Full HD.</summary>
    (double W, double H) Pixels => _of.Output?.Connected is { } d ? (d.Bounds.Width, d.Bounds.Height) : (1920, 1080);

    void Refresh()
    {
        if (!_live.Screens.Contains(_of.Screen) || _of.Output is not { } o)
        {
            if (IsLoaded) SettingsNav.Open(Frame, _live.Screens.Contains(_of.Screen) ? SettingsNav.Screen(_of.Screen) : SettingsNav.Screens);
            return;
        }
        _filling = true;
        var (w, h) = Pixels;
        double shape = w / h, pw = Math.Min(620, 300 * shape), ph = pw / shape;
        (_pane.Width, _pane.Height) = (pw, ph);
        (Corners.Width, Corners.Height) = (pw * (1 + 2 * CornerPin.Out) + 24, ph * (1 + 2 * CornerPin.Out) + 24);
        (_pane.Screen, _pane.Output) = (_of.Screen, o);
        DisplayCard.Description = o.Label + (OutputWindows.StateOf(_of.Screen, o) switch { OutputState.Waits => ". Not connected", OutputState.Off => ". The screen is off", _ => "" });
        // A window to rehearse with has no display to adjust.
        bool isDisplay = o.Kind == OutputKind.Display;
        foreach (var part in new FrameworkElement[] { Corners, ChangeButton, GridCard, BitsCard, CornersCard, ColorCard }) part.Visibility = Ui.Vis(isDisplay);
        KeyBox.SelectedIndex = (int)o.Key;
        DelayBox.Value = o.DelayMs;
        var pins = (o.Corners ?? new()).All;
        (double X, double Y)[] at = [(0, 0), (1, 0), (1, 1), (0, 1)];
        for (int i = 0; i < 4; i++)
        {
            Canvas.SetLeft(_corners[i], (CornerPin.Out + at[i].X + pins[i].X) * pw);
            Canvas.SetTop(_corners[i], (CornerPin.Out + at[i].Y + pins[i].Y) * ph);
            _x[i].Value = Math.Round(pins[i].X * w);
            _y[i].Value = Math.Round(pins[i].Y * h);
        }
        ResetCorners.IsEnabled = o.Corners is { IsStraight: false };
        var color = o.Color ?? OutputColor.None;
        foreach (var (slider, text, get, _, say) in _colors) { slider.Value = get(color); text.Text = say(get(color)); }
        ResetColor.IsEnabled = color != OutputColor.None;
        BitsBox.SelectedIndex = Math.Max(0, Array.IndexOf(ScreenOutput.Depths, o.Bits));
        BitsCard.Description = "10 bits make fades and soft gradients smoother. " + (o.Connected?.Bits switch
        {
            null or 0 => "Only a display that gets 10 bits from Windows shows them.",
            >= 10 and var b => $"Windows sends {b} bits to this display now.",
            var b => $"Windows sends {b} bits to this display now, so 10 would change little. The graphics card's own settings can change that.",
        });
        GridSwitch.IsOn = OutputWindows.Pattern is { Kind: PatternKind.Grid } p && p.Screen == _of.Screen.Key;
        _filling = false;
    }

    void MoveBy(int corner, double x, double y)
    {
        var pin = (_of.Output?.Corners ?? new()).All[corner];
        Move(corner, pin.X + x, pin.Y + y);
    }

    void Move(int corner, double x, double y)
    {
        if (_of.Output is not { } o) return;
        var next = (o.Corners ?? new()).With(corner, x, y);
        Put(o with { Corners = next.IsStraight ? null : next });
        // A value at the limit does not change the output, so the box has to be put back here.
        Refresh();
    }

    void Put(ScreenOutput next) => _live.SetOutputs(_of.Screen, _of.Screen.Outputs.Select(o => o.Id == next.Id ? next : o));

    void OnGrid(object sender, RoutedEventArgs e) { if (!_filling) OutputWindows.Pattern = GridSwitch.IsOn ? new(PatternKind.Grid, _of.Screen.Key, "") : null; }
    void OnBits(object sender, SelectionChangedEventArgs e) { if (!_filling && BitsBox.SelectedIndex >= 0 && _of.Output is { } o) Put(o with { Bits = ScreenOutput.Depths[BitsBox.SelectedIndex] }); }
    void OnKey(object sender, SelectionChangedEventArgs e) { if (!_filling && KeyBox.SelectedIndex >= 0 && _of.Output is { } o) Put(o with { Key = (OutputKey)KeyBox.SelectedIndex }); }
    void OnDelay(NumberBox sender, NumberBoxValueChangedEventArgs e) { if (!_filling && _of.Output is { } o) Put(o with { DelayMs = double.IsNaN(sender.Value) ? 0 : (int)Math.Round(sender.Value) }); }
    void OnResetCorners(object sender, RoutedEventArgs e) { if (_of.Output is { Corners: not null } o) Reset("corners", o with { Corners = null }); }
    void OnResetColor(object sender, RoutedEventArgs e) { if (_of.Output is { Color: not null } o) Reset("color", o with { Color = null }); }

    /// <summary>A reset throws away work that takes minutes in the room, so Ctrl+Z brings it back.</summary>
    void Reset(string what, ScreenOutput next)
    {
        _live.EditOutputs($"Reset the {what} of {next.ShortName}", _of.Screen, _of.Screen.Outputs.Select(o => o.Id == next.Id ? next : o));
        _live.Announce($"The {what} of {next.ShortName} {(what == "color" ? "is" : "are")} reset. Press Ctrl+Z to undo.");
    }
}
