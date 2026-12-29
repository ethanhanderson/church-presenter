using System.Globalization;
using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>
/// A field for each input of a shader: a slider with a number, a color, a switch or a list. Every place that sets shader values shows
/// this control. The button beside a number lets it change by itself, and the fields of a <see cref="Follow"/> take the place of its slider.
/// Ensures: Changed comes only from the user, and a value that is the default of the code is not in the values.
/// </summary>
public sealed partial class ShaderFields : StackPanel
{
    IReadOnlyList<ShaderInput> _inputs = [];
    ShaderValues _values = ShaderValues.None;
    readonly List<Action> _load = [];
    readonly HyperlinkButton _reset = new() { Content = "Reset to default", Padding = new(0) };
    bool _loading;

    public event Action<ShaderValues>? Changed;

    /// <summary>A number can change by itself. False where nothing goes live, as for a transition.</summary>
    public bool CanFollow { get; set { if (field == value) return; field = value; Build(_inputs); Load(); } } = true;

    public ShaderFields()
    {
        Spacing = 12;
        AutomationProperties.SetAutomationId(_reset, "ValuesReset");
        _reset.Click += (_, _) => { Put(ShaderValues.None); Load(); };
    }

    public void Show(IReadOnlyList<ShaderInput> inputs, ShaderValues? values)
    {
        _values = values ?? ShaderValues.None;
        if (!inputs.SequenceEqual(_inputs, SameInput.Instance)) Build(inputs);
        Load();
    }

    /// <summary>A record compares its list of choices by reference, and each read of the code makes a new list.</summary>
    sealed class SameInput : IEqualityComparer<ShaderInput>
    {
        public static readonly SameInput Instance = new();
        public bool Equals(ShaderInput? a, ShaderInput? b) => a! with { Choices = null } == b! with { Choices = null } && (a.Choices ?? []).SequenceEqual(b.Choices ?? []);
        public int GetHashCode(ShaderInput i) => i.Name.GetHashCode();
    }

    void Build(IReadOnlyList<ShaderInput> inputs)
    {
        _inputs = inputs;
        _load.Clear();
        Children.Clear();
        foreach (var i in inputs)
            Children.Add(i.Kind switch { InputKind.Number => Number(i), InputKind.Color => ColorOf(i), InputKind.Switch => Switch(i), _ => Choice(i) });
        if (inputs.Count > 0) Children.Add(_reset);
        Visibility = Ui.Vis(inputs.Count > 0);
    }

    void Load()
    {
        _loading = true;
        foreach (var load in _load) load();
        _loading = false;
        _reset.IsEnabled = _values.Count > 0;
    }

    string Of(ShaderInput i) => _values[i.Name] ?? i.Default;

    void Set(ShaderInput i, string value) { if (!_loading) Put(_values.With(i.Name, value == i.Default ? null : value)); }

    void Put(ShaderValues values)
    {
        if (values.Equals(_values)) return;
        _values = values;
        _reset.IsEnabled = values.Count > 0;
        Changed?.Invoke(values);
    }

    static T Named<T>(T field, ShaderInput i, string more = "") where T : FrameworkElement
    {
        AutomationProperties.SetAutomationId(field, "Value" + i.Name + more);
        AutomationProperties.SetName(field, i.Label);
        return field;
    }

    static Grid Line(ShaderInput i, FrameworkElement field)
    {
        var line = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new(), new() { Width = GridLength.Auto } } };
        line.Children.Add(new TextBlock { Text = i.Label, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(field, 1);
        line.Children.Add(field);
        return line;
    }

    StackPanel Number(ShaderInput i)
    {
        double range = i.Max - i.Min, step = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(range, 1e-6) / 100)));
        if (range / step > 500) step *= 5;
        if (range >= 10 && i.Min == Math.Round(i.Min) && i.Max == Math.Round(i.Max) && !i.Default.Contains('.')) step = Math.Max(1, step);
        var slider = Named(new Slider { Minimum = i.Min, Maximum = i.Max, StepFrequency = step, SmallChange = step, LargeChange = step * 10 }, i);
        var box = Named(new NumberBox { Minimum = i.Min, Maximum = i.Max, SmallChange = step, Width = 76 }, i, "Number");
        double Now() => ShaderCode.Number(Of(i)) ?? i.Read(Of(i)).X;
        _load.Add(() => { slider.Value = Now(); box.Value = Math.Round(Now(), 4); });
        slider.ValueChanged += (_, e) => { if (_loading) return; Set(i, Text(e.NewValue)); _loading = true; box.Value = Math.Round(e.NewValue, 4); _loading = false; };
        box.ValueChanged += (_, e) =>
        {
            if (_loading) return;
            if (double.IsNaN(e.NewValue)) { Load(); return; }
            Set(i, Text(e.NewValue));
            _loading = true; slider.Value = e.NewValue; _loading = false;
        };
        var line = Line(i, box);
        var all = new StackPanel { Children = { line, slider } };
        if (CanFollow) AddFollow(i, step, line, box, slider, all);
        return all;
    }

    static string Text(double n) => Math.Round(n, 4).ToString(CultureInfo.InvariantCulture);

    static readonly (FollowSource Source, string Name)[] Sources =
        [(FollowSource.Time, "Time, there and back"), (FollowSource.Loop, "Time, from the start again"), (FollowSource.Live, "The moment it goes live"), (FollowSource.Sound, "The sound level"), (FollowSource.Timer, "A timer")];

    /// <summary>The button that lets a number change by itself, and its fields: what it follows, from where to where, and how fast.</summary>
    void AddFollow(ShaderInput i, double step, Grid line, NumberBox box, Slider slider, StackPanel all)
    {
        var on = Named(new ToggleButton { Style = (Style)Application.Current.Resources["EditorPanelToggleStyle"], Content = new FontIcon { Glyph = "\uE71B", FontSize = 14 } }, i, "Follow");
        AutomationProperties.SetName(on, $"Let {i.Label} change by itself");
        line.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Grid.SetColumn(on, 2);
        line.Children.Add(on);

        NumberBox Field(string header, string more, double low, double high, double by) =>
            Named(new NumberBox { Header = header, Minimum = low, Maximum = high, SmallChange = by, HorizontalAlignment = HorizontalAlignment.Stretch }, i, more);
        var what = Named(new ComboBox { ItemsSource = Sources.Select(s => s.Name).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch }, i, "Source");
        AutomationProperties.SetName(what, $"What {i.Label} follows");
        NumberBox from = Field("From", "From", i.Min, i.Max, step), to = Field("To", "To", i.Min, i.Max, step), seconds = Field("Seconds", "Seconds", Follow.Shortest, Follow.Longest, 0.5);
        var timer = Named(new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "Choose a timer" }, i, "Timer");
        var row = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new(), new(), new() }, Children = { from, to, seconds } };
        Grid.SetColumn(to, 1);
        Grid.SetColumn(seconds, 2);
        var fields = new StackPanel { Spacing = 8, Margin = new(0, 8, 0, 4), Children = { what, timer, row } };
        all.Children.Add(fields);

        _load.Add(() =>
        {
            var f = Follow.Of(Of(i));
            on.IsChecked = f is not null;
            fields.Visibility = Ui.Vis(f is not null);
            slider.Visibility = box.Visibility = Ui.Vis(f is null);
            ToolTipService.SetToolTip(on, f is null ? "Let it change by itself: with time, sound, a timer or as it goes live" : $"{f.Words}. Click for a fixed value");
            if (f is null) return;
            what.SelectedIndex = Array.FindIndex(Sources, s => s.Source == f.Source);
            (from.Value, to.Value, seconds.Value) = (Math.Round(f.From, 4), Math.Round(f.To, 4), f.Seconds);
            seconds.Visibility = Ui.Vis(f.Source is FollowSource.Time or FollowSource.Loop or FollowSource.Live);
            timer.Visibility = Ui.Vis(f.Source == FollowSource.Timer);
            if (f.Source != FollowSource.Timer) return;
            var names = LiveState.Current.Timers.Select(t => t.Name).ToList();
            if (!names.Contains(f.Timer)) names.Add(f.Timer);
            if ((timer.ItemsSource as List<string>)?.SequenceEqual(names) != true) timer.ItemsSource = names;
            timer.SelectedItem = f.Timer;
        });

        void Tell(Func<Follow, Follow> change)
        {
            if (_loading || Follow.Of(Of(i)) is not { } f) return;
            Set(i, change(f).ToString());
            Load();
        }
        on.Click += (_, _) =>
        {
            double now = i.Read(Of(i)).X;
            if (Follow.Of(Of(i)) is { } was) Set(i, Text(was.From));
            else Set(i, new Follow(FollowSource.Time, now, i.Max - now >= now - i.Min ? i.Max : i.Min, 4).ToString());
            Load();
        };
        what.SelectionChanged += (_, _) =>
        {
            if (_loading || what.SelectedIndex < 0) return;
            var source = Sources[what.SelectedIndex].Source;
            Tell(f => f with { Source = source, Seconds = f.Seconds > 0 ? f.Seconds : source == FollowSource.Live ? 2 : 4, Timer = f.Timer.Length > 0 ? f.Timer : LiveState.Current.Timers.FirstOrDefault()?.Name ?? "Countdown" });
        };
        timer.SelectionChanged += (_, _) => { if (timer.SelectedItem is string name) Tell(f => f with { Timer = name }); };
        void Hear(NumberBox field, Func<Follow, double, Follow> change) => field.ValueChanged += (_, e) => { if (_loading) return; if (double.IsNaN(e.NewValue)) Load(); else Tell(f => change(f, e.NewValue)); };
        Hear(from, (f, v) => f with { From = v });
        Hear(to, (f, v) => f with { To = v });
        Hear(seconds, (f, v) => f with { Seconds = v });
    }

    Grid ColorOf(ShaderInput i)
    {
        var well = Named(new ColorWell { IsAlphaEnabled = i.Default.Length == 9 }, i);
        _load.Add(() => well.Color = ShaderCode.Color(Of(i)) ?? default);
        well.ColorChanged += (_, c) => Set(i, c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}");
        return Line(i, well);
    }

    ToggleSwitch Switch(ShaderInput i)
    {
        var on = Named(new ToggleSwitch { Header = i.Label }, i);
        _load.Add(() => on.IsOn = bool.TryParse(Of(i), out var v) && v);
        on.Toggled += (_, _) => Set(i, on.IsOn ? "true" : "false");
        return on;
    }

    ComboBox Choice(ShaderInput i)
    {
        var box = Named(new ComboBox { Header = i.Label, HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = i.Choices!.ToList() }, i);
        _load.Add(() => box.SelectedIndex = Math.Max(0, i.Choices!.ToList().FindIndex(c => c.Equals(Of(i), StringComparison.OrdinalIgnoreCase))));
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is string s) Set(i, s); };
        return box;
    }
}
