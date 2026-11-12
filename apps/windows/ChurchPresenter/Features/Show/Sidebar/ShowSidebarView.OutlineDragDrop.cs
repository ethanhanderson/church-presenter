using ChurchPresenter.Models.Show.Sidebar;

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace ChurchPresenter.Features.Show.Sidebar;

// Outline drag and drop (LIB-060). The menu items cannot reorder by themselves: the view model owns the order and persists it.
// A drag over a collapsed folder opens it after a short delay. The drop position shows as a line or frame inside the item.
public sealed partial class ShowSidebarView
{
    private const double HoverExpandMilliseconds = 700;

    private DispatcherQueueTimer? _hoverTimer;
    private OutlineNodeViewModel? _hoverNode;
    private OutlineNodeViewModel? _indicatorNode;

    internal void OnNodeDragStarting(OutlineNodeViewModel node, DragStartingEventArgs args)
    {
        if (ViewModel is not { } vm || !vm.Outline.BeginNodeDrag(node))
        {
            args.Cancel = true;
            return;
        }

        args.Data.RequestedOperation = DataPackageOperation.Move;
        args.Data.SetText(node.Name);
    }

    internal void OnNodeDragCompleted()
    {
        ViewModel?.Outline.EndDrag();
        ResetDragVisuals();
    }

    private async void OutlineNav_DragOver(object sender, DragEventArgs e)
    {
        var hit = ResolveAt(e);
        if (!hit.InOutline || ViewModel is not { } vm)
            return;

        var deferral = e.GetDeferral();
        try
        {
            var files = await ReadFilesAsync(e);
            var (target, position) = TargetAt(e, hit);
            var decision = vm.Outline.EvaluateDrop(target, (e.Modifiers & Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Control) != 0, files);
            e.AcceptedOperation = decision.IsAllowed ? DataPackageOperation.Move | DataPackageOperation.Copy : DataPackageOperation.None;
            e.DragUIOverride.Caption = decision.Caption;
            e.DragUIOverride.IsCaptionVisible = true;
            ShowDropIndicator(decision.IsAllowed ? hit.Node : null, position);
            ScheduleHoverExpand(decision.IsAllowed ? target : null);
        }
        finally
        {
            deferral.Complete();
        }
    }

    // DragLeave fires when the pointer moves between elements inside the item, so only a real exit resets the visuals.
    private void OutlineNav_DragLeave(object sender, DragEventArgs e)
    {
        var point = e.GetPosition(this);
        if (point.X < 0 || point.Y < 0 || point.X > ActualWidth || point.Y > ActualHeight)
            ResetDragVisuals();
    }

    private async void OutlineNav_Drop(object sender, DragEventArgs e)
    {
        var hit = ResolveAt(e);
        if (!hit.InOutline || ViewModel is not { } vm)
            return;

        ResetDragVisuals();
        var deferral = e.GetDeferral();
        try
        {
            var (target, _) = TargetAt(e, hit);
            var files = await ReadFilesAsync(e);
            if (files != null)
                await vm.Outline.DropFilesAsync(files, target);
            else
                await vm.Outline.DropAsync(target, (e.Modifiers & Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Control) != 0);
        }
        finally
        {
            vm.Outline.EndDrag();
            deferral.Complete();
        }
    }

    // The source of a drag event is the element with AllowDrop, not the element under the pointer, so the pointer decides.
    private OutlineHit ResolveAt(DragEventArgs e)
    {
        var top = VisualTreeHelper.FindElementsInHostCoordinates(e.GetPosition(null), this).FirstOrDefault();
        return Resolve(top ?? e.OriginalSource as DependencyObject);
    }

    private static async Task<IReadOnlyList<string>?> ReadFilesAsync(DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return null;

        var items = await e.DataView.GetStorageItemsAsync();
        return items.OfType<StorageFile>().Select(f => f.Path).ToList();
    }

    // Finds the item under the pointer and whether the pointer is above, on, or below its own row.
    private (SidebarDropTarget Target, SidebarDropPosition? Position) TargetAt(DragEventArgs e, OutlineHit hit)
    {
        if (hit.Node is not { IsSelectable: true } node || hit.Container is not { } container)
            return (new SidebarDropTarget(SidebarDropArea.OutlineBlank), null);

        var area = node.Kind switch
        {
            OutlineNodeKind.Library => SidebarDropArea.OutlineLibrary,
            OutlineNodeKind.Folder => SidebarDropArea.OutlineFolder,
            _ => SidebarDropArea.OutlinePlaylist,
        };
        var canContain = ViewModel?.Outline.IsNodeDrag != true || node.Kind == OutlineNodeKind.Folder;
        var position = SidebarInsertMath.OutlinePosition(e.GetPosition(container).Y, 0, RowHeight(container), canContain);
        return (new SidebarDropTarget(area, node.Id, node.Name, position), position);
    }

    // An expanded folder item also holds its children, so its own row is the presenter part of its template.
    private static double RowHeight(NavigationViewItem container) =>
        FindByName(container, "PresenterContentRootGrid")?.ActualHeight is > 0 and var height ? height : container.ActualHeight;

    private static FrameworkElement? FindByName(DependencyObject root, string name)
    {
        var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement element && element.Name == name)
                return element;

            if (FindByName(child, name) is { } found)
                return found;
        }

        return null;
    }

    private void ShowDropIndicator(OutlineNodeViewModel? node, SidebarDropPosition? position)
    {
        if (!ReferenceEquals(_indicatorNode, node) && _indicatorNode != null)
            _indicatorNode.DropIndicator = null;

        _indicatorNode = node;
        if (node != null)
            node.DropIndicator = position;
    }

    private void ScheduleHoverExpand(SidebarDropTarget? target)
    {
        var node = target is { Area: SidebarDropArea.OutlineFolder, Position: SidebarDropPosition.Into, Id: { } id }
            ? ViewModel?.Outline.FindNode(OutlineNodeKind.Folder, id)
            : null;
        if (node == null || node.IsExpanded)
        {
            _hoverTimer?.Stop();
            _hoverNode = null;
            return;
        }

        if (ReferenceEquals(_hoverNode, node))
            return;

        _hoverNode = node;
        _hoverTimer ??= DispatcherQueue.CreateTimer();
        _hoverTimer.Interval = TimeSpan.FromMilliseconds(HoverExpandMilliseconds);
        _hoverTimer.IsRepeating = false;
        _hoverTimer.Tick -= HoverTimer_Tick;
        _hoverTimer.Tick += HoverTimer_Tick;
        _hoverTimer.Start();
    }

    private void HoverTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        sender.Stop();
        if (_hoverNode != null)
            _hoverNode.IsExpanded = true;

        _hoverNode = null;
    }

    private void ResetDragVisuals()
    {
        ShowDropIndicator(null, null);
        _hoverTimer?.Stop();
        _hoverNode = null;
    }
}
