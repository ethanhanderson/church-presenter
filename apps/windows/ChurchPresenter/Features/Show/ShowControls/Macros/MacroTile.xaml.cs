using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

/// <summary>
/// A macro tile (the color and the icon) at any size, for the macro editor header, its macro list, and its Icon button. Pure view: the
/// owner gives the stored color and the resolved icon key (<see cref="ChurchPresenter.Services.Automation.MacroAutoStyle.ResolvedIcon"/>).
/// </summary>
public sealed partial class MacroTile : UserControl
{
    public static readonly DependencyProperty ColorProperty =
        DependencyProperty.Register(nameof(Color), typeof(string), typeof(MacroTile), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(string), typeof(MacroTile), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty TileSizeProperty =
        DependencyProperty.Register(nameof(TileSize), typeof(double), typeof(MacroTile), new PropertyMetadata(32d));

    public static readonly DependencyProperty IconSizeProperty =
        DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(MacroTile), new PropertyMetadata(16d));

    public MacroTile() => InitializeComponent();

    /// <summary>The macro color as <c>#RRGGBB</c>; empty or bad text shows the default tile color.</summary>
    public string Color
    {
        get => (string)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    /// <summary>The resolved icon key.</summary>
    public string Icon
    {
        get => (string)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>The width and height of the tile.</summary>
    public double TileSize
    {
        get => (double)GetValue(TileSizeProperty);
        set => SetValue(TileSizeProperty, value);
    }

    /// <summary>The size of the icon in the tile.</summary>
    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    /// <summary>The corner radius for a tile size: the panel tiles' rounding, kept in proportion.</summary>
    public static CornerRadius Corner(double size) => new(Math.Max(3, Math.Round(size / 5)));
}
