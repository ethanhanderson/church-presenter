using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace ChurchPresenter.Controls;

/// <summary>
/// Clips an element and all of its children to a rounded rectangle.
/// XAML CornerRadius rounds only an element's own background and border; child content such as a
/// Viewbox thumbnail keeps square corners. A composition geometric clip rounds everything.
/// </summary>
public static class RoundClip
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
        "Radius", typeof(double), typeof(RoundClip), new PropertyMetadata(0d, OnRadiusChanged));

    public static double GetRadius(DependencyObject o) => (double)o.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject o, double v) => o.SetValue(RadiusProperty, v);

    static void OnRadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe) return;
        fe.SizeChanged -= OnSizeChanged;
        fe.SizeChanged += OnSizeChanged;
        Apply(fe);
    }

    static void OnSizeChanged(object sender, SizeChangedEventArgs e) => Apply((FrameworkElement)sender);

    static void Apply(FrameworkElement fe)
    {
        if (fe.ActualWidth <= 0 || fe.ActualHeight <= 0) return;
        var visual = ElementCompositionPreview.GetElementVisual(fe);
        var c = visual.Compositor;
        var geometry = c.CreateRoundedRectangleGeometry();
        geometry.Size = new Vector2((float)fe.ActualWidth, (float)fe.ActualHeight);
        var r = (float)GetRadius(fe);
        geometry.CornerRadius = new Vector2(r, r);
        visual.Clip = c.CreateGeometricClip(geometry);
    }
}
