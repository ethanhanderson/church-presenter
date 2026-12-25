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
    /// <summary>
    /// The children are columns of one width that together fill the row, and never less than the widest child needs. When they need more
    /// rows, the rows get the same number of children, as near as possible, and each row fills the width.
    /// </summary>
    public bool FillsRow { get; set; }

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
        bool fills = FillsRow && !double.IsInfinity(width);
        double x = 0, y = 0, row = 0, widest = 0;
        if (fills)
        {
            double least = shown.Max(c => c.DesiredSize.Width);
            int most = Math.Max(1, (int)((width + Spacing + 0.01) / (least + Spacing))), rows = (shown.Count + most - 1) / most, at = 0;
            for (int r = 0; r < rows; r++)
            {
                int n = shown.Count / rows + (r < shown.Count % rows ? 1 : 0);
                double w = Math.Max(0, (width - Spacing * (n - 1)) / n);
                row = shown.Skip(at).Take(n).Max(c => c.DesiredSize.Height);
                for (int i = 0; i < n; i++) put?.Invoke(shown[at + i], new Rect(i * (w + Spacing), y, w, row));
                at += n;
                y += row + (r < rows - 1 ? Spacing : 0);
            }
            return new Size(width, y);
        }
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
