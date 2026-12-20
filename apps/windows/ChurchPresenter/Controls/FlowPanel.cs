using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace ChurchPresenter.Controls;

/// <summary>
/// Lays children left to right and starts a new row when the next one does not fit. It never scrolls: the clear panel
/// uses it so every button stays on screen and in the same place, however many layers and groups there are.
/// </summary>
public sealed partial class FlowPanel : Panel
{
    public double Spacing { get; set; } = 4;

    protected override Size MeasureOverride(Size available)
    {
        double x = 0, y = 0, row = 0, widest = 0;
        foreach (var c in Children)
        {
            c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (c.Visibility == Visibility.Collapsed) continue;
            var d = c.DesiredSize;
            if (x > 0 && x + d.Width > available.Width) { y += row + Spacing; x = 0; row = 0; }
            x += d.Width + Spacing;
            row = Math.Max(row, d.Height);
            widest = Math.Max(widest, x - Spacing);
        }
        return new Size(double.IsInfinity(available.Width) ? widest : available.Width, y + row);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0, y = 0, row = 0;
        foreach (var c in Children)
        {
            if (c.Visibility == Visibility.Collapsed) { c.Arrange(new Rect(0, 0, 0, 0)); continue; }
            var d = c.DesiredSize;
            if (x > 0 && x + d.Width > final.Width) { y += row + Spacing; x = 0; row = 0; }
            c.Arrange(new Rect(x, y, d.Width, d.Height));
            x += d.Width + Spacing;
            row = Math.Max(row, d.Height);
        }
        return final;
    }
}
