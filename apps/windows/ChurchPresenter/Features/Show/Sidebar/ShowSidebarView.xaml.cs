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

    // The template keeps an empty 48 DIP area for the NavigationView AutoSuggestBox, which this view does not use. Collapse it.
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("AutoSuggestArea") is UIElement area)
            area.Visibility = Visibility.Collapsed;
    }

    public ShowSidebarViewModel? ViewModel
    {
        get => (ShowSidebarViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    /// <summary>
    /// Ctrl+F: focuses the filter box (interim quick search, LIB-072). A closed pane opens first, because the
    /// filter box is in the items pane header, which a closed pane hides.
    /// </summary>
    public void FocusItemsFilter()
    {
        if (!IsPaneOpen)
            IsPaneOpen = true;

        ItemsView.FocusFilter();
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
            oldVm.Notifier.Slot.PropertyChanged -= view.Notifier_PropertyChanged;
        }

        if (e.NewValue is ShowSidebarViewModel newVm)
        {
            newVm.Outline.PropertyChanged += view.Outline_PropertyChanged;
            newVm.Outline.RenameEnded += view.Outline_RenameEnded;
            newVm.Outline.MarkersApplied += view.Outline_MarkersApplied;
            newVm.PropertyChanged += view.ViewModel_PropertyChanged;
            newVm.Notifier.Slot.PropertyChanged += view.Notifier_PropertyChanged;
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

    // The footer is auto-sized, so its height is explicit. The sizer changes it; the preference follows (LIB-057).
    private void ApplyItemsPaneHeight()
    {
        if (ViewModel is not { } vm)
            return;

        ItemsPaneHost.MinHeight = WorkspaceDto.ShowSidebarItemsMinHeightDpi;
        ApplyItemsPaneLimits();
        // Height keeps the preference. MaxHeight limits only the rendered size, so a short pane
        // (for example, with the media drawer open) gets the preferred height back when it grows.
        var height = WorkspaceDto.NormalizeStoredShowSidebarItemsHeight(vm.ItemsPaneHeight);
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

    // Save only a user resize. When MaxHeight limits the rendered size, the rendered size differs from Height;
    // saving it then would lose the preference.
    private void ItemsPaneHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ViewModel is { } vm && IsPaneOpen && e.NewSize.Height >= WorkspaceDto.ShowSidebarItemsMinHeightDpi
            && Math.Abs(ItemsPaneHost.Height - e.NewSize.Height) <= 1
            && Math.Abs(vm.ItemsPaneHeight - e.NewSize.Height) > 1)
        {
            vm.ItemsPaneHeight = e.NewSize.Height;
        }
    }

    // The status icon sits in the pane header. A closed pane would hide it, so an alert opens the pane (I175).
    private void ApplyNotice()
    {
        if (ViewModel?.Notifier is not { } notifier)
            return;

        SidebarAlert.Slot = notifier.Slot;
        if (notifier.Slot.HasAlert && !IsPaneOpen)
            IsPaneOpen = true;
    }
}
