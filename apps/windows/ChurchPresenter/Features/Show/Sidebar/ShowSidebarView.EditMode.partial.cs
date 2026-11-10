using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

using ChurchPresenter.Features.Show.Sources;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace ChurchPresenter.Features.Show.Sidebar;

public sealed partial class ShowSidebarView
{
    private bool _sourcesEditMode;
    private bool _suppressEditListSelectionChanged;
    private bool _editPaneListsConfigured;
    private readonly List<ShowEditSourceContainerRow> _editSourceContainerRows = new();

    private enum SourcesEditSelectionKind
    {
        None,
        Container,
        Presentation,
    }

    private SourcesEditSelectionKind _activeEditSelectionKind;
    private ShowSourceNavigationTag? _activeEditContainerTag;

    private bool SourcesEditMode => _sourcesEditMode;

    private void SourcesEditToggle_Checked(object sender, RoutedEventArgs e) => SetSourcesEditMode(true);

    private void SourcesEditToggle_Unchecked(object sender, RoutedEventArgs e) => SetSourcesEditMode(false);

    private void SetSourcesEditMode(bool enabled)
    {
        if (_sourcesEditMode == enabled)
            return;

        if (_inlineRenameSourceTag != null)
            CancelSourceInlineRename();

        if (enabled)
        {
            if (!string.IsNullOrWhiteSpace(_sourcesSearchText))
            {
                _sourcesSearchText = string.Empty;
                SourcesSearchBox.Text = string.Empty;
            }

            _sourcesEditMode = true;
            CancelPendingSourceNavigationViewModelInvoke();
            RebuildSourcesNavigation();
            SyncEditListSelectionFromTags();
            return;
        }

        _sourcesEditMode = false;
        CommitEditListSelectionToViewModel();
        ClearSourceNavigationTagSelection();
        RebuildSourcesNavigation();
        UpdateSourcesNavigationSelection();
    }

    private void ClearEditListRegistry()
    {
        _activeEditSelectionKind = SourcesEditSelectionKind.None;
        _activeEditContainerTag = null;
        _editSourceContainerRows.Clear();

        if (!_editPaneListsConfigured)
            return;

        SourcesEditSourcesList.SelectedItems.Clear();
        SourcesEditPresentationsList.SelectedItems.Clear();
        SourcesEditPresentationsList.ItemsSource = null;
    }

    private void RebuildSourcesEditNavigation()
    {
        MenuItems.Clear();
        ClearEditListRegistry();
        EnsureEditPaneListsConfigured();
        SourcesEditPaneHost.Visibility = Visibility.Visible;

        UpdateSourcesSearchBoxHost();
        UpdateContentActionButton();
        SourcesSearchBox.Visibility = Visibility.Collapsed;
        if (AutoSuggestBox == SourcesSearchBox)
            AutoSuggestBox = null;

        _editSourceContainerRows.Clear();
        foreach (var library in ViewModel.LibraryTreeItems)
            _editSourceContainerRows.Add(ShowEditSourceContainerRow.FromLibrary(library));
        foreach (var playlist in ViewModel.PlaylistTreeItems)
            _editSourceContainerRows.Add(ShowEditSourceContainerRow.FromPlaylist(playlist));

        SourcesEditSourcesList.ItemsSource = _editSourceContainerRows;

        var hasSources = _editSourceContainerRows.Count > 0;
        SourcesEditSourcesList.Visibility = hasSources ? Visibility.Visible : Visibility.Collapsed;
        SourcesEditSourcesEmptyLabel.Visibility = hasSources ? Visibility.Collapsed : Visibility.Visible;

        RefreshEditPresentationsList();
    }

    private void EnsureEditPaneListsConfigured()
    {
        if (_editPaneListsConfigured)
            return;

        ConfigureEditContainerList(SourcesEditSourcesList);
        ConfigureEditPresentationList(SourcesEditPresentationsList);

        SourcesEditSourcesList.SelectionChanged += EditSourcesList_SelectionChanged;
        SourcesEditPresentationsList.SelectionChanged += EditPresentationsList_SelectionChanged;

        _editPaneListsConfigured = true;
    }

    private void ConfigureEditContainerList(ListView listView)
    {
        listView.AllowDrop = false;
        listView.CanReorderItems = false;
        listView.CanDragItems = false;
        listView.IsSwipeEnabled = false;
        listView.PreviewKeyDown += SourcesEditList_PreviewKeyDown;
        AttachEditListContainerContentChanging(listView, isPresentation: false);
    }

    private void ConfigureEditPresentationList(ListView listView)
    {
        listView.IsSwipeEnabled = false;
        listView.PreviewKeyDown += SourcesEditList_PreviewKeyDown;
        listView.DragItemsCompleted += PresentationEditList_DragItemsCompleted;
        AttachEditListContainerContentChanging(listView, isPresentation: true);
    }

    private void RefreshEditPresentationsList()
    {
        var containerTag = ResolveActiveEditContainerTag();
        _activeEditContainerTag = containerTag;

        if (containerTag == null)
        {
            SourcesEditPresentationsList.ItemsSource = null;
            SourcesEditPresentationsList.Tag = null;
            SourcesEditPresentationsList.Visibility = Visibility.Collapsed;
            SourcesEditPresentationsEmptyLabel.Text = "Select a library or playlist";
            SourcesEditPresentationsEmptyLabel.Visibility = Visibility.Visible;
            return;
        }

        var rows = GetPresentationRowsForContainer(containerTag);
        SourcesEditPresentationsList.ItemsSource = rows;
        SourcesEditPresentationsList.Tag = containerTag;

        if (rows == null || rows.Count == 0)
        {
            SourcesEditPresentationsList.Visibility = Visibility.Collapsed;
            SourcesEditPresentationsEmptyLabel.Text = "No presentations yet";
            SourcesEditPresentationsEmptyLabel.Visibility = Visibility.Visible;
            return;
        }

        SourcesEditPresentationsList.Visibility = Visibility.Visible;
        SourcesEditPresentationsEmptyLabel.Visibility = Visibility.Collapsed;
    }

    private ShowSourceNavigationTag? ResolveActiveEditContainerTag()
    {
        if (SourcesEditSourcesList.SelectedItems.Count > 0
            && SourcesEditSourcesList.SelectedItems[^1] is ShowEditSourceContainerRow row)
        {
            return ResolveEditListItemTag(row.SourceItem);
        }

        return _activeEditContainerTag;
    }

    private ObservableCollection<ShowPresentationTreeItem>? GetPresentationRowsForContainer(
        ShowSourceNavigationTag containerTag)
    {
        if (containerTag.Kind == ShowSourceNavigationKind.Library)
        {
            var library = ViewModel.LibraryTreeItems.FirstOrDefault(item =>
                string.Equals(item.Library.Id, containerTag.LibraryId, StringComparison.OrdinalIgnoreCase));
            return library?.PresentationRows;
        }

        if (containerTag.Kind == ShowSourceNavigationKind.Playlist)
        {
            var playlist = ViewModel.PlaylistTreeItems.FirstOrDefault(item =>
                string.Equals(item.Playlist.Id, containerTag.PlaylistId, StringComparison.OrdinalIgnoreCase));
            return playlist?.PresentationRows;
        }

        return null;
    }

    private void EditSourcesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEditListSelectionChanged)
            return;

        _suppressEditListSelectionChanged = true;
        try
        {
            if (SourcesEditSourcesList.SelectedItems.Count == 0)
            {
                SourcesEditPresentationsList.SelectedItems.Clear();
                _activeEditSelectionKind = SourcesEditSelectionKind.None;
                RefreshEditPresentationsList();
                SyncTagsFromEditListSelection();
                return;
            }

            EnforceEditSourceContainerSelectionKind();

            SourcesEditPresentationsList.SelectedItems.Clear();
            _activeEditSelectionKind = SourcesEditSelectionKind.Container;
            RefreshEditPresentationsList();
            SyncTagsFromEditListSelection();
        }
        finally
        {
            _suppressEditListSelectionChanged = false;
        }
    }

    private void EnforceEditSourceContainerSelectionKind()
    {
        if (SourcesEditSourcesList.SelectedItems.Count == 0)
            return;

        if (SourcesEditSourcesList.SelectedItems[^1] is not ShowEditSourceContainerRow primaryRow)
            return;

        var isLibrary = primaryRow.IsLibrary;
        for (var index = SourcesEditSourcesList.SelectedItems.Count - 1; index >= 0; index--)
        {
            if (SourcesEditSourcesList.SelectedItems[index] is not ShowEditSourceContainerRow row
                || row.IsLibrary == isLibrary)
            {
                continue;
            }

            SourcesEditSourcesList.SelectedItems.RemoveAt(index);
        }
    }

    private void EditPresentationsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEditListSelectionChanged)
            return;

        _suppressEditListSelectionChanged = true;
        try
        {
            if (SourcesEditPresentationsList.SelectedItems.Count == 0)
            {
                _activeEditSelectionKind = SourcesEditSourcesList.SelectedItems.Count > 0
                    ? SourcesEditSelectionKind.Container
                    : SourcesEditSelectionKind.None;

                SyncTagsFromEditListSelection();
                return;
            }

            _activeEditSelectionKind = SourcesEditSelectionKind.Presentation;
            SyncTagsFromEditListSelection();
        }
        finally
        {
            _suppressEditListSelectionChanged = false;
        }
    }

    private void AttachEditListContainerContentChanging(ListView listView, bool isPresentation)
    {
        listView.ContainerContentChanging += (sender, args) =>
            EditList_ContainerContentChanging(sender, args, isPresentation);
    }

    private void EditList_ContainerContentChanging(
        ListViewBase sender,
        ContainerContentChangingEventArgs args,
        bool isPresentation)
    {
        if (args.InRecycleQueue)
        {
            if (args.ItemContainer is ListViewItem recycled)
            {
                recycled.ClearValue(EditListItemCommandsAttachedProperty);
                recycled.KeyboardAccelerators.Clear();
                recycled.ContextFlyout = null;
                recycled.DoubleTapped -= EditSourceListItem_DoubleTapped;
                recycled.DoubleTapped -= EditPresentationListItem_DoubleTapped;
            }

            return;
        }

        void BindItem()
        {
            if (args.ItemContainer is not ListViewItem container || container.Content == null)
                return;

            var tag = ResolveEditListItemTag(container.Content);
            if (tag == null)
                return;

            AttachEditListViewItemCommands(container, tag, isPresentation);
        }

        if (args.Phase == 0)
            args.RegisterUpdateCallback((s, a) => EditList_ContainerContentChanging(s, a, isPresentation));

        if (args.Phase == 1)
            BindItem();
    }

    private static ShowSourceNavigationTag? ResolveEditListItemTag(object item) =>
        item switch
        {
            ShowEditSourceContainerRow row => ResolveEditListItemTag(row.SourceItem),
            ShowLibraryTreeItem library => ShowSourceNavigationTag.ForLibrary(library.Library.Id),
            ShowPlaylistTreeItem playlist => ShowSourceNavigationTag.ForPlaylist(playlist.Playlist.Id),
            ShowPresentationTreeItem presentation => ShowSourceNavigationTag.ForPresentation(
                presentation.Presentation.Path,
                presentation.LibraryId,
                presentation.PlaylistId,
                presentation.PlaylistIndex),
            _ => null,
        };

    private void AttachEditListViewItemCommands(
        ListViewItem container,
        ShowSourceNavigationTag tag,
        bool isPresentation)
    {
        if (container.GetValue(EditListItemCommandsAttachedProperty) is true)
            return;

        container.SetValue(EditListItemCommandsAttachedProperty, true);
        container.Tag = tag;

        if (isPresentation)
        {
            var flyout = CreatePresentationNavigationContextFlyout(tag);
            WireEditListViewItemContextMenu(container, flyout, tag, RefreshPresentationNavigationContextFlyout);
            container.DoubleTapped += EditPresentationListItem_DoubleTapped;

            container.KeyboardAccelerators.Add(CreatePresentationKeyboardAccelerator(
                VirtualKey.C,
                VirtualKeyModifiers.Control,
                tag,
                item =>
                {
                    CopyPresentation(item);
                    return Task.CompletedTask;
                }));
            container.KeyboardAccelerators.Add(CreatePresentationKeyboardAccelerator(
                VirtualKey.V,
                VirtualKeyModifiers.Control,
                tag,
                item => PastePresentationAsync(item)));
            container.KeyboardAccelerators.Add(CreatePresentationKeyboardAccelerator(
                VirtualKey.Delete,
                VirtualKeyModifiers.None,
                tag,
                item => RemovePresentationFromSourceAsync(item)));
            container.KeyboardAccelerators.Add(CreatePresentationKeyboardAccelerator(
                VirtualKey.D,
                VirtualKeyModifiers.Control,
                tag,
                item => DuplicatePresentationAsync(item)));
            container.KeyboardAccelerators.Add(CreatePresentationKeyboardAccelerator(
                VirtualKey.F2,
                VirtualKeyModifiers.None,
                tag,
                _ =>
                {
                    BeginSourceInlineRename(tag);
                    return Task.CompletedTask;
                }));
            return;
        }

        var sourceFlyout = CreateSourceNavigationContextFlyout(tag);
        WireEditListViewItemContextMenu(container, sourceFlyout, tag);
        container.DoubleTapped += EditSourceListItem_DoubleTapped;

        container.KeyboardAccelerators.Add(CreateSourceKeyboardAccelerator(
            VirtualKey.F2,
            VirtualKeyModifiers.None,
            tag,
            () => BeginSourceInlineRename(tag)));
        container.KeyboardAccelerators.Add(CreateSourceKeyboardAccelerator(
            VirtualKey.Delete,
            VirtualKeyModifiers.None,
            tag,
            () => _ = DeleteSourceAsync(tag)));

        if (tag.Kind == ShowSourceNavigationKind.Playlist)
        {
            container.KeyboardAccelerators.Add(CreateSourceKeyboardAccelerator(
                VirtualKey.D,
                VirtualKeyModifiers.Control,
                tag,
                () => _ = DuplicatePlaylistSourceAsync(tag)));
        }
    }

    private static readonly DependencyProperty EditListItemCommandsAttachedProperty =
        DependencyProperty.RegisterAttached(
            "EditListItemCommandsAttached",
            typeof(bool),
            typeof(ShowSidebarView),
            new PropertyMetadata(false));

    private void WireEditListViewItemContextMenu(
        ListViewItem listItem,
        MenuFlyout flyout,
        ShowSourceNavigationTag tag,
        Action<MenuFlyout, ShowSourceNavigationTag>? refreshFlyout = null)
    {
        flyout.Opening += (_, _) =>
        {
            _sourceNavigationContextMenuDepth++;
            if (!ShouldPreserveEditListSelectionMultiSelect(tag))
                SelectEditListItem(tag);

            refreshFlyout?.Invoke(flyout, tag);
        };

        flyout.Closed += (_, _) =>
        {
            _sourceNavigationContextMenuDepth = Math.Max(0, _sourceNavigationContextMenuDepth - 1);
            if (_sourceNavigationContextMenuDepth == 0 && _sourcesNavigationRefreshDeferred)
            {
                _sourcesNavigationRefreshDeferred = false;
                ScheduleSourcesNavigationRefresh();
            }
        };

        listItem.ContextFlyout = flyout;
    }

    private void ClearEditListSelections()
    {
        SourcesEditSourcesList.SelectedItems.Clear();
        SourcesEditPresentationsList.SelectedItems.Clear();
    }

    private void SelectEditListItem(ShowSourceNavigationTag tag)
    {
        _suppressEditListSelectionChanged = true;
        try
        {
            if (tag.Kind == ShowSourceNavigationKind.Presentation)
            {
                EnsureEditContainerSelectedForPresentation(tag);
                SelectPresentationInEditList(tag);
                _activeEditSelectionKind = SourcesEditSelectionKind.Presentation;
            }
            else
            {
                SourcesEditPresentationsList.SelectedItems.Clear();
                SelectContainerInEditList(tag);
                _activeEditSelectionKind = SourcesEditSelectionKind.Container;
                RefreshEditPresentationsList();
            }

            SetSourceNavigationTagSelection(new[] { tag }, tag);
        }
        finally
        {
            _suppressEditListSelectionChanged = false;
        }
    }

    private void EnsureEditContainerSelectedForPresentation(ShowSourceNavigationTag tag)
    {
        if (!string.IsNullOrWhiteSpace(tag.LibraryId))
        {
            SelectContainerInEditList(ShowSourceNavigationTag.ForLibrary(tag.LibraryId));
            RefreshEditPresentationsList();
            return;
        }

        if (!string.IsNullOrWhiteSpace(tag.PlaylistId))
        {
            SelectContainerInEditList(ShowSourceNavigationTag.ForPlaylist(tag.PlaylistId));
            RefreshEditPresentationsList();
        }
    }

    private bool ShouldPreserveEditListSelectionMultiSelect(ShowSourceNavigationTag tag) =>
        _activeEditSelectionKind == SourcesEditSelectionKind.Presentation
        && tag.Kind == ShowSourceNavigationKind.Presentation
        && _activeEditContainerTag != null
        && PresentationBelongsToContainer(tag, _activeEditContainerTag)
        && IsSourceNavigationTagSelected(tag)
        && SelectedSourceNavigationTagCount > 1;

    private static bool PresentationBelongsToContainer(
        ShowSourceNavigationTag presentationTag,
        ShowSourceNavigationTag containerTag)
    {
        if (containerTag.Kind == ShowSourceNavigationKind.Library)
        {
            return string.Equals(
                presentationTag.LibraryId,
                containerTag.LibraryId,
                StringComparison.OrdinalIgnoreCase);
        }

        if (containerTag.Kind == ShowSourceNavigationKind.Playlist)
        {
            return string.Equals(
                presentationTag.PlaylistId,
                containerTag.PlaylistId,
                StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private void EditSourceListItem_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not ShowSourceNavigationTag tag)
            return;

        ToggleSourceInlineRename(tag);
        e.Handled = true;
    }

    private void EditPresentationListItem_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not ShowSourceNavigationTag tag)
            return;

        ToggleSourceInlineRename(tag);
        e.Handled = true;
    }

    private void SyncTagsFromEditListSelection()
    {
        if (_activeEditSelectionKind == SourcesEditSelectionKind.None)
        {
            ClearSourceNavigationTagSelection();
            return;
        }

        var tags = new List<ShowSourceNavigationTag>();

        if (_activeEditSelectionKind == SourcesEditSelectionKind.Container)
        {
            foreach (var selected in SourcesEditSourcesList.SelectedItems)
            {
                if (ResolveEditListItemTag(selected) is { } tag)
                    tags.Add(tag);
            }
        }
        else
        {
            foreach (var selected in SourcesEditPresentationsList.SelectedItems.OfType<ShowPresentationTreeItem>())
            {
                tags.Add(ShowSourceNavigationTag.ForPresentation(
                    selected.Presentation.Path,
                    selected.LibraryId,
                    selected.PlaylistId,
                    selected.PlaylistIndex));
            }
        }

        if (tags.Count == 0)
        {
            _activeEditSelectionKind = SourcesEditSelectionKind.None;
            ClearSourceNavigationTagSelection();
            return;
        }

        SetSourceNavigationTagSelection(tags, tags[^1]);
    }

    private void SyncEditListSelectionFromTags()
    {
        if (!SourcesEditMode)
            return;

        _suppressEditListSelectionChanged = true;
        try
        {
            ClearEditListSelections();
            _activeEditSelectionKind = SourcesEditSelectionKind.None;
            _activeEditContainerTag = null;

            var tags = GetSelectedSourceNavigationTags();
            if (tags.Count == 0)
            {
                RefreshEditPresentationsList();
                return;
            }

            var primary = tags[^1];
            if (primary.Kind == ShowSourceNavigationKind.Presentation)
            {
                EnsureEditContainerSelectedForPresentation(primary);
                _activeEditSelectionKind = SourcesEditSelectionKind.Presentation;
                foreach (var tag in tags)
                {
                    if (tag.Kind != ShowSourceNavigationKind.Presentation)
                        continue;

                    SelectPresentationInEditList(tag);
                }
            }
            else
            {
                foreach (var tag in tags)
                {
                    if (tag.Kind != primary.Kind)
                        continue;

                    SelectContainerInEditList(tag);
                }

                _activeEditSelectionKind = SourcesEditSelectionKind.Container;
                RefreshEditPresentationsList();
            }
        }
        finally
        {
            _suppressEditListSelectionChanged = false;
        }
    }

    private void SelectContainerInEditList(ShowSourceNavigationTag tag)
    {
        foreach (var item in SourcesEditSourcesList.Items.OfType<ShowEditSourceContainerRow>())
        {
            if (ResolveEditListItemTag(item) is not { } itemTag
                || !SourceNavigationTagsEqual(itemTag, tag))
            {
                continue;
            }

            SourcesEditSourcesList.SelectedItems.Add(item);
            break;
        }
    }

    private void SelectPresentationInEditList(ShowSourceNavigationTag tag)
    {
        foreach (var row in SourcesEditPresentationsList.Items.OfType<ShowPresentationTreeItem>())
        {
            if (!ViewModel.PresentationPathsMatch(row.Presentation.Path, tag.PresentationPath))
                continue;

            if (!string.IsNullOrWhiteSpace(tag.LibraryId)
                && !string.Equals(row.LibraryId, tag.LibraryId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(tag.PlaylistId)
                && !string.Equals(row.PlaylistId, tag.PlaylistId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            SourcesEditPresentationsList.SelectedItems.Add(row);
        }
    }

    private async void SourcesEditList_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!SourcesEditMode)
            return;

        if (e.Key == VirtualKey.F2 && _selectedSourceNavigationTags.Count == 1)
        {
            e.Handled = true;
            BeginSourceInlineRename(_selectedSourceNavigationTags[0]);
            return;
        }

        if (e.Key != VirtualKey.Delete)
            return;

        var presentations = GetSelectedPresentationTreeItems();
        if (presentations.Count > 0)
        {
            e.Handled = true;
            await RemoveSelectedPresentationsFromSourceAsync(presentations);
            return;
        }

        if (_selectedSourceNavigationTags.Count == 0)
            return;

        e.Handled = true;
        await DeleteSourceAsync(_selectedSourceNavigationTags[0]);
    }

    private void CommitEditListSelectionToViewModel()
    {
        SyncTagsFromEditListSelection();
        if (_selectedSourceNavigationTags.Count == 0)
            return;

        var primary = PrimarySourceNavigationTag ?? _selectedSourceNavigationTags[^1];
        var singleSelection = ShowSourceNavigationSelection.Single(primary);
        ExecuteSourceNavigationSelection(singleSelection);
    }

    private async void PresentationEditList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (args.DropResult == DataPackageOperation.None || args.Items.Count == 0)
            return;

        if (args.Items[0] is not ShowPresentationTreeItem moved
            || sender is not ListView listView)
        {
            return;
        }

        var newIndex = listView.Items.IndexOf(moved);
        if (newIndex < 0)
            return;

        await ExecuteSidebarActionAsync(async () =>
        {
            if (!string.IsNullOrWhiteSpace(moved.LibraryId))
            {
                await _presentationActions.MovePresentationToLibraryAsync(
                    moved.LibraryId,
                    moved.LibraryId,
                    moved.Presentation.Path,
                    newIndex);
                await RefreshSidebarAfterMutationAsync(moved.LibraryId, null, moved.Presentation.Path);
                ViewModel.StatusMessage = "Reordered presentation.";
            }
            else if (!string.IsNullOrWhiteSpace(moved.PlaylistId))
            {
                await _presentationActions.MovePresentationToPlaylistAsync(
                    moved.PlaylistId,
                    moved.PlaylistId,
                    moved.Presentation.Path,
                    newIndex,
                    moved.PlaylistIndex);
                await RefreshSidebarAfterMutationAsync(null, moved.PlaylistId, moved.Presentation.Path);
                ViewModel.StatusMessage = "Reordered presentation.";
            }
        }, "Could not reorder presentation");
    }
}
