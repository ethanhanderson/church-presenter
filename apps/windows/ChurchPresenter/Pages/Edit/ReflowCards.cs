using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The slide cards of one group block on the right of Reflow, in rows. Every card has the same size, so the panel knows its own size
/// without the cards, and it makes only the cards near the view. A card costs some milliseconds and about 1 MB, and a long song has
/// hundreds of them.
/// </summary>
sealed partial class ReflowCards : Panel
{
    const double Gap = 10;

    /// <summary>The cards that no block uses now, for the next one that needs a card.</summary>
    public sealed class Shelf(Action<Slide> picked)
    {
        readonly Stack<SlideCard> _cards = [];

        public SlideCard Take(SlideItem item)
        {
            if (!_cards.TryPop(out var card))
            {
                card = new SlideCard { ShowCheck = false };
                card.Tapped += (sender, _) => picked(((SlideCard)sender).Item!.Slide);
            }
            card.Item = item;
            AutomationProperties.SetName(card, item.Name);
            return card;
        }

        public void Give(SlideCard card) { if (_cards.Count < 60) _cards.Push(card); }
    }

    readonly Shelf _shelf;
    readonly Dictionary<int, SlideCard> _made = [];
    double _cardWidth;
    int _columns = 1;
    bool _released;
    Rect _view;

    public ReflowCards(IReadOnlyList<SlideItem> items, double cardWidth, Shelf shelf)
    {
        (Items, _cardWidth, _shelf) = (items, cardWidth, shelf);
        EffectiveViewportChanged += (_, e) => { _view = e.EffectiveViewport; Fill(); };
    }

    public IReadOnlyList<SlideItem> Items { get; }

    public double CardWidth { get => _cardWidth; set { _cardWidth = value; InvalidateMeasure(); } }

    /// <summary>The height of a <see cref="SlideCard"/>: its edges, the picture with 16:9, and the label row.</summary>
    double CardHeight => (_cardWidth - 10) * 9 / 16 + 36;

    Rect Place(int i) => new(i % _columns * (_cardWidth + Gap), i / _columns * (CardHeight + Gap), _cardWidth, CardHeight);

    protected override Size MeasureOverride(Size available)
    {
        if (Items.Count == 0) return new Size(0, 0);
        int fit = double.IsInfinity(available.Width) ? Items.Count : Math.Max(1, (int)((available.Width + Gap + 0.5) / (_cardWidth + Gap)));
        if (fit != _columns)
        {
            _columns = fit;
            // Other cards can be in the view now, although the view did not move. Not in the layout pass, because it adds children.
            DispatcherQueue.TryEnqueue(Fill);
        }
        foreach (var card in _made.Values) { card.Width = _cardWidth; card.Measure(new Size(_cardWidth, CardHeight)); }
        int rows = (Items.Count + _columns - 1) / _columns;
        return new Size(Math.Min(Items.Count, _columns) * (_cardWidth + Gap) - Gap, rows * (CardHeight + Gap) - Gap);
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (var (i, card) in _made) card.Arrange(Place(i));
        return final;
    }

    /// <summary>Makes the cards in the view and half a view around it, and gives the others back.</summary>
    void Fill()
    {
        if (_released || _view.IsEmpty || !(_view.Height > 0) || double.IsInfinity(_view.Height)) return;
        double row = CardHeight + Gap;
        int from = Math.Max(0, (int)Math.Floor((_view.Top - _view.Height / 2) / row)) * _columns;
        int to = Math.Min(Items.Count, ((int)Math.Floor((_view.Bottom + _view.Height / 2) / row) + 1) * _columns);
        foreach (var i in _made.Keys.Where(i => i < from || i >= to).ToList()) GiveBack(i);
        for (int i = from; i < to; i++)
            if (!_made.ContainsKey(i)) Children.Add(_made[i] = _shelf.Take(Items[i]));
    }

    void GiveBack(int i)
    {
        Children.Remove(_made[i]);
        _shelf.Give(_made[i]);
        _made.Remove(i);
    }

    /// <summary>Gives all cards back. The block goes away after this.</summary>
    public void Release()
    {
        _released = true;
        foreach (var i in _made.Keys.ToList()) GiveBack(i);
    }

    /// <summary>The slides changed. A card follows the words by itself, but not the number, the color or the label.</summary>
    public void Refresh()
    {
        foreach (var card in _made.Values)
        {
            card.Item!.Refresh();
            AutomationProperties.SetName(card, card.Item.Name);
        }
    }

    /// <summary>Scrolls to a card, also one that is not made yet.</summary>
    public void BringIntoView(int i) => StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, TargetRect = Place(i) });
}
