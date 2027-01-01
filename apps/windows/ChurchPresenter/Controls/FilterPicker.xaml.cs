using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>
/// The filters of a media item. Ensures: a pick has effect at once, also on the screens; the whole visit is one undo step.
/// </summary>
public sealed partial class FilterPicker : UserControl
{
    static readonly PlanBuilder Builder = new(XamlFonts.Measure, _ => 0);

    readonly BinItem _item;
    readonly IReadOnlyList<FilterUse> _before;
    readonly DispatcherTimer _settle;
    /// <summary>What the picker shows. The item gets it when a slider rests, because each change is stored.</summary>
    IReadOnlyList<FilterUse> _now;

    FilterPicker(BinItem item)
    {
        InitializeComponent();
        _item = item;
        _before = _now = item.Filters;
        TitleText.Text = $"Filters of {item.Name}";
        _settle = Ui.Pause(200, Give);
        List.PresetSaved += Gallery.Fill;
        Gallery.Fill();
        Load();
    }

    /// <summary>Opens the picker beside this element.</summary>
    public static void Open(FrameworkElement at, BinItem item)
    {
        var picker = new FilterPicker(item);
        var flyout = WideFlyout.Make(picker, FlyoutPlacementMode.Right, () => picker.Gallery.Focus(FocusState.Programmatic));
        picker.List.Leaves += () => WideFlyout.Leave(flyout);
        flyout.Closed += (_, _) => picker.Finish();
        // A menu item asks: the menu closes first, or it would take this flyout down with it.
        at.DispatcherQueue.Post(() => { if (at.XamlRoot is not null) flyout.ShowAt(at); });
    }

    void Finish()
    {
        _settle.Stop();
        Give();
        if (_before.SequenceEqual(_now)) return;
        var (id, from, to) = (_item.Id, _before, _now);
        static void Put(Guid id, IReadOnlyList<FilterUse> filters) { if (MediaBin.CanChange && MediaBin.Items.FirstOrDefault(i => i.Id == id) is { } item) MediaBin.SetFilters(item, filters); }
        UndoStack.Edit.Record("Change filters", () => Put(id, to), () => Put(id, from));
    }

    void Give()
    {
        if (!_item.Filters.SequenceEqual(_now)) Ask.Try("Change the filters", () => MediaBin.SetFilters(_item, _now));
    }

    void OnPicked(EffectTile tile) => List.Add(tile.Name);

    void OnChanged(string step, IReadOnlyList<FilterUse> filters, bool done)
    {
        _now = filters;
        _settle.Stop();
        if (done) Give(); else _settle.Start();
        Load();
    }

    void Load()
    {
        List.Show(_now, "Pick a filter on the left. It changes this item on the screens and on slides, and it can move.");
        Preview.Show(ItemPicture.Whole(Builder.Preview(_item, _now)));
    }
}

/// <summary>A flyout for a large picker that has a moving picture in it.</summary>
static class WideFlyout
{
    /// <summary>
    /// The Windows App SDK gives the focus to the app window once, a quarter of a second after the first moving picture in a flyout, and
    /// a flyout without the focus closes. No user asked for that, so the first picker refuses this one close.
    /// </summary>
    static bool _lostFocusOnce;
    static Flyout? _leaves;

    public static Flyout Make(FrameworkElement content, FlyoutPlacementMode side, Action focus)
    {
        var flyout = new Flyout { Content = content, Placement = side, ShouldConstrainToRootBounds = false, FlyoutPresenterStyle = (Style)Application.Current.Resources["WideFlyoutStyle"] };
        long opened = long.MaxValue;
        flyout.Opened += (_, _) => opened = Environment.TickCount64;
        // The flyout can close after .NET let go of this object, as when its page is gone. Then only the sender still works, and == asks the object too.
        flyout.Closing += (_, e) =>
        {
            if (_lostFocusOnce || ReferenceEquals(_leaves, flyout) || Environment.TickCount64 - opened is < 0 or > 1000) return;
            _lostFocusOnce = e.Cancel = true;
            content.DispatcherQueue.Post(() => focus());
        };
        flyout.Closed += (sender, _) => { ((Flyout)sender!).Content = null; if (ReferenceEquals(_leaves, flyout)) _leaves = null; };
        return flyout;
    }

    /// <summary>Closes the flyout, because the app goes to another page.</summary>
    public static void Leave(Flyout flyout) { _leaves = flyout; flyout.Hide(); }
}
