using System.ComponentModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Features.Show.Sidebar;

/// <summary>
/// Items pane shell (LIB-062 to LIB-073). Opens menus, reports selection to the view model, and turns pointer and key
/// input into view-model calls. Logic stays in <see cref="SourceItemsViewModel"/>. Keys are in
/// <c>SourceItemsView.Keys.cs</c>, drag and drop in <c>SourceItemsView.DragDrop.cs</c>, and the header (count text,
/// filter box, adaptive layout) in <c>SourceItemsView.Header.cs</c>.
/// </summary>
public sealed partial class SourceItemsView : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(SourceItemsViewModel),
        typeof(SourceItemsView),
        new PropertyMetadata(null, OnViewModelChanged));

    private bool _syncingSelection;

    public SourceItemsView()
    {
        InitializeComponent();
    }

    public SourceItemsViewModel? ViewModel
    {
        get => (SourceItemsViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    // The default ListViewItem style is used as is. A row only needs to fill the width and to carry its automation name (LIB-076).
    private void ItemsList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer is not ListViewItem container)
            return;

        container.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        // A binding, not a one-time value: a rename changes the label while the container stays realized.
        if (args.Item is SourceItemRowViewModel row)
        {
            Microsoft.UI.Xaml.Data.BindingOperations.SetBinding(
                container,
                Microsoft.UI.Xaml.Automation.AutomationProperties.NameProperty,
                new Microsoft.UI.Xaml.Data.Binding { Source = row, Path = new PropertyPath(nameof(SourceItemRowViewModel.AutomationName)) });
        }
    }
    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (SourceItemsView)d;
        if (e.OldValue is SourceItemsViewModel oldVm)
        {
            oldVm.SelectionRequested -= view.ViewModel_SelectionRequested;
            oldVm.RenameEnded -= view.ViewModel_RenameEnded;
            oldVm.PropertyChanged -= view.ViewModel_PropertyChanged;
        }

        if (e.NewValue is SourceItemsViewModel newVm)
        {
            newVm.SelectionRequested += view.ViewModel_SelectionRequested;
            newVm.RenameEnded += view.ViewModel_RenameEnded;
            newVm.PropertyChanged += view.ViewModel_PropertyChanged;
        }

        view.SyncFilterBox();
    }

    private void ItemsAddButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm && sender is FrameworkElement anchor)
            SidebarMenuFactory.CreateItemsCreateMenu(vm)?.ShowAt(anchor);
    }

    private void ItemsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection)
            return;

        ViewModel?.SetSelectedRows(ItemsList.SelectedItems.OfType<SourceItemRowViewModel>().ToList());
    }

    // Programmatic selection: after a create, Show in Library, Escape, and Ctrl+A.
    private void ViewModel_SelectionRequested(object? sender, IReadOnlyList<string> ids)
    {
        var wanted = ViewModel?.Rows.Where(r => ids.Contains(r.RowId)).ToList() ?? new List<SourceItemRowViewModel>();
        _syncingSelection = true;
        try
        {
            ItemsList.SelectedItems.Clear();
            foreach (var row in wanted)
                ItemsList.SelectedItems.Add(row);
        }
        finally
        {
            _syncingSelection = false;
        }

        ViewModel?.SetSelectedRows(wanted);
        if (wanted.Count > 0)
            ItemsList.ScrollIntoView(wanted[0]);
    }

    // After a rename the row keeps selection and takes focus back (LIB-068).
    private void ViewModel_RenameEnded(object? sender, SourceItemRowViewModel row)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!ItemsList.SelectedItems.Contains(row))
                ItemsList.SelectedItems.Add(row);

            if (SidebarRenameBox.IsFocusFree(XamlRoot))
                (ItemsList.ContainerFromItem(row) as Control)?.Focus(FocusState.Programmatic);
        });
    }

    private void ItemsList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        // Only a double click on a row activates it; a single click never takes anything live (I1).
        if (RowAt(e.OriginalSource as DependencyObject) != null)
            ViewModel?.ActivateCommand.Execute(null);
    }

    private void ItemsList_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (ViewModel is not { SourceKind: { } source } vm)
            return;

        args.Handled = true;
        var row = RowAt(args.OriginalSource as DependencyObject);
        if (row != null && !ItemsList.SelectedItems.Contains(row))
        {
            // A right click on an unselected row selects it first (LIB-070).
            ItemsList.SelectedItems.Clear();
            ItemsList.SelectedItems.Add(row);
        }

        var hasPoint = args.TryGetPosition(ItemsList, out var point);
        _ = ShowMenuAsync(vm, source, row == null && hasPoint, hasPoint ? point : (Windows.Foundation.Point?)null);
    }

    private async Task ShowMenuAsync(SourceItemsViewModel vm, Models.Show.Sidebar.SidebarSourceKind source, bool emptySpace, Windows.Foundation.Point? point)
    {
        MenuFlyout? menu;
        try
        {
            await vm.PrepareMenuAsync();
            var rows = ItemsList.SelectedItems.OfType<SourceItemRowViewModel>().ToList();
            menu = rows.Count > 0 && !emptySpace
                ? SidebarMenuFactory.CreateRowMenu(vm, source, rows)
                : SidebarMenuFactory.CreateItemsCreateMenu(vm);
        }
        catch (Exception ex)
        {
            vm.ReportUiFailure("Could not open the menu", ex);
            return;
        }
        if (menu == null)
            return;

        var options = point is { } p ? new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions { Position = p } : new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions();
        menu.ShowAt(ItemsList, options);
    }

    private SourceItemRowViewModel? RowAt(DependencyObject? source)
    {
        for (var node = source; node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ListViewItem item)
                return ItemsList.ItemFromContainer(item) as SourceItemRowViewModel;
        }

        return null;
    }
}
