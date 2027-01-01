using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace ChurchPresenter.Controls;

/// <summary>
/// Lays children left to right and starts a new row when the next one does not fit. It never scrolls.
/// </summary>
public sealed partial class FlowPanel : Panel
{
    public double Spacing { get; set; } = 4;

    protected override Size MeasureOverride(Size available)
    {
        foreach (var c in Children) c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Place(available.Width, null);
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (var c in Children) if (c.Visibility == Visibility.Collapsed) c.Arrange(new Rect(0, 0, 0, 0));
        Place(final.Width, (c, area) => c.Arrange(area));
        return final;
    }

    Size Place(double width, Action<UIElement, Rect>? put)
    {
        var shown = Children.Where(c => c.Visibility == Visibility.Visible).ToList();
        if (shown.Count == 0) return new Size(0, 0);
        double x = 0, y = 0, row = 0, widest = 0;
        foreach (var c in shown)
        {
            var d = c.DesiredSize;
            if (x > 0 && x + d.Width > width) { y += row + Spacing; x = 0; row = 0; }
            put?.Invoke(c, new Rect(x, y, d.Width, d.Height));
            x += d.Width + Spacing;
            row = Math.Max(row, d.Height);
            widest = Math.Max(widest, x - Spacing);
        }
        return new Size(double.IsInfinity(width) ? widest : width, y + row);
    }
}
