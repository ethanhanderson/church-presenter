using ChurchPresenter.Models.Show.Sidebar;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace ChurchPresenter.Features.Show.Sidebar;

// Items pane drag and drop (LIB-060, LIB-069). Rows travel in SidebarDragSession; files come from the drag data.
// The built-in ListView reorder is off, because the view model owns the order and persists it.
public sealed partial class SourceItemsView
{
    private void ItemsList_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        var rows = e.Items.OfType<SourceItemRowViewModel>().ToList();
        if (ViewModel == null || !ViewModel.BeginRowDrag(rows))
        {
            e.Cancel = true;
            return;
        }

        e.Data.RequestedOperation = DataPackageOperation.Move | DataPackageOperation.Copy;
        e.Data.SetText(string.Join(", ", rows.Select(r => r.Label)));
    }

    private void ItemsList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        ViewModel?.EndDrag();
        InsertionLine.Visibility = Visibility.Collapsed;
    }

    private async void ItemsList_DragOver(object sender, DragEventArgs e)
    {
        if (ViewModel is not { } vm)
            return;

        // The deferral lets the code read file names asynchronously before the cursor state is set.
        var deferral = e.GetDeferral();
        try
        {
            var files = await ReadFilesAsync(e);
            var placeholder = PlaceholderAt(e);
            var target = placeholder != null
                ? new SidebarDropTarget(SidebarDropArea.ItemsPlaceholderRow, placeholder.RowId, placeholder.Label)
                : new SidebarDropTarget(SidebarDropArea.ItemsList);
            var decision = vm.EvaluateDrop(target, files);
            e.AcceptedOperation = decision.IsAllowed ? DataPackageOperation.Move | DataPackageOperation.Copy : DataPackageOperation.None;
            e.DragUIOverride.Caption = decision.Caption;
            e.DragUIOverride.IsCaptionVisible = true;
            ShowInsertionLine(decision.IsAllowed && placeholder == null ? InsertIndexAt(e) : null);
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void ItemsList_DragLeave(object sender, DragEventArgs e) => InsertionLine.Visibility = Visibility.Collapsed;

    private async void ItemsList_Drop(object sender, DragEventArgs e)
    {
        InsertionLine.Visibility = Visibility.Collapsed;
        if (ViewModel is not { } vm)
            return;

        var deferral = e.GetDeferral();
        try
        {
            var files = await ReadFilesAsync(e);
            if (PlaceholderAt(e) is { } placeholder && files == null)
                await vm.DropOnPlaceholderAsync(placeholder);
            else
                await vm.DropOnListAsync(InsertIndexAt(e), files);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            vm.ReportDropFailure(ex);
        }
        finally
        {
            deferral.Complete();
        }
    }

    private static async Task<IReadOnlyList<string>?> ReadFilesAsync(DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return null;

        var items = await e.DataView.GetStorageItemsAsync();
        return items.OfType<StorageFile>().Select(f => f.Path).ToList();
    }

    // The source of a drag event is the list that has AllowDrop, not the row under the pointer, so the pointer position decides.
    private SourceItemRowViewModel? PlaceholderAt(DragEventArgs e)
    {
        var top = VisualTreeHelper.FindElementsInHostCoordinates(e.GetPosition(null), ItemsList).FirstOrDefault();
        return RowAt(top ?? e.OriginalSource as DependencyObject) is { Kind: ChurchPresenter.Backend.Content.PlaylistItemKind.Placeholder } row ? row : null;
    }

    // Position in the row list, from the pointer: upper half of a row inserts before it (LIB-069).
    private int InsertIndexAt(DragEventArgs e)
    {
        var rows = ItemRects();
        return SidebarInsertMath.InsertIndexFromPointer(e.GetPosition(ItemsList).Y, rows.Select(r => (r.Top, r.Height)).ToList());
    }

    private List<(double Top, double Height)> ItemRects()
    {
        var rects = new List<(double, double)>();
        if (ViewModel == null)
            return rects;

        foreach (var row in ViewModel.Rows)
        {
            if (ItemsList.ContainerFromItem(row) is not FrameworkElement container)
            {
                rects.Add((double.MaxValue / 2, 0));
                continue;
            }

            var top = container.TransformToVisual(ItemsList).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
            rects.Add((top, container.ActualHeight));
        }

        return rects;
    }

    private void ShowInsertionLine(int? index)
    {
        var rects = ItemRects();
        if (index is not { } i || rects.Count == 0)
        {
            InsertionLine.Visibility = Visibility.Collapsed;
            return;
        }

        var y = i >= rects.Count ? rects[^1].Top + rects[^1].Height : rects[i].Top;
        InsertionLine.Margin = new Thickness(0, Math.Max(0, y - 1), 0, 0);
        InsertionLine.Visibility = Visibility.Visible;
    }
}
