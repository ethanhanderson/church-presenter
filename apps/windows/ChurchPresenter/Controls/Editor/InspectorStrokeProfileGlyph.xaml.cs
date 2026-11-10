using ChurchPresenter.Backend.Rendering;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorStrokeProfileGlyph : UserControl
{
    public static readonly DependencyProperty ProfileKindProperty =
        DependencyProperty.Register(
            nameof(ProfileKind),
            typeof(string),
            typeof(InspectorStrokeProfileGlyph),
            new PropertyMetadata("uniform", OnProfileChanged));

    public static readonly DependencyProperty ReversedProperty =
        DependencyProperty.Register(
            nameof(Reversed),
            typeof(bool),
            typeof(InspectorStrokeProfileGlyph),
            new PropertyMetadata(false, OnProfileChanged));

    public InspectorStrokeProfileGlyph()
    {
        InitializeComponent();
        Loaded += (_, _) => Rebuild();
        ActualThemeChanged += (_, _) => Rebuild();
    }

    public string ProfileKind
    {
        get => GetValue(ProfileKindProperty) as string ?? "uniform";
        set => SetValue(ProfileKindProperty, value);
    }

    public bool Reversed
    {
        get => GetValue(ReversedProperty) is true;
        set => SetValue(ReversedProperty, value);
    }

    private static void OnProfileChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorStrokeProfileGlyph glyph)
            glyph.Rebuild();
    }

    private void Rebuild()
    {
        if (PreviewShape is null)
            return;

        const int samples = 24;
        const double width = 72;
        const double mid = 7;
        const double maxHalf = 6;
        var points = new PointCollection();
        for (int i = 0; i <= samples; i++)
        {
            double t = i / (double)samples;
            double half = maxHalf * StrokePaintOptions.WidthFactor(ProfileKind, Reversed, t);
            points.Add(new Point(t * width, mid - half));
        }

        for (int i = samples; i >= 0; i--)
        {
            double t = i / (double)samples;
            double half = maxHalf * StrokePaintOptions.WidthFactor(ProfileKind, Reversed, t);
            points.Add(new Point(t * width, mid + half));
        }

        PreviewShape.Points = points;
    }
}
