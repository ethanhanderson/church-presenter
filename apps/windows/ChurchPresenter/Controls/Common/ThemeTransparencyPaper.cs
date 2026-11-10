using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>
/// WinUI theme fills used as operator paper for slides with no background (REQ-EDT-022, REQ-RND-040).
/// Alternate / checkerboard-off cells are <c>LayerFillColorDefaultBrush</c>; pattern cells are
/// <c>SubtleFillColorSecondaryBrush</c>.
/// </summary>
internal static class ThemeTransparencyPaper
{
    public const string AlternateBrushKey = "LayerFillColorDefaultBrush";
    public const string PatternBrushKey = "SubtleFillColorSecondaryBrush";

    public static Color ResolvePatternCellColor(FrameworkElement element)
    {
        if (TryFindBrush(element, PatternBrushKey) is SolidColorBrush solid)
            return solid.Color;

        return IsDark(element)
            ? Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x0F, 0x00, 0x00, 0x00);
    }

    public static Brush ResolveAlternateBrush(FrameworkElement element)
    {
        if (TryFindBrush(element, AlternateBrushKey) is Brush brush)
            return brush;

        return new SolidColorBrush(
            IsDark(element)
                ? Color.FromArgb(0x4D, 0x3A, 0x3A, 0x3A)
                : Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF));
    }

    /// <summary>
    /// Layout-to-root scale so checkerboard cells stay <see cref="CheckerboardPatternBrush.LogicalCellSize"/>
    /// DIPs on screen after a parent Viewbox (or similar) scales the host.
    /// </summary>
    public static double ResolveVisualScale(UIElement element)
    {
        try
        {
            GeneralTransform transform = element.TransformToVisual(null);
            Point origin = transform.TransformPoint(new Point(0, 0));
            Point unit = transform.TransformPoint(new Point(1, 0));
            double dx = unit.X - origin.X;
            double dy = unit.Y - origin.Y;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            if (length > 1e-3)
                return length;
        }
        catch (ArgumentException)
        {
        }
        catch (InvalidOperationException)
        {
        }

        return 1.0;
    }

    private static bool IsDark(FrameworkElement element) =>
        element.ActualTheme == ElementTheme.Dark
        || (element.ActualTheme == ElementTheme.Default
            && Application.Current.RequestedTheme == ApplicationTheme.Dark);

    private static Brush? TryFindBrush(FrameworkElement element, string key)
    {
        if (element.Resources.TryGetValue(key, out object? local) && local is Brush localBrush)
            return localBrush;
        if (Application.Current?.Resources.TryGetValue(key, out object? app) == true && app is Brush appBrush)
            return appBrush;
        return null;
    }
}
