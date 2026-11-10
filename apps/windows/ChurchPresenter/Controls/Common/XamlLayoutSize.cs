using Microsoft.UI.Xaml;

namespace ChurchPresenter.Controls;

/// <summary>
        /// Locks an element's layout box so a stretching parent (ScrollView / Grid) cannot
/// anisotropically resize it past the Uniform artboard size.
/// </summary>
internal static class XamlLayoutSize
{
    public static void Lock(FrameworkElement element, double width, double height)
    {
        double w = Math.Max(1, width);
        double h = Math.Max(1, height);
        element.HorizontalAlignment = HorizontalAlignment.Left;
        element.VerticalAlignment = VerticalAlignment.Top;
        element.MaxWidth = double.PositiveInfinity;
        element.MaxHeight = double.PositiveInfinity;
        element.MinWidth = 0;
        element.MinHeight = 0;
        element.Width = w;
        element.Height = h;
        element.MinWidth = w;
        element.MinHeight = h;
        element.MaxWidth = w;
        element.MaxHeight = h;
    }
}
