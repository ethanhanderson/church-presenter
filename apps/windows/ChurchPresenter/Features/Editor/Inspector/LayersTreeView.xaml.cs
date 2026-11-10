using ChurchPresenter.Services.Editor;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace ChurchPresenter.Features.Editor.Inspector;

public sealed partial class LayersTreeView : UserControl
{
    private EditorLayerTreeItem? _renamingItem;
    private bool _committingRename;
    private bool _renameBoxReady;
    private bool _syncingSelection;
    private EditorWorkspaceViewModel? _subscribedViewModel;

    public LayersTreeView()
    {
        InitializeComponent();
        DataContextChanged += LayersTreeView_DataContextChanged;
        Loaded += (_, _) => BindLayerListSource();
        Unloaded += LayersTreeView_Unloaded;
    }

    private void LayersTreeView_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (_subscribedViewModel != null)
            _subscribedViewModel.PropertyChanged -= ViewModel_PropertyChanged;

        _subscribedViewModel = args.NewValue as EditorWorkspaceViewModel;
        if (_subscribedViewModel != null)
            _subscribedViewModel.PropertyChanged += ViewModel_PropertyChanged;

        BindLayerListSource();
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(EditorWorkspaceViewModel.SelectedLayer), StringComparison.Ordinal))
        {
            SyncSelectionFromViewModel();
            return;
        }

        if (string.Equals(e.PropertyName, nameof(EditorWorkspaceViewModel.LayerSearchFilter), StringComparison.Ordinal))
        {
            BindLayerListSource();
            SyncSelectionFromViewModel();
            return;
        }

        if (string.Equals(e.PropertyName, nameof(EditorWorkspaceViewModel.FilteredLayerTreeItems), StringComparison.Ordinal))
        {
            CancelInlineRename();
            if (!string.IsNullOrWhiteSpace(ViewModel?.LayerSearchFilter))
                BindLayerListSource();

            SyncSelectionFromViewModel();
        }
    }

    private void BindLayerListSource()
    {
        if (ViewModel == null)
        {
            LayersList.ItemsSource = null;
            return;
        }

        if (string.IsNullOrWhiteSpace(ViewModel.LayerSearchFilter))
        {
            if (!ReferenceEquals(LayersList.ItemsSource, ViewModel.LayerTreeItems))
                LayersList.ItemsSource = ViewModel.LayerTreeItems;
            return;
        }

        LayersList.ItemsSource = ViewModel.LayerTreeItems
            .Where(item => item.Name.Contains(ViewModel.LayerSearchFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    internal bool IsRenamingLayer => _renamingItem?.IsRenaming == true;

    internal bool IsLayersInputFocused =>
        IsRenamingLayer
        || LayersList.FocusState != FocusState.Unfocused
        || LayerSearchBox.FocusState != FocusState.Unfocused;

    public EditorWorkspaceViewModel? ViewModel => DataContext as EditorWorkspaceViewModel;

    public ListView LayersListView => LayersList;

    private void LayersList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer is not ListViewItem container)
            return;

        container.ContextFlyout = LayerContextFlyout;
        container.IsDoubleTapEnabled = false;
        container.PointerEntered -= LayerContainer_PointerEntered;
        container.PointerExited -= LayerContainer_PointerExited;
        if (args.InRecycleQueue)
            return;

        container.PointerEntered += LayerContainer_PointerEntered;
        container.PointerExited += LayerContainer_PointerExited;
    }

    private void LayerContainer_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (sender is ListViewItem container && LayersList.ItemFromContainer(container) is EditorLayerTreeItem item)
            ViewModel?.SetCanvasHoverFromLayerId(item.Id);
    }

    private void LayerContainer_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        ViewModel?.ClearCanvasHover();
    }

    private EditorLayerTreeItem? GetContextLayerItem(object sender)
    {
        if (GetLayerItem(sender) is EditorLayerTreeItem fromSender)
            return fromSender;

        if (LayerContextFlyout.Target is FrameworkElement target)
        {
            if (target.DataContext is EditorLayerTreeItem fromTarget)
                return fromTarget;

            if (LayersList.ItemFromContainer(target) is EditorLayerTreeItem fromContainer)
                return fromContainer;
        }

        return LayersList.SelectedItem as EditorLayerTreeItem;
    }

    private void LayersList_GotFocus(object sender, RoutedEventArgs e)
    {
        if (IsRenamingLayer)
            return;

        SyncSelectionFromViewModel();
    }

    private void LayersList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not EditorLayerTreeItem item)
            return;

        if (ReferenceEquals(item, _renamingItem))
            return;

        CancelInlineRename();
        LayersList.SelectedItem = item;
        ViewModel?.SelectLayerById(item.Id);
    }

    private void LayersList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection || ViewModel == null)
            return;

        if (LayersList.SelectedItem is EditorLayerTreeItem item)
            ViewModel.SelectLayerById(item.Id);
    }

    private void LayersList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (ViewModel == null || !ViewModel.CanReorderLayers)
            return;

        if (args.DropResult == DataPackageOperation.None)
        {
            ViewModel.RestoreLayerListFromDocument();
            return;
        }

        var displayOrderIds = ViewModel.LayerTreeItems.Select(item => item.Id).ToList();
        if (displayOrderIds.Count == 0)
            return;

        ViewModel.ReorderLayerTreeItems(displayOrderIds);
    }

    private void LayerNameText_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement element
            || !LayerInlineRename.IsNameTextDoubleTapSource(AutomationProperties.GetAutomationId(element)))
        {
            return;
        }

        if (GetLayerItem(sender) is not EditorLayerTreeItem item)
            return;

        BeginInlineRename(item);
        e.Handled = true;
    }

    private void LayersList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (IsRenamingLayer)
            return;

        if (ViewModel == null)
            return;

        switch (e.Key)
        {
            case VirtualKey.F2:
                BeginInlineRenameForSelectedItem();
                e.Handled = true;
                break;
        }
    }

    internal void DeleteSelectedLayerFromList()
    {
        if (ViewModel == null)
            return;

        CancelInlineRename();
        ClearListSelection();

        if (ViewModel.DeleteLayerCommand.CanExecute(null))
            ViewModel.DeleteLayerCommand.Execute(null);
    }

    private void ClearListSelection()
    {
        _syncingSelection = true;
        LayersList.SelectedItem = null;
        _syncingSelection = false;
    }

    private void RenameLayerAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (IsRenamingLayer)
        {
            args.Handled = true;
            return;
        }

        BeginInlineRenameForSelectedItem();
        args.Handled = true;
    }

    private void MoveLayerForwardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (IsRenamingLayer)
        {
            args.Handled = true;
            return;
        }

        ViewModel?.MoveSelectedLayerForward();
        args.Handled = true;
    }

    private void MoveLayerBackwardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (IsRenamingLayer)
        {
            args.Handled = true;
            return;
        }

        ViewModel?.MoveSelectedLayerBackward();
        args.Handled = true;
    }

    private void MoveLayerToFrontAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (IsRenamingLayer)
        {
            args.Handled = true;
            return;
        }

        ViewModel?.MoveSelectedLayerToFront();
        args.Handled = true;
    }

    private void MoveLayerToBackAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (IsRenamingLayer)
        {
            args.Handled = true;
            return;
        }

        ViewModel?.MoveSelectedLayerToBack();
        args.Handled = true;
    }

    private void LayerContextFlyout_Opening(object sender, object e)
    {
        if (sender is not MenuFlyout flyout || ViewModel == null)
            return;

        EditorLayerTreeItem? item = GetContextLayerItem(flyout);
        if (item != null)
        {
            ViewModel.SelectLayerById(item.Id);
            LayersList.SelectedItem = item;
        }

        string? layerId = item?.Id;
        bool canBringForward = ViewModel.CanBringLayerForward(layerId);
        bool canSendBackward = ViewModel.CanSendLayerBackward(layerId);

        foreach (MenuFlyoutItem menuItem in flyout.Items.OfType<MenuFlyoutItem>())
        {
            switch (menuItem.Text)
            {
                case "Bring forward":
                case "Bring to front":
                    menuItem.IsEnabled = canBringForward;
                    break;
                case "Send backward":
                case "Send to back":
                    menuItem.IsEnabled = canSendBackward;
                    break;
            }
        }
    }

    private void DeleteLayerMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextLayerItem(sender) is EditorLayerTreeItem item)
        {
            ViewModel?.SelectLayerById(item.Id);
            LayersList.SelectedItem = item;
            DeleteSelectedLayerFromList();
        }
    }

    private void ToggleVisibilityMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextLayerItem(sender) is EditorLayerTreeItem item)
            ViewModel?.ToggleLayerVisibility(item);
    }

    private void ToggleLockMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextLayerItem(sender) is EditorLayerTreeItem item)
            ViewModel?.ToggleLayerLock(item);
    }

    private void MoveLayerForwardMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextLayerItem(sender) is EditorLayerTreeItem item)
        {
            ViewModel?.SelectLayerById(item.Id);
            ViewModel?.MoveLayerForward(item.Id);
        }
    }

    private void MoveLayerBackwardMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextLayerItem(sender) is EditorLayerTreeItem item)
        {
            ViewModel?.SelectLayerById(item.Id);
            ViewModel?.MoveLayerBackward(item.Id);
        }
    }

    private void MoveLayerToFrontMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextLayerItem(sender) is EditorLayerTreeItem item)
        {
            ViewModel?.SelectLayerById(item.Id);
            ViewModel?.MoveLayerToFront(item.Id);
        }
    }

    private void MoveLayerToBackMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextLayerItem(sender) is EditorLayerTreeItem item)
        {
            ViewModel?.SelectLayerById(item.Id);
            ViewModel?.MoveLayerToBack(item.Id);
        }
    }

    private void ToggleVisibilityButton_Click(object sender, RoutedEventArgs e)
    {
        if (GetLayerItem(sender) is EditorLayerTreeItem item)
            ViewModel?.ToggleLayerVisibility(item);
    }

    private void ToggleLockButton_Click(object sender, RoutedEventArgs e)
    {
        if (GetLayerItem(sender) is EditorLayerTreeItem item)
            ViewModel?.ToggleLayerLock(item);
    }

    private static EditorLayerTreeItem? GetLayerItem(object? sender)
    {
        if (sender is MenuFlyoutItem menuItem)
        {
            if (menuItem.DataContext is EditorLayerTreeItem fromMenu)
                return fromMenu;

            if (menuItem.Parent is MenuFlyout flyout)
                return GetLayerItem(flyout.Target);
        }

        if (sender is not FrameworkElement element)
            return null;

        if (element.Tag is EditorLayerTreeItem tagged)
            return tagged;

        if (element.DataContext is EditorLayerTreeItem fromContext)
            return fromContext;

        return (element.Parent as FrameworkElement)?.DataContext as EditorLayerTreeItem;
    }

    private void RenameLayerMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (GetContextLayerItem(sender) is EditorLayerTreeItem item)
            BeginInlineRename(item);
    }

    private void LayersTreeView_Unloaded(object sender, RoutedEventArgs e) => CancelInlineRename();

    private void BeginInlineRenameForSelectedItem()
    {
        if (LayersList.SelectedItem is EditorLayerTreeItem item)
            BeginInlineRename(item);
    }

    private void BeginInlineRename(EditorLayerTreeItem item)
    {
        if (item.IsRenaming)
            return;

        CancelInlineRename();
        ViewModel?.SelectLayerById(item.Id);
        LayersList.SelectedItem = item;
        LayersList.ScrollIntoView(item);

        _renameBoxReady = false;
        _renamingItem = item;
        item.BeginRename();
        FocusRenameBox(item);
    }

    private void LayerRenameBox_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || GetLayerItem(box) is not EditorLayerTreeItem item)
            return;

        if (!ReferenceEquals(_renamingItem, item) || !item.IsRenaming)
            return;

        FocusRenameBox(box);
    }

    private void LayerRenameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box)
            return;

        if (!_renameBoxReady)
        {
            if (_renamingItem != null)
                FocusRenameBox(_renamingItem);
            return;
        }

        FinishInlineRename(InlineRenameCloseTrigger.LightDismiss, box.Text);
    }

    private void LayerRenameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not TextBox box)
            return;

        switch (e.Key)
        {
            case VirtualKey.Enter:
                FinishInlineRename(InlineRenameCloseTrigger.Confirm, box.Text);
                e.Handled = true;
                break;
            case VirtualKey.Escape:
                FinishInlineRename(InlineRenameCloseTrigger.Cancel, box.Text);
                e.Handled = true;
                break;
        }
    }

    private void CancelInlineRename()
    {
        if (_renamingItem == null)
            return;

        FinishInlineRename(InlineRenameCloseTrigger.Cancel);
    }

    private void FinishInlineRename(InlineRenameCloseTrigger trigger, string? draft = null)
    {
        if (_committingRename || _renamingItem == null)
            return;

        EditorLayerTreeItem item = _renamingItem;
        if (!LayerInlineRename.CanClose(item.IsRenaming, _committingRename))
        {
            item.CancelRename();
            _renamingItem = null;
            return;
        }

        _renameBoxReady = false;
        _committingRename = true;
        try
        {
            string resolvedDraft = draft ?? item.RenameDraft;
            InlineRenameCloseAction action = LayerInlineRename.Decide(item.Name, resolvedDraft, trigger);
            if (action == InlineRenameCloseAction.Commit && ViewModel != null)
                ViewModel.RenameLayerTreeItem(item, resolvedDraft);
            else
                item.CancelRename();

            _renamingItem = null;
            SyncSelection();
            if (LayerInlineRename.ShouldRestoreListFocus(trigger))
                LayersList.Focus(FocusState.Programmatic);
        }
        finally
        {
            _committingRename = false;
        }
    }

    private void FocusRenameBox(EditorLayerTreeItem item)
    {
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!ReferenceEquals(_renamingItem, item) || !item.IsRenaming)
                return;

            if (FindRenameBox(item) is not TextBox box)
                return;

            FocusRenameBox(box);
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (!ReferenceEquals(_renamingItem, item) || !item.IsRenaming)
                    return;

                FocusRenameBox(box);
                _renameBoxReady = true;
            });
        });
    }

    private static void FocusRenameBox(TextBox box)
    {
        box.SelectAll();
        box.Focus(FocusState.Programmatic);
    }

    private TextBox? FindRenameBox(EditorLayerTreeItem item)
    {
        if (LayersList.ContainerFromItem(item) is not DependencyObject container)
            return null;

        return FindDescendantByAutomationId(container, LayerInlineRename.RenameBoxAutomationId) as TextBox;
    }

    private static FrameworkElement? FindDescendantByAutomationId(DependencyObject root, string automationId)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement element
                && string.Equals(
                    AutomationProperties.GetAutomationId(element),
                    automationId,
                    StringComparison.Ordinal))
            {
                return element;
            }

            if (FindDescendantByAutomationId(child, automationId) is FrameworkElement nested)
                return nested;
        }

        return null;
    }

    internal void SyncSelection()
    {
        SyncSelectionFromViewModel();
    }

    private void SyncSelectionFromViewModel()
    {
        if (ViewModel?.SelectedLayer == null)
        {
            ClearListSelection();
            return;
        }

        EditorLayerTreeItem? selected = ViewModel.LayerTreeItems.FirstOrDefault(item =>
            string.Equals(item.Id, ViewModel.SelectedLayer.Id, StringComparison.OrdinalIgnoreCase));

        _syncingSelection = true;
        LayersList.SelectedItem = selected;
        _syncingSelection = false;
    }
}
