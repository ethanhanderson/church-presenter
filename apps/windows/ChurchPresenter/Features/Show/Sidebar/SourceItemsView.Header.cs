using System.ComponentModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.System;

namespace ChurchPresenter.Features.Show.Sidebar;

// Items pane header (LIB-062, LIB-072): count text, filter box, add button. The filter box has no suggestion list; it only
// filters the rows. The header row is one line when it is wide enough, and two lines (count text under the box) when not.
public sealed partial class SourceItemsView
{
    private bool _headerStacked;

    /// <summary>
    /// Puts keyboard focus in the filter box (Ctrl+F, LIB-072).
    /// Requires: the items pane is visible, or becomes visible before the queued focus runs.
    /// </summary>
    public void FocusFilter() =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => ItemsFilterBox.Focus(FocusState.Keyboard));

    private void ItemsFilterBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        // Typing and UI Automation both change the text. A change the view made itself arrives with the same text and is skipped.
        if (ViewModel is { } vm && vm.FilterText != sender.Text)
            vm.FilterText = sender.Text;
    }

    // Escape clears the filter. Focus stays in the box, and the key is handled so it neither clears the row selection nor reaches
    // the deck. Other keys stay in the box, so they never reach row or outline commands.
    private void ItemsFilterBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape)
            return;

        e.Handled = true;
        if (ViewModel is { } vm)
            vm.FilterText = string.Empty;

        ItemsFilterBox.Text = string.Empty;
    }

    // The view model clears the filter when the source changes; the box follows.
    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SourceItemsViewModel.FilterText))
            SyncFilterBox();
    }

    private void SyncFilterBox()
    {
        var text = ViewModel?.FilterText ?? string.Empty;
        if (ItemsFilterBox.Text != text)
            ItemsFilterBox.Text = text;
    }

    // The count text keeps its natural width in both layouts (left-aligned, no wrap), so its DesiredSize is the full text width
    // unless even a full header row cannot hold it. Switching the layout does not change that width, so the switch cannot loop.
    // Stacked: the count text spans the star column, so it adds nothing to the Auto count column. That column is then 0 wide,
    // and the box (with no left margin) starts at the left edge of the header.
    private void ItemsHeader_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var available = ItemsHeader.ActualWidth;
        if (available <= 0)
            return;

        var minFilter = (double)Resources["ItemsFilterMinWidth"];
        var gap = (Thickness)Resources["ItemsFilterInlineMargin"];
        var needed = ItemsHeaderText.DesiredSize.Width + gap.Left + minFilter + gap.Right + ItemsAddButton.Width;
        SetHeaderStacked(needed > available);
    }

    private void SetHeaderStacked(bool stacked)
    {
        if (stacked == _headerStacked)
            return;

        _headerStacked = stacked;
        Grid.SetRow(ItemsHeaderText, stacked ? 1 : 0);
        Grid.SetColumnSpan(ItemsHeaderText, stacked ? 3 : 1);
        ItemsFilterBox.Margin = (Thickness)Resources[stacked ? "ItemsFilterStackedMargin" : "ItemsFilterInlineMargin"];
    }
}
