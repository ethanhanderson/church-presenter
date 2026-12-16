using System.ComponentModel;

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.System;
using Windows.UI.Core;

namespace ChurchPresenter.Features.Show.Sidebar;

// Outline behavior on the NavigationView menu (LIB-054 to LIB-061): selection, invoke, context menus, and keys.
// The view model owns the active source. The NavigationView SelectedItem follows it, and a user selection goes back to it.
public sealed partial class ShowSidebarView
{
    /// <summary>What a point in the pane resolves to: not the outline, blank outline space, or an outline item.</summary>
    private readonly record struct OutlineHit(bool InOutline, OutlineNodeViewModel? Node, NavigationViewItem? Container);

    private OutlineNodeViewModel? _selectedByNavigation;

    // The node of an outline item. Each item template stores its node in Tag (Tag="{x:Bind}"). NavigationView.MenuItemFromContainer is not used:
    // after the collection moves an item (a drag reorder), its container-to-item index goes stale and it returns a neighbor.
    internal static OutlineNodeViewModel? NodeOf(DependencyObject? container) => (container as FrameworkElement)?.Tag as OutlineNodeViewModel;

    // The realized item of a node, found by Tag for the same reason. Null when the item is not realized.
    private NavigationViewItem? ContainerOf(OutlineNodeViewModel node) => FindContainer(this, node);

    private static NavigationViewItem? FindContainer(DependencyObject root, OutlineNodeViewModel node)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is NavigationViewItem { Tag: OutlineNodeViewModel candidate } item && ReferenceEquals(candidate, node))
                return item;

            if (FindContainer(child, node) is { } found)
                return found;
        }

        return null;
    }

    private void Outline_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SourceOutlineViewModel.ActiveNode))
            SyncSelection();
    }

    private void Outline_MarkersApplied(object? sender, EventArgs e) => SyncSelection();

    // Native selection shows the active source. Setting it raises SelectionChanged, which sees the node is already active and does nothing.
    private void SyncSelection()
    {
        var node = ViewModel?.Outline.ActiveNode;
        if (!ReferenceEquals(SelectedItem, node))
            SelectedItem = node;
    }

    private void OutlineNav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not OutlineNodeViewModel { IsSelectable: true } node || ViewModel is not { } vm)
            return;

        if (ReferenceEquals(vm.Outline.ActiveNode, node))
            return;

        _selectedByNavigation = node;
        vm.Outline.SelectNodeCommand.Execute(node);
    }

    // Invoke is the reliable signal for a click or Enter. It selects the node when SelectionChanged did not (a NavigationView
    // whose selection was cleared by code may not raise it), and on the active node it refreshes the items pane (LIB-058).
    // The remembered node keeps one click from loading the source twice. A folder also expands or collapses natively here.
    private void OutlineNav_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        var handled = _selectedByNavigation;
        _selectedByNavigation = null;
        // InvokedItem is the item content (the template grid), so the node comes from the container.
        if (NodeOf(args.InvokedItemContainer) is OutlineNodeViewModel { IsSelectable: true } node && !ReferenceEquals(handled, node))
            ViewModel?.Outline.SelectNodeCommand.Execute(node);
    }
    // After a rename the item keeps selection and takes focus back (LIB-059).
    private void Outline_RenameEnded(object? sender, OutlineNodeViewModel node)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            SyncSelection();
            if (SidebarRenameBox.IsFocusFree(XamlRoot))
                ContainerOf(node)?.Focus(FocusState.Programmatic);
        });
    }

    // A closed pane collapses every folder, and an open pane does not bring them back. So the view model keeps the
    // operator's choice: only changes made with the pane open are written back, and opening the pane restores them (LIB-055).
    private void OutlineNav_Expanding(NavigationView sender, NavigationViewItemExpandingEventArgs args) =>
        WriteExpansion(args.ExpandingItemContainer, true);

    private void OutlineNav_Collapsed(NavigationView sender, NavigationViewItemCollapsedEventArgs args) =>
        WriteExpansion(args.CollapsedItemContainer, false);

    private void WriteExpansion(NavigationViewItemBase container, bool expanded)
    {
        if (IsPaneOpen && NodeOf(container) is { Kind: OutlineNodeKind.Folder } node)
            node.IsExpanded = expanded;
    }

    private void OutlineNav_PaneOpened(NavigationView sender, object args) =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, RestoreExpansion);

    // Parents come first in the flattened list, so a child container exists by the time its turn comes.
    private void RestoreExpansion()
    {
        if (ViewModel is not { } vm)
            return;

        foreach (var folder in vm.Outline.Flatten().Where(n => n.Kind == OutlineNodeKind.Folder))
        {
            if (ContainerOf(folder) is { } container && container.IsExpanded != folder.IsExpanded)
                container.IsExpanded = folder.IsExpanded;
        }
    }

    // The create menu depends on the selected node, so the flyout items are rebuilt each time it opens.
    private void OutlineAddMenu_Opening(object? sender, object e)
    {
        OutlineAddMenu.Items.Clear();
        if (ViewModel is { } vm)
            SidebarMenuFactory.FillOutlineCreateMenu(OutlineAddMenu, vm.Outline, SelectedItem as OutlineNodeViewModel);
    }

    private void OutlineNav_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (args.Handled || ViewModel is not { } vm)
            return;

        var hit = Resolve(args.OriginalSource as DependencyObject);
        if (!hit.InOutline)
            return;

        // A right click on an item selects it first. On empty space it shows the create menu (LIB-059).
        var node = hit.Node is { IsSelectable: true } ? hit.Node : null;
        if (node != null)
            vm.Outline.SelectNodeCommand.Execute(node);

        var menu = node == null
            ? SidebarMenuFactory.CreateOutlineCreateMenu(vm.Outline, null)
            : SidebarMenuFactory.CreateOutlineNodeMenu(vm.Outline, node);

        if (menu != null)
            SidebarMenuFactory.Show(menu, (FrameworkElement?)hit.Container ?? this, args);
    }

    private void OutlineNav_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || ViewModel is not { } vm || e.OriginalSource is TextBox or Microsoft.UI.Xaml.Controls.AutoSuggestBox)
            return;

        var hit = Resolve(e.OriginalSource as DependencyObject);
        var node = hit.Node ?? SelectedItem as OutlineNodeViewModel;
        if (!hit.InOutline || node is not { IsSelectable: true })
            return;

        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        switch (e.Key)
        {
            case VirtualKey.F2:
                vm.Outline.BeginRename(node);
                break;
            case VirtualKey.Delete:
                vm.Outline.DeleteNodeCommand.Execute(node);
                break;
            case VirtualKey.D when ctrl:
                vm.Outline.DuplicateNodeCommand.Execute(node);
                break;
            case VirtualKey.N when ctrl:
                vm.Outline.NewPresentationCommand.Execute(null);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    // Walks up from an element. A NavigationViewItem gives the node; the menu scroll area gives blank outline space.
    // The deck, the filter box, the header button, and the items pane are not the outline.
    private OutlineHit Resolve(DependencyObject? source)
    {
        NavigationViewItem? container = null;
        for (var current = source; current != null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, Content) || ReferenceEquals(current, ItemsPaneHost))
                return new OutlineHit(false, null, null);

            if (current is NavigationViewItem item && container == null)
            {
                container = item;
                if (NodeOf(item) is { } node)
                    return new OutlineHit(true, node, item);
            }
            else if (current is NavigationViewItemHeader)
            {
                return new OutlineHit(true, null, null);
            }
            else if (current is FrameworkElement { Name: MenuScrollViewerName })
            {
                return new OutlineHit(true, null, null);
            }
        }

        return new OutlineHit(false, null, null);
    }

    /// <summary>Template part of the NavigationView that scrolls the menu items.</summary>
    private const string MenuScrollViewerName = "MenuItemsScrollViewer";
}
