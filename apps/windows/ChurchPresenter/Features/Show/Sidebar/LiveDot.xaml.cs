using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show.Sidebar;

/// <summary>
/// The small live indicator on a source or presentation row (LIB-074, AUTH-060). It shows orange while audience output is off
/// and green while it is on. <see cref="ColorHex"/> is the semantic token from the view model; the brushes come from theme
/// dictionaries so dark theme and high contrast stay readable (LIB-076).
/// </summary>
public sealed partial class LiveDot : UserControl
{
    /// <summary>The hex token the view model uses for "audience output on" (green).</summary>
    public const string OnToken = "#16A34A";

    public static readonly DependencyProperty ColorHexProperty = DependencyProperty.Register(
        nameof(ColorHex), typeof(string), typeof(LiveDot), new PropertyMetadata(null, OnColorHexChanged));

    public LiveDot()
    {
        InitializeComponent();
    }

    public string? ColorHex
    {
        get => (string?)GetValue(ColorHexProperty);
        set => SetValue(ColorHexProperty, value);
    }

    private static void OnColorHexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var dot = (LiveDot)d;
        var on = string.Equals(e.NewValue as string, OnToken, StringComparison.OrdinalIgnoreCase);
        dot.OnDot.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        dot.OffDot.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        var text = on ? "Live, audience output on" : "Live, audience output off";
        ToolTipService.SetToolTip(dot, text);
        AutomationProperties.SetName(dot, text);
    }
}
