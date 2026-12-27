using System.Collections.Specialized;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The rows of slide words, one under the other. Only the rows near the view exist, and the row with the focus and
/// the row that gets it next. <paramref name="kept"/> gives the places of those two, or -1.
/// StackLayout of WinUI does the same, but it guesses the height of the list from the rows that exist at the moment. With rows of
/// different heights that guess can change in each layout pass, and then WinUI ends the app with a layout cycle
/// (microsoft-ui-xaml issues 11888 and 12490). This layout remembers each height that it measured. It takes a row that had no
/// measure yet to be as high as the first one of its kind, so the height of the list settles.
/// </summary>
sealed partial class ReflowStack(Func<int, (int Lines, bool HasHeading, bool IsLeftOut)> kind, Func<(int Held, int Next)> kept) : VirtualizingLayout
{
    const double Gap = 4, FirstGuess = 76;

    /// <summary>The height of each row, or NaN for a row that had no measure yet.</summary>
    readonly List<double> _heights = [];
    readonly Dictionary<(int, bool, bool), double> _ofKind = [];
    readonly List<(int Index, UIElement Row)> _made = [];
    double _width;

    /// <summary>Forgets the heights, because the text has another size.</summary>
    public void Forget()
    {
        _heights.Clear();
        _ofKind.Clear();
        InvalidateMeasure();
    }

    double HeightOf(int i) => double.IsNaN(_heights[i]) ? _ofKind.GetValueOrDefault(kind(i), FirstGuess) : _heights[i];

    protected override void OnItemsChangedCore(VirtualizingLayoutContext context, object source, NotifyCollectionChangedEventArgs args)
    {
        // For anything else, the count is wrong and the next measure starts again.
        if (args.Action == NotifyCollectionChangedAction.Add && args.NewStartingIndex <= _heights.Count) _heights.InsertRange(args.NewStartingIndex, Enumerable.Repeat(double.NaN, args.NewItems!.Count));
        else if (args.Action == NotifyCollectionChangedAction.Remove && args.OldStartingIndex + args.OldItems!.Count <= _heights.Count) _heights.RemoveRange(args.OldStartingIndex, args.OldItems.Count);
        else _heights.Clear();
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(VirtualizingLayoutContext context, Size available)
    {
        if (available.Width != _width)
        {
            _width = available.Width;
            _heights.Clear();
            _ofKind.Clear();
        }
        if (_heights.Count != context.ItemCount)
        {
            _heights.Clear();
            _heights.AddRange(Enumerable.Repeat(double.NaN, context.ItemCount));
        }
        _made.Clear();
        var view = context.RealizationRect;
        // The index that someone asked the list for, to bring it into view next.
        int asked = context.RecommendedAnchorIndex;
        var (held, wanted) = kept();
        double y = 0;
        for (int i = 0; i < _heights.Count; i++)
        {
            double height = HeightOf(i);
            if (i == asked || i == held || i == wanted || view.Height > 0 && y + height >= view.Top && y <= view.Bottom)
            {
                var row = context.GetOrCreateElementAt(i);
                row.Measure(new Size(_width, double.PositiveInfinity));
                _heights[i] = height = row.DesiredSize.Height;
                _ofKind.TryAdd(kind(i), height);
                _made.Add((i, row));
            }
            y += height + Gap;
        }
        return new Size(_width, Math.Max(0, y - Gap));
    }

    protected override Size ArrangeOverride(VirtualizingLayoutContext context, Size final)
    {
        double y = 0;
        int next = 0;
        for (int i = 0; i < _heights.Count && next < _made.Count; i++)
        {
            double height = HeightOf(i);
            if (_made[next].Index == i) _made[next++].Row.Arrange(new Rect(0, y, final.Width, height));
            y += height + Gap;
        }
        return final;
    }
}
