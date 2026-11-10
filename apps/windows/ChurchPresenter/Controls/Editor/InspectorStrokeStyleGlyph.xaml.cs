using ChurchPresenter.Backend.Rendering;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorStrokeStyleGlyph : UserControl
{
    public static readonly DependencyProperty StyleKindProperty =
        DependencyProperty.Register(
            nameof(StyleKind),
            typeof(string),
            typeof(InspectorStrokeStyleGlyph),
            new PropertyMetadata("solid", OnStyleKindChanged));

    public InspectorStrokeStyleGlyph()
    {
        InitializeComponent();
        Loaded += (_, _) => ApplyStyle();
    }

    public string StyleKind
    {
        get => GetValue(StyleKindProperty) as string ?? "solid";
        set => SetValue(StyleKindProperty, value);
    }

    private static void OnStyleKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorStrokeStyleGlyph glyph)
            glyph.ApplyStyle();
    }

    private void ApplyStyle()
    {
        if (PreviewLine is null)
            return;

        PreviewLine.StrokeDashArray = StrokePaintOptions.NormalizeStyle(StyleKind) switch
        {
            "squareDash" => new DoubleCollection { 1.2, 1.2 },
            "shortDash" => new DoubleCollection { 2.4, 1.6 },
            "longDash" => new DoubleCollection { 4.5, 1.8 },
            _ => new DoubleCollection(),
        };
        PreviewLine.StrokeDashCap = PenLineCap.Square;
    }
}
