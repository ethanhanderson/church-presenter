using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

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
    public IReadOnlyList<ColorChoice> Choices { get => Pane.Choices; set => Pane.Choices = value; }
    Color _opened;
    bool _mixed;

    /// <summary>The flyout is open, so the color can still change.</summary>
    public bool IsOpen { get; private set; }
    /// <summary>Raised each time the flyout closes.</summary>
    public event EventHandler? Closed;

    /// <summary>Shows a color, or "Mixed" for several things with different ones.</summary>
    public void Show(Color color, bool mixed) { _mixed = mixed; Color = color; ShowColor(); }

    public ColorWell()
    {
        InitializeComponent();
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
        IsOpen = true;
        _opened = Color;
        Pane.IsAlphaEnabled = IsAlphaEnabled;
        Pane.Show(Color);
    }

    void OnClosed(object? sender, object e)
    {
        IsOpen = false;
        if (Color != _opened) Committed?.Invoke(this, _opened);
        Closed?.Invoke(this, EventArgs.Empty);
    }

    void OnPicked(Color color)
    {
        if (color == Color && !_mixed) return;
        _mixed = false;
        Color = color;
        ShowColor();
        ColorChanged?.Invoke(this, color);
    }
}
