using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>One standard swatch in the well's flyout.</summary>
public sealed record ColorChoice(string Name, Color Color);

/// <summary>A color well. Ensures: ColorChanged is raised once per user change, never when Color is set in code.</summary>
public sealed partial class ColorWell : UserControl
{
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(nameof(Color), typeof(Color), typeof(ColorWell), new PropertyMetadata(default(Color), (d, _) => ((ColorWell)d).ShowColor()));
    public Color Color { get => (Color)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public bool IsAlphaEnabled { get; set; } = true;
    public event EventHandler<Color>? ColorChanged;
    /// <summary>Raised once when the flyout closes with another color, with the color from before. For content that many slides use.</summary>
    public event EventHandler<Color>? Committed;
    /// <summary>The swatches of the flyout.</summary>
    public IReadOnlyList<ColorChoice> Choices { get => _choices; set => Swatches.ItemsSource = _choices = value; }
    IReadOnlyList<ColorChoice> _choices = Standard;
    Color _opened;
    bool _mixed;

    /// <summary>The flyout is open, so the color can still change.</summary>
    public bool IsOpen { get; private set; }
    /// <summary>Raised each time the flyout closes.</summary>
    public event EventHandler? Closed;

    /// <summary>Shows a color, or "Mixed" for several things with different ones.</summary>
    public void Show(Color color, bool mixed) { _mixed = mixed; Color = color; ShowColor(); }

    static readonly ColorChoice[] Standard =
    [
        new("White", Color.FromArgb(255, 255, 255, 255)), new("Light gray", Color.FromArgb(255, 200, 200, 200)),
        new("Gray", Color.FromArgb(255, 128, 128, 128)), new("Black", Color.FromArgb(255, 0, 0, 0)),
        new("Red", Color.FromArgb(255, 229, 72, 77)), new("Orange", Color.FromArgb(255, 247, 140, 40)),
        new("Yellow", Color.FromArgb(255, 250, 204, 21)), new("Green", Color.FromArgb(255, 52, 168, 83)),
        new("Teal", Color.FromArgb(255, 43, 179, 154)), new("Blue", Color.FromArgb(255, 76, 141, 246)),
        new("Purple", Color.FromArgb(255, 147, 112, 219)), new("Transparent", Color.FromArgb(0, 0, 0, 0)),
    ];

    bool _syncing;

    public ColorWell()
    {
        InitializeComponent();
        Swatches.ItemsSource = _choices;
        Loaded += (_, _) => ForwardAutomation();
        RegisterPropertyChangedCallback(AutomationProperties.NameProperty, (_, _) => AutomationProperties.SetName(Button, AutomationProperties.GetName(this)));
        ShowColor();
    }

    /// <summary>The owner sets the AutomationId on the well; the button inside is what UI Automation can invoke.</summary>
    void ForwardAutomation()
    {
        var id = AutomationProperties.GetAutomationId(this);
        if (id.Length == 0) return;
        AutomationProperties.SetAutomationId(Button, id);
        AutomationProperties.SetAutomationId(this, "");
        var name = AutomationProperties.GetName(this);
        if (name.Length > 0) AutomationProperties.SetName(Button, name);
    }

    void ShowColor()
    {
        var c = Color;
        Swatch.Background = _mixed ? null : new SolidColorBrush(c);
        Hex.Text = _mixed ? "Mixed" : c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    void OnOpening(object? sender, object e)
    {
        IsOpen = _syncing = true;
        _opened = Color;
        Picker.IsAlphaEnabled = IsAlphaEnabled;
        Picker.Color = Color;
        _syncing = false;
    }

    void OnOpened(object? sender, object e)
    {
        if (Swatches.ItemsPanelRoot is ItemsWrapGrid grid) grid.MaximumRowsOrColumns = _choices.Count < 8 ? _choices.Count : 6;
    }

    void OnClosed(object? sender, object e)
    {
        IsOpen = false;
        if (Color != _opened) Committed?.Invoke(this, _opened);
        Closed?.Invoke(this, EventArgs.Empty);
    }

    void OnSwatchClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ColorChoice c) Picker.Color = c.Color; // OnPickerChanged applies it.
    }

    void OnPickerChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (_syncing || args.NewColor == Color && !_mixed) return;
        _mixed = false;
        Color = args.NewColor;
        ShowColor();
        Raise(args.NewColor);
    }

    void Raise(Color c) => ColorChanged?.Invoke(this, c);
}
