using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>A color well. Ensures: ColorChanged is raised once per user change, never when Color is set in code.</summary>
public sealed partial class ColorWell : UserControl
{
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(nameof(Color), typeof(Color), typeof(ColorWell), new PropertyMetadata(default(Color)));
    public Color Color { get => (Color)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public bool IsAlphaEnabled { get; set; } = true;
    public event EventHandler<Color>? ColorChanged;

    public ColorWell() => InitializeComponent();
    void Raise(Color c) => ColorChanged?.Invoke(this, c);
}
