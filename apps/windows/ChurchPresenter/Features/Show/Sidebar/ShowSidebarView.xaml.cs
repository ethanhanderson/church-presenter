using System.ComponentModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Features.Show.Sidebar;

/// <summary>
/// The Show page <c>NavigationView</c> (LIB-054 to LIB-077): the outline is its menu, the items pane is its pane footer,
/// and its <c>Content</c> is the deck, which <c>ShowPage</c> sets. Holds no logic: it binds to <see cref="ViewModel"/>,
/// which <c>ShowPage</c> injects. The view never resolves services (invariant I3). Outline selection, menus, and keys are in
/// <c>ShowSidebarView.Outline.cs</c>; outline drag and drop is in <c>ShowSidebarView.OutlineDragDrop.cs</c>.
/// </summary>
public sealed partial class ShowSidebarView : NavigationView
{
    /// <summary>Height the outline keeps when the operator drags the divider up. A layout floor, not a style value.</summary>
    private const double MinOutlineAreaDpi = 220;

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ShowSidebarViewModel),
        typeof(ShowSidebarView),
        new PropertyMetadata(null, OnViewModelChanged));

    public ShowSidebarView()
    {
        InitializeComponent();
        OutlineBadgeStyles.Register((Style)Resources["LiveOnBadgeStyle"], (Style)Resources["LiveOffBadgeStyle"], (Style)Resources["MarkerBadgeStyle"]);
        AllowDrop = true;
        DragOver += OutlineNav_DragOver;
        DragLeave += OutlineNav_DragLeave;
        Drop += OutlineNav_Drop;
        ContextRequested += OutlineNav_ContextRequested;
        KeyDown += OutlineNav_KeyDown;
        SizeChanged += (_, _) => ApplyItemsPaneLimits();
    }

    public ShowSidebarViewModel? ViewModel
    {
        get => (ShowSidebarViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    /// <summary>
    /// Ctrl+F: focuses the filter box (interim quick search, LIB-072). A closed pane opens first, because the
    /// standard search button is all it shows.
    /// </summary>
    public void FocusItemsFilter()
    {
        if (!IsPaneOpen)
            IsPaneOpen = true;

        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            ItemsFilterBox.Focus(FocusState.Keyboard);
        });
    }

    /// <summary>True when the element belongs to the navigation pane (outline, filter, header, items pane) and not to the deck.</summary>
    public bool ContainsPaneElement(DependencyObject? source)
    {
        for (var node = source; node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (ReferenceEquals(node, Content))
                return false;

            if (ReferenceEquals(node, this))
                return true;
        }

        return false;
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (ShowSidebarView)d;
        if (e.OldValue is ShowSidebarViewModel oldVm)
        {
            oldVm.Outline.PropertyChanged -= view.Outline_PropertyChanged;
            oldVm.Outline.RenameEnded -= view.Outline_RenameEnded;
            oldVm.Outline.MarkersApplied -= view.Outline_MarkersApplied;
            oldVm.PropertyChanged -= view.ViewModel_PropertyChanged;
            oldVm.Notifier.PropertyChanged -= view.Notifier_PropertyChanged;
            oldVm.Items.PropertyChanged -= view.Items_PropertyChanged;
        }

        if (e.NewValue is ShowSidebarViewModel newVm)
        {
            newVm.Outline.PropertyChanged += view.Outline_PropertyChanged;
            newVm.Outline.RenameEnded += view.Outline_RenameEnded;
            newVm.Outline.MarkersApplied += view.Outline_MarkersApplied;
            newVm.PropertyChanged += view.ViewModel_PropertyChanged;
            newVm.Notifier.PropertyChanged += view.Notifier_PropertyChanged;
            newVm.Items.PropertyChanged += view.Items_PropertyChanged;
        }

        view.ApplyItemsPaneHeight();
        view.ApplyNotice();
        view.SyncSelection();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShowSidebarViewModel.ItemsPaneHeight))
            ApplyItemsPaneHeight();
    }

    private void Notifier_PropertyChanged(object? sender, PropertyChangedEventArgs e) => ApplyNotice();

    // The filter text is cleared by the view model when the source changes; the box follows (LIB-072).
    private void Items_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SourceItemsViewModel.FilterText) && ViewModel is { } vm && ItemsFilterBox.Text != vm.Items.FilterText)
            ItemsFilterBox.Text = vm.Items.FilterText;
    }

    // The footer is auto-sized, so its height is explicit. The sizer changes it; the preference follows (LIB-057).
    private void ApplyItemsPaneHeight()
    {
        if (ViewModel is not { } vm)
            return;

        ItemsPaneHost.MinHeight = WorkspaceDto.ShowSidebarItemsMinHeightDpi;
        ApplyItemsPaneLimits();
        var height = Math.Min(WorkspaceDto.NormalizeStoredShowSidebarItemsHeight(vm.ItemsPaneHeight), ItemsPaneHost.MaxHeight);
        if (Math.Abs(ItemsPaneHost.Height - height) > 1 || double.IsNaN(ItemsPaneHost.Height))
            ItemsPaneHost.Height = height;
    }

    private void ApplyItemsPaneLimits()
    {
        if (ActualHeight <= 0)
        {
            ItemsPaneHost.MaxHeight = double.PositiveInfinity;
            return;
        }

        ItemsPaneHost.MaxHeight = Math.Max(WorkspaceDto.ShowSidebarItemsMinHeightDpi, ActualHeight - MinOutlineAreaDpi);
    }

    private void ItemsPaneHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ViewModel is { } vm && IsPaneOpen && e.NewSize.Height >= WorkspaceDto.ShowSidebarItemsMinHeightDpi
            && Math.Abs(vm.ItemsPaneHeight - e.NewSize.Height) > 1)
        {
            vm.ItemsPaneHeight = e.NewSize.Height;
        }
    }

    // The notice sits in the pane footer. A closed pane would hide it, so a notice opens the pane.
    private void ApplyNotice()
    {
        if (ViewModel?.Notifier is not { } notifier)
            return;

        NoticeBar.Message = notifier.Message;
        NoticeBar.Severity = notifier.Severity switch
        {
            SidebarNoticeSeverity.Success => InfoBarSeverity.Success,
            SidebarNoticeSeverity.Warning => InfoBarSeverity.Warning,
            SidebarNoticeSeverity.Error => InfoBarSeverity.Error,
            _ => InfoBarSeverity.Informational,
        };
        NoticeBar.IsOpen = notifier.IsOpen;
        if (notifier.IsOpen && !IsPaneOpen)
            IsPaneOpen = true;
    }

    private void NoticeBar_Closed(InfoBar sender, InfoBarClosedEventArgs args) => ViewModel?.Notifier.DismissCommand.Execute(null);
}
