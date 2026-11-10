using System;
using System.Collections.Generic;
using System.Linq;

using ChurchPresenter.Features.Show.Sources;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.System;

namespace ChurchPresenter.Features.Show.Sidebar;

public sealed partial class ShowSidebarView
{
    private readonly List<ShowSourceNavigationTag> _selectedSourceNavigationTags = new();
    private ShowSourceNavigationTag? _sourceSelectionAnchor;

    private ShowSourceNavigationTag? PrimarySourceNavigationTag =>
        _selectedSourceNavigationTags.Count > 0 ? _selectedSourceNavigationTags[^1] : null;

    private bool IsSourceNavigationTagSelected(ShowSourceNavigationTag tag) =>
        _selectedSourceNavigationTags.Any(selected => SourceNavigationTagsEqual(selected, tag));

    private int SelectedSourceNavigationTagCount => _selectedSourceNavigationTags.Count;

    private void ClearSourceNavigationTagSelection()
    {
        _selectedSourceNavigationTags.Clear();
        _sourceSelectionAnchor = null;
    }

    private void SetSourceNavigationTagSelection(IReadOnlyList<ShowSourceNavigationTag> tags, ShowSourceNavigationTag? anchor = null)
    {
        _selectedSourceNavigationTags.Clear();
        _selectedSourceNavigationTags.AddRange(tags);
        _sourceSelectionAnchor = anchor ?? tags.LastOrDefault();
    }

    private void ApplySourceNavigationPointerSelection(
        ShowSourceNavigationTag tag,
        NavigationViewItem navItem,
        bool activateContent)
    {
        var modifiers = GetCurrentKeyModifiers();
        ApplySourceNavigationModifierSelection(tag, navItem, modifiers, activateContent);
    }

    private void ApplySourceNavigationModifierSelection(
        ShowSourceNavigationTag tag,
        NavigationViewItem navItem,
        VirtualKeyModifiers modifiers,
        bool activateContent)
    {
        if (!SourcesEditMode)
        {
            SetSourceNavigationTagSelection(new[] { tag }, tag);
            SyncSourceNavigationVisualSelection(navItem);
            if (activateContent)
                CommitCurrentSourceNavigationSelection();
            else
                CancelPendingSourceNavigationViewModelInvoke();
            return;
        }

        if (_selectedSourceNavigationTags.Count > 0
            && _selectedSourceNavigationTags[0].Kind != tag.Kind)
        {
            ClearSourceNavigationTagSelection();
        }

        if (modifiers.HasFlag(VirtualKeyModifiers.Shift) && _sourceSelectionAnchor != null)
        {
            var range = BuildSourceNavigationSelectionRange(_sourceSelectionAnchor, tag);
            SetSourceNavigationTagSelection(range, _sourceSelectionAnchor);
        }
        else if (modifiers.HasFlag(VirtualKeyModifiers.Control))
        {
            var existingIndex = _selectedSourceNavigationTags.FindIndex(selected => SourceNavigationTagsEqual(selected, tag));
            if (existingIndex >= 0)
            {
                _selectedSourceNavigationTags.RemoveAt(existingIndex);
                if (_selectedSourceNavigationTags.Count == 0)
                    _selectedSourceNavigationTags.Add(tag);
            }
            else
            {
                _selectedSourceNavigationTags.Add(tag);
            }

            _sourceSelectionAnchor = tag;
        }
        else
        {
            SetSourceNavigationTagSelection(new[] { tag }, tag);
        }

        SyncSourceNavigationVisualSelection(navItem);
        if (activateContent)
            CommitCurrentSourceNavigationSelection();
        else
            CancelPendingSourceNavigationViewModelInvoke();
    }

    private IReadOnlyList<ShowSourceNavigationTag> BuildSourceNavigationSelectionRange(
        ShowSourceNavigationTag anchor,
        ShowSourceNavigationTag target)
    {
        if (anchor.Kind != target.Kind)
            return new[] { target };

        var ordered = GetOrderedSourceNavigationTags(anchor.Kind, anchor);
        var anchorIndex = FindSourceNavigationTagIndex(ordered, anchor);
        var targetIndex = FindSourceNavigationTagIndex(ordered, target);
        if (anchorIndex < 0 || targetIndex < 0)
            return new[] { target };

        var start = Math.Min(anchorIndex, targetIndex);
        var end = Math.Max(anchorIndex, targetIndex);
        return ordered.Skip(start).Take(end - start + 1).ToList();
    }

    private int FindSourceNavigationTagIndex(
        IReadOnlyList<ShowSourceNavigationTag> ordered,
        ShowSourceNavigationTag tag)
    {
        for (var index = 0; index < ordered.Count; index++)
        {
            if (SourceNavigationTagsEqual(ordered[index], tag))
                return index;
        }

        return -1;
    }

    private IReadOnlyList<ShowSourceNavigationTag> GetOrderedSourceNavigationTags(
        ShowSourceNavigationKind kind,
        ShowSourceNavigationTag scope)
    {
        var ordered = new List<ShowSourceNavigationTag>();
        switch (kind)
        {
            case ShowSourceNavigationKind.Library:
            case ShowSourceNavigationKind.Playlist:
                foreach (var item in MenuItems.OfType<NavigationViewItem>())
                {
                    if (item.Tag is ShowSourceNavigationTag tag && tag.Kind == kind)
                        ordered.Add(tag);
                }

                break;

            case ShowSourceNavigationKind.Presentation:
                NavigationViewItem? parent = null;
                if (!string.IsNullOrWhiteSpace(scope.LibraryId))
                {
                    parent = FindNavigationItem(
                        MenuItems,
                        tag => tag.Kind == ShowSourceNavigationKind.Library
                            && string.Equals(tag.LibraryId, scope.LibraryId, StringComparison.OrdinalIgnoreCase));
                }
                else if (!string.IsNullOrWhiteSpace(scope.PlaylistId))
                {
                    parent = FindNavigationItem(
                        MenuItems,
                        tag => tag.Kind == ShowSourceNavigationKind.Playlist
                            && string.Equals(tag.PlaylistId, scope.PlaylistId, StringComparison.OrdinalIgnoreCase));
                }

                if (parent != null)
                {
                    foreach (var child in parent.MenuItems.OfType<NavigationViewItem>())
                    {
                        if (child.Tag is ShowSourceNavigationTag childTag && childTag.Kind == kind)
                            ordered.Add(childTag);
                    }
                }

                break;
        }

        return ordered;
    }

    private void SyncSourceNavigationVisualSelection(NavigationViewItem? preferredFocusItem = null)
    {
        _suppressSourcesNavigationSelectionChanged = true;
        try
        {
            var isMultiSelect = _selectedSourceNavigationTags.Count > 1;
            ClearNavigationItemSelectionVisuals(MenuItems);

            NavigationViewItem? primaryItem = preferredFocusItem;
            foreach (var tag in _selectedSourceNavigationTags)
            {
                if (FindNavigationItem(MenuItems, candidate => SourceNavigationTagsEqual(candidate, tag)) is not { } item)
                    continue;

                if (!isMultiSelect)
                    item.IsSelected = true;

                primaryItem ??= item;
            }

            if (primaryItem == null && PrimarySourceNavigationTag != null)
            {
                primaryItem = FindNavigationItem(
                    MenuItems,
                    candidate => SourceNavigationTagsEqual(candidate, PrimarySourceNavigationTag));
            }

            SelectedItem = primaryItem;
            if (primaryItem != null)
            {
                ExpandAncestorsForTarget(MenuItems, primaryItem);
                if (!isMultiSelect)
                    primaryItem.IsSelected = true;

                primaryItem.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
            }

            ApplySourceNavigationRowSelectionChrome();
        }
        finally
        {
            _suppressSourcesNavigationSelectionChanged = false;
        }

        ScheduleDeferredSourceNavigationVisualSync();
    }

    private void ScheduleDeferredSourceNavigationVisualSync()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_selectedSourceNavigationTags.Count == 0)
                return;

            _suppressSourcesNavigationSelectionChanged = true;
            try
            {
                if (_selectedSourceNavigationTags.Count == 1
                    && FindNavigationItem(
                        MenuItems,
                        candidate => SourceNavigationTagsEqual(candidate, PrimarySourceNavigationTag!)) is { } singleItem)
                {
                    singleItem.IsSelected = true;
                }

                ApplySourceNavigationRowSelectionChrome();
            }
            finally
            {
                _suppressSourcesNavigationSelectionChanged = false;
            }
        });
    }

    private void ApplySourceNavigationRowSelectionChrome()
    {
        var isMultiSelect = _selectedSourceNavigationTags.Count > 1;
        ApplySourceNavigationRowSelectionChrome(MenuItems, isMultiSelect, PrimarySourceNavigationTag);
    }

    private void ApplySourceNavigationRowSelectionChrome(
        IList<object> items,
        bool isMultiSelect,
        ShowSourceNavigationTag? primary)
    {
        foreach (var navItem in items.OfType<NavigationViewItem>())
        {
            if (navItem.Tag is ShowSourceNavigationTag tag
                && GetSidebarNavigationRow(navItem) is { } row)
            {
                var isSelected = IsSourceNavigationTagSelected(tag);
                var isPrimary = primary != null && SourceNavigationTagsEqual(tag, primary);
                ApplySidebarRowSelectionChrome(row, isSelected, isPrimary, isMultiSelect);
            }

            ApplySourceNavigationRowSelectionChrome(navItem.MenuItems, isMultiSelect, primary);
        }
    }

    private static void ApplySidebarRowSelectionChrome(
        Border row,
        bool isSelected,
        bool isPrimary,
        bool isMultiSelect)
    {
        if (!isSelected || !isMultiSelect || isPrimary)
        {
            row.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            row.BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            return;
        }

        row.Background = GetSourceNavigationSelectionBackgroundBrush();
        row.BorderBrush = GetSourceNavigationSelectionBorderBrush();
    }

    private static Border? GetSidebarNavigationRow(NavigationViewItem navItem) =>
        navItem.Content as Border;

    private static Brush? TryGetThemeBrush(string key)
    {
        var resources = Application.Current?.Resources;
        return resources != null
            && resources.TryGetValue(key, out var resource)
            && resource is Brush brush
            ? brush
            : null;
    }

    private static Brush GetSourceNavigationSelectionBackgroundBrush() =>
        TryGetThemeBrush("NavigationViewItemBackgroundSelected")
        ?? TryGetThemeBrush("SubtleFillColorSecondaryBrush")
        ?? new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    private static Brush GetSourceNavigationSelectionBorderBrush() =>
        TryGetThemeBrush("AccentFillColorDefaultBrush")
        ?? TryGetThemeBrush("NavigationViewItemForegroundSelected")
        ?? GetSourceNavigationSelectionBackgroundBrush();

    private static void ClearNavigationItemSelectionVisuals(IList<object> items)
    {
        foreach (var item in items.OfType<NavigationViewItem>())
        {
            item.IsSelected = false;
            if (GetSidebarNavigationRow(item) is { } row)
            {
                row.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                row.BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            }

            ClearNavigationItemSelectionVisuals(item.MenuItems);
        }
    }

    private void CommitCurrentSourceNavigationSelection()
    {
        if (_selectedSourceNavigationTags.Count == 0)
            return;

        _suppressSourcesNavigationRefreshFromSelectionCommit = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_selectedSourceNavigationTags.Count == 0)
            {
                _suppressSourcesNavigationRefreshFromSelectionCommit = false;
                return;
            }

            var selection = new ShowSourceNavigationSelection
            {
                Tags = _selectedSourceNavigationTags.ToList(),
            };

            if (_activationCommitTag != null
                && _selectedSourceNavigationTags.Count == 1
                && SourceNavigationTagsEqual(_activationCommitTag, selection.Primary))
            {
                _suppressSourcesNavigationRefreshFromSelectionCommit = false;
                return;
            }

            _activationCommitTag = selection.Primary;
            DispatcherQueue.TryEnqueue(() => _activationCommitTag = null);

            if (selection.Primary.Kind != ShowSourceNavigationKind.Presentation
                && IsSourceNavigationViewModelCurrent(selection.Primary))
            {
                _suppressSourcesNavigationRefreshFromSelectionCommit = false;
                return;
            }

            try
            {
                ExecuteSourceNavigationSelection(selection, OnSourceNavigationContentCommitted);
            }
            catch
            {
                OnSourceNavigationContentCommitted();
                throw;
            }
        });
    }

    private void OnSourceNavigationContentCommitted()
    {
        _suppressSourcesNavigationRefreshFromSelectionCommit = false;
        ApplySourceNavigationRowSelectionChrome();
        ScheduleDeferredSourceNavigationVisualSync();
    }

    private IReadOnlyList<ShowSourceNavigationTag> GetSelectedSourceNavigationTags() =>
        _selectedSourceNavigationTags.ToList();

    private IReadOnlyList<ShowPresentationTreeItem> GetSelectedPresentationTreeItems()
    {
        var items = new List<ShowPresentationTreeItem>();
        foreach (var tag in _selectedSourceNavigationTags)
        {
            if (tag.Kind != ShowSourceNavigationKind.Presentation)
                continue;

            if (ResolvePresentationTreeItem(tag) is { } item)
                items.Add(item);
        }

        return items;
    }

    private bool ShouldPreserveSourceNavigationMultiSelect(ShowSourceNavigationTag tag) =>
        SourcesEditMode
        && IsSourceNavigationTagSelected(tag)
        && SelectedSourceNavigationTagCount > 1;

    private void WireSourceNavigationContextMenuOpening(
        ShowSourceNavigationTag tag,
        NavigationViewItem navItem,
        Action<MenuFlyout, ShowSourceNavigationTag>? refreshFlyout,
        MenuFlyout flyout)
    {
        _sourceNavigationContextMenuDepth++;
        if (!ShouldPreserveSourceNavigationMultiSelect(tag))
            SelectSourceNavigationItem(tag, navItem, activateContent: false);

        refreshFlyout?.Invoke(flyout, tag);
    }

    private static VirtualKeyModifiers GetCurrentKeyModifiers()
    {
        var modifiers = VirtualKeyModifiers.None;
        if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
            modifiers |= VirtualKeyModifiers.Control;
        if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
            modifiers |= VirtualKeyModifiers.Shift;
        if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
            modifiers |= VirtualKeyModifiers.Menu;
        return modifiers;
    }
}
