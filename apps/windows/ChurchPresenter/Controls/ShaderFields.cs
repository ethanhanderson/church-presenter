using System.Globalization;
using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// A field for each input of a shader: a slider with a number, a color, a switch or a list. Every place that sets shader values shows
/// this control. Ensures: Changed comes only from the user, and a value that is the default of the code is not in the values.
/// </summary>
public sealed partial class ShaderFields : StackPanel
{
    IReadOnlyList<ShaderInput> _inputs = [];
    ShaderValues _values = ShaderValues.None;
    readonly List<Action> _load = [];
    readonly HyperlinkButton _reset = new() { Content = "Reset to default", Padding = new(0) };
    bool _loading;

    public event Action<ShaderValues>? Changed;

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
        double Now() => ShaderCode.Number(Of(i)) ?? i.Min;
        static string Text(double n) => Math.Round(n, 4).ToString(CultureInfo.InvariantCulture);
        _load.Add(() => { slider.Value = Now(); box.Value = Math.Round(Now(), 4); });
        slider.ValueChanged += (_, e) => { if (_loading) return; Set(i, Text(e.NewValue)); _loading = true; box.Value = Math.Round(e.NewValue, 4); _loading = false; };
        box.ValueChanged += (_, e) =>
        {
            if (_loading) return;
            if (double.IsNaN(e.NewValue)) { Load(); return; }
            Set(i, Text(e.NewValue));
            _loading = true; slider.Value = e.NewValue; _loading = false;
        };
        return new StackPanel { Children = { Line(i, box), slider } };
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
