using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace ChurchPresenter.Controls;

/// <summary>
/// Cards of different heights in reading order: as many columns as fit, and each card as high as the highest one of its row. The uniform
/// layout of WinUI gives all cards the height of the first one, which cuts a message with fields. For short lists: it makes every card.
/// </summary>
public sealed partial class CardRows : NonVirtualizingLayout
{
    /// <summary>A card is never narrower than this, unless the list itself is.</summary>
    public double LeastWidth { get; set; } = 280;
    public double Gap { get; set; } = 8;

    protected override Size MeasureOverride(NonVirtualizingLayoutContext context, Size available)
    {
        var (columns, width) = Columns(available.Width);
        foreach (var c in context.Children) c.Measure(new(width, double.PositiveInfinity));
        double height = 0;
        for (int i = 0; i < context.Children.Count; i += columns) height += RowHeight(context, i, columns) + (i > 0 ? Gap : 0);
        return new(double.IsInfinity(available.Width) ? width : available.Width, height);
    }

    protected override Size ArrangeOverride(NonVirtualizingLayoutContext context, Size final)
    {
        var (columns, width) = Columns(final.Width);
        double y = 0;
        for (int i = 0; i < context.Children.Count; i += columns)
        {
            double height = RowHeight(context, i, columns);
            for (int k = i; k < Math.Min(i + columns, context.Children.Count); k++) context.Children[k].Arrange(new((k - i) * (width + Gap), y, width, height));
            y += height + Gap;
        }
        return final;
    }

    (int, double) Columns(double room)
    {
        if (double.IsInfinity(room)) return (1, LeastWidth);
        int columns = Math.Max(1, (int)((room + Gap) / (LeastWidth + Gap)));
        return (columns, Math.Max(0, (room + Gap) / columns - Gap));
    }

    static double RowHeight(NonVirtualizingLayoutContext context, int from, int columns) =>
        Enumerable.Range(from, Math.Min(columns, context.Children.Count - from)).Max(i => context.Children[i].DesiredSize.Height);
}
