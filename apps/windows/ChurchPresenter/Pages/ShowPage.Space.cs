using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Pages;

/// <summary>The widths and heights of the parts, and the size of the cards. <see cref="ShowSpace"/> has the numbers.</summary>
public sealed partial class ShowPage
{
    /// <summary>The app sets a size now, so a change of a column or a row is not a choice of the user.</summary>
    bool _fitting;
    /// <summary>The user gave the media pane its height. It then keeps its part of the page.</summary>
    bool _ownMediaHeight;

    void InitSpace()
    {
        Parts.SizeChanged += (_, _) => FitParts();
        // The handles change the column and the row, with the mouse and with the arrow keys.
        LiveColumn.RegisterPropertyChangedCallback(ColumnDefinition.WidthProperty, (_, _) =>
        {
            if (_fitting || Parts.ActualWidth <= 0) return;
            // The column has no limits of its own: the handle ignores a move past them, so a fast drag would stop far from the limit.
            ShowSpace.LiveShare = Math.Clamp(LiveColumn.Width.Value, ShowSpace.LiveLeast, ShowSpace.LiveMost(Parts.ActualWidth, Parts.ActualHeight, SidebarColumn.Width.Value)) / Parts.ActualWidth;
            FitParts();
        });
        BinRow.RegisterPropertyChangedCallback(RowDefinition.HeightProperty, (_, _) => { if (!_fitting) _ownMediaHeight = true; });
        LightLine(LiveSplitter, LiveLineActive);
        LightLine(BinSplitter, SplitLineActive);
        MediaGrid.SizeChanged += (_, _) => SizeMediaCards();
        PanelProps.SizeChanged += (_, _) => SizePropCards();
        Ui.WhenWide(ScHeader, 620, NameTabs);
    }

    void FitParts()
    {
        double width = Parts.ActualWidth, height = Parts.ActualHeight;
        if (width <= 0 || height <= 0) return;
        _fitting = true;
        double sidebar = ShowSpace.Sidebar(width), left = _sidebarOn ? sidebar : 0;
        SidebarColumn.Width = new(left);
        SourcesColumn.Width = new(SourcesToggle.IsChecked == true ? sidebar : 0);
        LiveColumn.Width = new(ShowSpace.Live(width, height, left));
        Preview.MaxHeight = ShowSpace.PreviewMost(height);
        if (!_ownMediaHeight)
        {
            double media = ShowSpace.Media(height);
            // In parts of the page and not in pixels, so that a choice of the user also follows the window.
            _binHeight = new(media / Math.Max(1, height - media), GridUnitType.Star);
            if (MediaToggle.IsChecked == true) BinRow.Height = _binHeight;
        }
        _fitting = false;
    }

    /// <summary>A double-click on the handle gives the live column its usual width back.</summary>
    void OnLiveSplitterReset(object sender, DoubleTappedRoutedEventArgs e)
    {
        ShowSpace.LiveShare = null;
        FitParts();
    }

    /// <summary>Shows the accent line while the pointer is on the handle or drags it. Both lines keep their theme brushes.</summary>
    static void LightLine(Control handle, UIElement line)
    {
        bool over = false, drag = false;
        void Show() => line.Visibility = Ui.Vis((over || drag) && handle.Visibility == Visibility.Visible);
        handle.PointerEntered += (_, _) => { over = true; Show(); };
        handle.PointerExited += (_, _) => { over = false; Show(); };
        // The handle can mark its own pointer events as handled.
        handle.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => { drag = true; Show(); }), true);
        handle.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => { drag = false; Show(); }), true);
        handle.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => { drag = false; Show(); }), true);
    }

    /// <summary>Where the operator scrolled to. Cards of another size go into other rows, and the slides must not run away from the operator then.</summary>
    ListPlace? _place;
    DispatcherTimer? _settle;

    /// <summary>A scroll that comes from cards that change their size is no choice of the operator.</summary>
    void KeepPlace() { if (_settle is not { IsEnabled: true }) _place = PlaceNow(); }

    void GoBackToPlace()
    {
        _settle ??= Ui.Pause(120, () => { if (_place is { } place) GoTo(place); });
        _settle.Stop();
        _settle.Start();
    }

    void OnRunListSizeChanged(object sender, SizeChangedEventArgs e)
    {
        SizeCards();
        if (e.PreviousSize.Width > 0 && e.NewSize.Width != e.PreviousSize.Width) GoBackToPlace();
    }

    /// <summary>Cards fill the width, with no gap at the right edge.</summary>
    void SizeCards()
    {
        if (RunList.ItemsPanelRoot is not ItemsWrapGrid grid) return;
        // The panel puts a card in the next row when the row would be full to its last pixel, so a little room stays free.
        const double gap = 12, free = 3;
        double room = RunList.ActualWidth - RunList.Padding.Left - RunList.Padding.Right - gap - free;
        if (room > 0) grid.ItemWidth = ShowSpace.Cards(room, ShowSpace.Wish(_cardSize, RunList.ActualWidth), gap).Width + gap;
    }

    void OnSizeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        _cardSize = e.NewValue;
        SizeCards();
        GoBackToPlace();
    }

    void OnBinSizeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e) => SizeMediaCards();

    void SizeMediaCards()
    {
        if (MediaGrid?.Layout is UniformGridLayout g) Fill(g, MediaGrid, ShowSpace.Wish(BinSizeSlider.Value, MediaGrid.ActualWidth));
    }

    void SizePropCards() { if (PanelProps.Layout is UniformGridLayout g) Fill(g, PanelProps, 140); }

    /// <summary>
    /// The layout takes as many columns as fit its smallest card and stretches the cards, so the smallest card decides the columns. It is a
    /// little smaller than the card will be, because the list keeps some pixels for itself and would lose a whole column for them.
    /// </summary>
    static void Fill(UniformGridLayout layout, ItemsView list, double wish)
    {
        double room = list.ActualWidth - list.Padding.Left - list.Padding.Right;
        if (room > 0) layout.MinItemWidth = ShowSpace.Cards(room, wish, layout.MinColumnSpacing).Width - layout.MinColumnSpacing / 2;
    }

    /// <summary>With room for it, each tab of the show controls has its name, and the name of the chosen one is not needed beside them.</summary>
    void NameTabs(bool wide)
    {
        foreach (var tab in ScTabs.Items) tab.Text = wide ? (string)ToolTipService.GetToolTip(tab) : "";
        ScName.Visibility = Ui.Hide(wide);
    }
}
