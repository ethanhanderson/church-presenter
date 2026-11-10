using System.Diagnostics.CodeAnalysis;

using ChurchPresenter.Features.Show.MediaDrawer;
using ChurchPresenter.Services.Show.Deck;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;

namespace ChurchPresenter.Features.Show.Deck;

public sealed partial class ShowDeckContentPresenter
{
    private const string DropBeforeIndicatorName = "DropBeforeIndicator";
    private const string DropAfterIndicatorName = "DropAfterIndicator";

    private string? _activeDragSlideId;
    private string? _activeDragInstanceKey;
    private IReadOnlyList<string> _activeDragSlideIds = Array.Empty<string>();
    private readonly List<FrameworkElement> _activeDragDimHosts = new();
    private FrameworkElement? _activeSlideDropTarget;
    private bool _suppressNextSlideDeckClick;

    private async void SlideDeckRow_DragStarting(UIElement sender, DragStartingEventArgs args)
    {
        ClearActiveSlideDropIndicator();
        if (ViewModel is null || !ViewModel.CanReorderDeckSlides)
        {
            args.Cancel = true;
            return;
        }

        if (!TryResolveSlideDeckRowHost(sender, out FrameworkElement row, out ShowSlideDeckItem card))
        {
            args.Cancel = true;
            return;
        }

        if (string.IsNullOrWhiteSpace(card.Slide.Id))
        {
            args.Cancel = true;
            return;
        }

        _activeDragSlideId = card.Slide.Id;
        _activeDragInstanceKey = card.InstanceKey;
        string presentationPath = ResolveSlideDeckPresentationPath(card);
        _activeDragSlideIds = ViewModel.ResolveReorderSourceSlideIds(
            presentationPath,
            card.Slide.Id,
            card.InstanceKey);
        args.Data.SetData(ShowSlideReorderDrag.SlideIdFormat, card.Slide.Id);
        args.Data.SetData(ShowSlideReorderDrag.InstanceKeyFormat, card.InstanceKey);
        if (_activeDragSlideIds.Count > 1)
            args.Data.SetData(ShowSlideReorderDrag.SlideIdsFormat, string.Join(';', _activeDragSlideIds));
        args.AllowedOperations = DataPackageOperation.Move;

        ShowActiveDragDimOverlay(card);

        if (!card.IsSelected || _activeDragSlideIds.Count <= 1)
            _ = BeginSlideDragSelectionAsync(card);

        var deferral = args.GetDeferral();
        try
        {
            IReadOnlyList<ShowSlideDeckItem> dragItems = ViewModel.ResolveReorderDragDeckItems(
                presentationPath,
                card.Slide.Id,
                card.InstanceKey);
            SoftwareBitmap? bitmap = await TryCreateSlideDeckDragBitmapAsync(
                card,
                dragItems,
                _activeDragSlideIds.Count).ConfigureAwait(true);
            if (bitmap != null)
            {
                var anchor = args.GetPosition(sender);
                args.DragUI.SetContentFromSoftwareBitmap(bitmap, anchor);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not build slide deck drag preview.");
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void ShowActiveDragDimOverlay(ShowSlideDeckItem draggedCard)
    {
        ClearActiveDragDimOverlay();
        if (ViewModel is null)
            return;

        if (_activeDragSlideIds.Count <= 1)
        {
            FrameworkElement? row = FindRowHostForDeckItem(draggedCard);
            if (row != null)
                TryShowDragDimOverlay(FindSlideDeckCardChrome(row));

            return;
        }

        string presentationPath = ResolveSlideDeckPresentationPath(draggedCard);
        foreach (string slideId in _activeDragSlideIds)
        {
            FrameworkElement? row = FindRowHostInSubtree(this, slideId, instanceKey: null);
            if (row == null)
                continue;

            if (row.Tag is not ShowSlideDeckItem item
                || !string.Equals(ResolveSlideDeckPresentationPath(item), presentationPath, StringComparison.OrdinalIgnoreCase)
                || !item.IsSelected)
            {
                continue;
            }

            TryShowDragDimOverlay(FindSlideDeckCardChrome(row));
        }
    }

    private void TryShowDragDimOverlay(FrameworkElement? cardHost)
    {
        if (cardHost == null || _activeDragDimHosts.Contains(cardHost))
            return;

        if (FindNamedChild<Border>(cardHost, "SlideDeckDragDimOverlay") is { } overlay)
        {
            overlay.Visibility = Visibility.Visible;
            _activeDragDimHosts.Add(cardHost);
        }
    }

    private static T? FindNamedChild<T>(DependencyObject root, string name)
        where T : FrameworkElement
    {
        if (root is T element && string.Equals(element.Name, name, StringComparison.Ordinal))
            return element;

        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            T? found = FindNamedChild<T>(VisualTreeHelper.GetChild(root, index), name);
            if (found != null)
                return found;
        }

        return null;
    }

    private async Task BeginSlideDragSelectionAsync(ShowSlideDeckItem card)
    {
        if (ViewModel is null)
            return;

        string presentationPath = ResolveSlideDeckPresentationPath(card);
        await ViewModel.ActivateSlideSelectionAsync(
            presentationPath,
            card.Slide.Id,
            card.InstanceKey).ConfigureAwait(true);
    }

    private void SlideDeckRow_DragOver(object sender, DragEventArgs e)
    {
        if (TryHandleSlideReorderDragOver(sender, e))
            return;

        SlideDeckItem_DragOver(sender, e);
    }

    private async void SlideDeckRow_Drop(object sender, DragEventArgs e)
    {
        if (await TryHandleSlideReorderDropAsync(sender, e))
            return;

        SlideDeckItem_Drop(sender, e);
    }

    private void SlideDeckRow_DragLeave(object sender, DragEventArgs e)
    {
        if (!TryResolveSlideDeckRowHost(sender, out FrameworkElement row, out _))
            return;

        if (ReferenceEquals(_activeSlideDropTarget, row))
            ClearActiveSlideDropIndicator();
    }

    private void SlideDeckRow_DropCompleted(UIElement sender, DropCompletedEventArgs e)
    {
        ClearActiveDragDimOverlay();
        _activeDragSlideId = null;
        _activeDragInstanceKey = null;
        _activeDragSlideIds = Array.Empty<string>();
        _suppressNextSlideDeckClick = true;
        ClearActiveSlideDropIndicator();
    }

    private void DeckGroupHeader_DragOver(object sender, DragEventArgs e)
    {
        if (ViewModel is null || !ViewModel.CanReorderDeckSlides)
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }

        if (sender is not FrameworkElement { Tag: ShowPresentationDeckSection group } || group.SlideRows.Count == 0)
        {
            e.AcceptedOperation = DataPackageOperation.None;
            ClearActiveSlideDropIndicator();
            return;
        }

        if (!TryReadDragPayload(out string? sourceSlideId, out string? sourceInstanceKey, out _))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            ClearActiveSlideDropIndicator();
            return;
        }

        if (TryResolveSlideDeckRowHost(e.OriginalSource as DependencyObject, out _, out _))
            return;

        ShowSlideDeckItem anchorCard = ResolveGroupDropAnchor(sender as FrameworkElement, group, e);
        if (IsInvalidReorderDropTarget(sourceSlideId, sourceInstanceKey, anchorCard))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            ClearActiveSlideDropIndicator();
            return;
        }

        FrameworkElement? row = FindRowHostForDeckItem(anchorCard);
        if (row is null)
            return;

        e.AcceptedOperation = DataPackageOperation.Move;
        e.DragUIOverride.IsCaptionVisible = true;
        var headerIndicator = ReferenceEquals(anchorCard, group.SlideRows[0])
            ? ShowSlideDropIndicator.Before
            : ShowSlideDropIndicator.After;
        e.DragUIOverride.Caption = BuildReorderDragCaption(
            sourceSlideId,
            sourceInstanceKey,
            anchorCard,
            group,
            headerIndicator);
        e.Handled = true;

        SetActiveSlideDropIndicator(row, headerIndicator);
    }

    private void DeckGroupHeader_DragLeave(object sender, DragEventArgs e)
    {
        if (TryResolveSlideDeckRowHost(e.OriginalSource as DependencyObject, out FrameworkElement row, out _)
            && ReferenceEquals(_activeSlideDropTarget, row))
        {
            ClearActiveSlideDropIndicator();
        }
    }

    private async void DeckGroupHeader_Drop(object sender, DragEventArgs e)
    {
        ClearActiveSlideDropIndicator();
        if (ViewModel is null)
            return;

        if (sender is not FrameworkElement { Tag: ShowPresentationDeckSection group } || group.SlideRows.Count == 0)
            return;

        if (TryResolveSlideDeckRowHost(e.OriginalSource as DependencyObject, out _, out _))
            return;

        (string? sourceSlideId, string? sourceInstanceKey, _) = await ReadDragPayloadAsync(e).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(sourceSlideId))
            return;

        ShowSlideDeckItem anchorCard = ResolveGroupDropAnchor(sender as FrameworkElement, group, e);
        if (IsInvalidReorderDropTarget(sourceSlideId, sourceInstanceKey, anchorCard))
            return;

        var position = ReferenceEquals(anchorCard, group.SlideRows[0])
            ? SlidePastePosition.Before
            : SlidePastePosition.After;

        e.Handled = true;
        _suppressNextSlideDeckClick = true;
        string presentationPath = ResolveSlideDeckPresentationPath(anchorCard);
        await ViewModel.ReorderSlideAsync(
            presentationPath,
            sourceSlideId,
            sourceInstanceKey,
            anchorCard.Slide.Id,
            anchorCard.InstanceKey,
            position,
            group).ConfigureAwait(true);
        _activeDragSlideId = null;
        _activeDragInstanceKey = null;
        _activeDragSlideIds = Array.Empty<string>();
    }

    private bool TryHandleSlideReorderDragOver(object sender, DragEventArgs e)
    {
        if (ViewModel is null || !ViewModel.CanReorderDeckSlides)
            return false;

        if (!TryReadDragPayload(out string? sourceSlideId, out string? sourceInstanceKey, out _))
        {
            if (e.DataView.Contains(ShowSlideReorderDrag.SlideIdFormat))
            {
                e.AcceptedOperation = DataPackageOperation.None;
                ClearActiveSlideDropIndicator();
            }

            return false;
        }

        if (!TryResolveSlideDeckRowHost(sender, out FrameworkElement row, out ShowSlideDeckItem targetCard))
            return false;

        if (IsInvalidReorderDropTarget(sourceSlideId, sourceInstanceKey, targetCard))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            ClearActiveSlideDropIndicator();
            return true;
        }

        e.AcceptedOperation = DataPackageOperation.Move;
        var indicator = ResolveDropIndicator(row, e);
        e.DragUIOverride.IsCaptionVisible = true;
        e.DragUIOverride.Caption = BuildReorderDragCaption(
            sourceSlideId,
            sourceInstanceKey,
            targetCard,
            null,
            indicator);
        e.Handled = true;

        SetActiveSlideDropIndicator(row, indicator);
        return true;
    }

    private async Task<bool> TryHandleSlideReorderDropAsync(object sender, DragEventArgs e)
    {
        if (ViewModel is null || !ViewModel.CanReorderDeckSlides)
            return false;

        ClearActiveSlideDropIndicator();

        if (!TryResolveSlideDeckRowHost(sender, out _, out ShowSlideDeckItem targetCard))
            return false;

        (string? sourceSlideId, string? sourceInstanceKey, _) = await ReadDragPayloadAsync(e).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(sourceSlideId))
            return false;

        if (IsInvalidReorderDropTarget(sourceSlideId, sourceInstanceKey, targetCard))
            return true;

        if (!TryResolveSlideDeckRowHost(sender, out FrameworkElement row, out _))
            return false;

        var position = ResolveDropIndicator(row, e) == ShowSlideDropIndicator.Before
            ? SlidePastePosition.Before
            : SlidePastePosition.After;

        ShowPresentationDeckSection? targetGroup = ViewModel.FindDeckGroupContaining(
            targetCard.Slide.Id,
            targetCard.InstanceKey);
        string presentationPath = ResolveSlideDeckPresentationPath(targetCard);

        e.Handled = true;
        _suppressNextSlideDeckClick = true;
        await ViewModel.ReorderSlideAsync(
            presentationPath,
            sourceSlideId,
            sourceInstanceKey,
            targetCard.Slide.Id,
            targetCard.InstanceKey,
            position,
            targetGroup).ConfigureAwait(true);

        _activeDragSlideId = null;
        _activeDragInstanceKey = null;
        _activeDragSlideIds = Array.Empty<string>();
        return true;
    }

    private static ShowSlideDeckItem ResolveGroupDropAnchor(
        FrameworkElement? host,
        ShowPresentationDeckSection group,
        DragEventArgs e)
    {
        if (host is { ActualWidth: > 0 })
        {
            var position = e.GetPosition(host);
            return position.X <= host.ActualWidth * 0.5
                ? group.SlideRows[0]
                : group.SlideRows[^1];
        }

        return group.SlideRows[0];
    }

    private bool TryReadDragPayload(
        [NotNullWhen(true)] out string? slideId,
        out string? instanceKey,
        out IReadOnlyList<string> slideIds)
    {
        slideId = _activeDragSlideId;
        instanceKey = _activeDragInstanceKey;
        slideIds = _activeDragSlideIds;
        return !string.IsNullOrWhiteSpace(slideId);
    }

    private async Task<(string? SlideId, string? InstanceKey, IReadOnlyList<string> SlideIds)> ReadDragPayloadAsync(DragEventArgs e)
    {
        string? slideId = _activeDragSlideId;
        string? instanceKey = _activeDragInstanceKey;
        IReadOnlyList<string> slideIds = _activeDragSlideIds;

        if (string.IsNullOrWhiteSpace(slideId) && e.DataView.Contains(ShowSlideReorderDrag.SlideIdFormat))
            slideId = await e.DataView.GetDataAsync(ShowSlideReorderDrag.SlideIdFormat) as string;

        if (string.IsNullOrWhiteSpace(instanceKey) && e.DataView.Contains(ShowSlideReorderDrag.InstanceKeyFormat))
            instanceKey = await e.DataView.GetDataAsync(ShowSlideReorderDrag.InstanceKeyFormat) as string;

        if (slideIds.Count <= 1 && e.DataView.Contains(ShowSlideReorderDrag.SlideIdsFormat))
        {
            string? packed = await e.DataView.GetDataAsync(ShowSlideReorderDrag.SlideIdsFormat) as string;
            if (!string.IsNullOrWhiteSpace(packed))
                slideIds = packed.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        return (slideId, instanceKey, slideIds);
    }

    private bool IsInvalidReorderDropTarget(string sourceSlideId, string? sourceInstanceKey, ShowSlideDeckItem targetCard)
    {
        if (_activeDragSlideIds.Count > 1)
        {
            if (_activeDragSlideIds.Contains(targetCard.Slide.Id, StringComparer.OrdinalIgnoreCase)
                && targetCard.IsSelected)
            {
                return true;
            }

            return false;
        }

        return IsSameDragTarget(sourceSlideId, sourceInstanceKey, targetCard);
    }

    private static bool IsSameDragTarget(string sourceSlideId, string? sourceInstanceKey, ShowSlideDeckItem targetCard)
    {
        if (!string.IsNullOrWhiteSpace(sourceInstanceKey)
            && string.Equals(sourceInstanceKey, targetCard.InstanceKey, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.IsNullOrWhiteSpace(sourceInstanceKey)
            && string.Equals(sourceSlideId, targetCard.Slide.Id, StringComparison.OrdinalIgnoreCase);
    }

    private FrameworkElement? FindRowHostForDeckItem(ShowSlideDeckItem card) =>
        FindRowHostInSubtree(this, card.Slide.Id, card.InstanceKey);

    private static FrameworkElement? FindRowHostInSubtree(
        DependencyObject root,
        string slideId,
        string? instanceKey)
    {
        if (root is FrameworkElement element
            && element.Tag is ShowSlideDeckItem item
            && string.Equals(item.Slide.Id, slideId, StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrWhiteSpace(instanceKey)
                || string.Equals(item.InstanceKey, instanceKey, StringComparison.OrdinalIgnoreCase)))
        {
            return TryGetSlideDeckIndicatorHost(element);
        }

        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < childCount; i++)
        {
            FrameworkElement? found = FindRowHostInSubtree(VisualTreeHelper.GetChild(root, i), slideId, instanceKey);
            if (found != null)
                return found;
        }

        return null;
    }

    private static bool TryResolveSlideDeckRowHost(
        object? sender,
        out FrameworkElement row,
        out ShowSlideDeckItem card)
    {
        card = null!;
        row = null!;

        ShowSlideDeckItem? foundCard = null;
        FrameworkElement? indicatorHost = null;
        FrameworkElement? taggedHost = null;

        DependencyObject? current = sender as DependencyObject;
        while (current != null)
        {
            if (current is FrameworkElement element && element.Tag is ShowSlideDeckItem item)
            {
                foundCard = item;
                taggedHost ??= element;
                if (FindDropIndicator(element, DropBeforeIndicatorName) != null)
                    indicatorHost = element;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        if (foundCard == null || taggedHost == null)
            return false;

        row = indicatorHost ?? taggedHost;
        card = foundCard;
        return true;
    }

    private static FrameworkElement TryGetSlideDeckIndicatorHost(FrameworkElement element) =>
        FindDropIndicator(element, DropBeforeIndicatorName) != null
            ? element
            : VisualTreeHelper.GetParent(element) is FrameworkElement parent
                && parent.Tag is ShowSlideDeckItem
                && FindDropIndicator(parent, DropBeforeIndicatorName) != null
                ? parent
                : element;

    private static ShowSlideDropIndicator ResolveDropIndicator(FrameworkElement targetElement, DragEventArgs e)
    {
        if (targetElement.ActualWidth <= 0)
            return ShowSlideDropIndicator.Before;

        var position = e.GetPosition(targetElement);
        return position.X > targetElement.ActualWidth * 0.5
            ? ShowSlideDropIndicator.After
            : ShowSlideDropIndicator.Before;
    }

    private string BuildReorderDragCaption(
        string? sourceSlideId,
        string? sourceInstanceKey,
        ShowSlideDeckItem targetCard,
        ShowPresentationDeckSection? explicitTargetGroup,
        ShowSlideDropIndicator indicator)
    {
        if (ViewModel is null)
            return "Reorder slide";

        int dragCount = _activeDragSlideIds.Count > 1 ? _activeDragSlideIds.Count : 1;
        string dragLabel = dragCount == 1 ? "slide" : $"{dragCount} slides";

        ShowPresentationDeckSection? targetGroup = explicitTargetGroup
            ?? ViewModel.FindDeckGroupContaining(targetCard.Slide.Id, targetCard.InstanceKey);

        string targetLabel = ResolveTargetGroupLabel(targetGroup, targetCard, indicator);
        if (string.IsNullOrWhiteSpace(targetLabel))
            return "Reorder slide";

        if (!ViewModel.GroupBySection)
            return $"Reorder {dragLabel} near slide {targetCard.Ordinal}";

        ShowPresentationDeckSection? sourceGroup = string.IsNullOrWhiteSpace(sourceSlideId)
            ? null
            : ViewModel.FindDeckGroupContaining(sourceSlideId, sourceInstanceKey);

        bool crossGroup = sourceGroup != null
            && targetGroup != null
            && !ReferenceEquals(sourceGroup, targetGroup);

        return crossGroup
            ? $"Move {dragLabel} to {targetLabel}"
            : $"Reorder {dragLabel} in {targetLabel}";
    }

    private static string ResolveTargetGroupLabel(
        ShowPresentationDeckSection? targetGroup,
        ShowSlideDeckItem targetCard,
        ShowSlideDropIndicator indicator)
    {
        if (targetGroup != null && !string.IsNullOrWhiteSpace(targetGroup.Title))
            return targetGroup.Title.Trim();

        if (!string.IsNullOrWhiteSpace(targetCard.FooterLabel))
            return targetCard.FooterLabel.Trim();

        if (!string.IsNullOrWhiteSpace(targetCard.Slide.SectionLabel))
            return targetCard.Slide.SectionLabel.Trim();

        if (!string.IsNullOrWhiteSpace(targetCard.Slide.Section))
            return targetCard.Slide.Section.Trim();

        return indicator == ShowSlideDropIndicator.Before
            ? $"before slide {targetCard.Ordinal}"
            : $"after slide {targetCard.Ordinal}";
    }

    private void SetActiveSlideDropIndicator(FrameworkElement target, ShowSlideDropIndicator indicator)
    {
        if (indicator == ShowSlideDropIndicator.None)
        {
            ClearActiveSlideDropIndicator();
            return;
        }

        if (!ReferenceEquals(_activeSlideDropTarget, target))
            ClearActiveSlideDropIndicator();

        ShowSlideDropIndicatorBar(target, indicator);
        _activeSlideDropTarget = target;
    }

    private void ClearActiveSlideDropIndicator()
    {
        if (_activeSlideDropTarget != null)
            ClearSlideDropIndicator(_activeSlideDropTarget);

        _activeSlideDropTarget = null;
    }

    private void ClearActiveDragDimOverlay()
    {
        foreach (FrameworkElement host in _activeDragDimHosts)
        {
            if (FindNamedChild<Border>(host, "SlideDeckDragDimOverlay") is { } overlay)
                overlay.Visibility = Visibility.Collapsed;
        }

        _activeDragDimHosts.Clear();
    }

    private static FrameworkElement? FindSlideDeckCardChrome(FrameworkElement rowHost)
    {
        if (string.Equals(rowHost.Name, "SlideDeckCardHost", StringComparison.Ordinal))
            return rowHost;

        int childCount = VisualTreeHelper.GetChildrenCount(rowHost);
        for (int i = 0; i < childCount; i++)
        {
            if (VisualTreeHelper.GetChild(rowHost, i) is FrameworkElement child
                && string.Equals(child.Name, "SlideDeckCardHost", StringComparison.Ordinal))
            {
                return child;
            }
        }

        return rowHost;
    }

    internal bool ConsumeSuppressedSlideDeckClick() =>
        ConsumeFlag(ref _suppressNextSlideDeckClick);

    private static bool ConsumeFlag(ref bool flag)
    {
        if (!flag)
            return false;

        flag = false;
        return true;
    }

    internal static void ClearSlideDropIndicator(FrameworkElement target)
    {
        if (FindDropIndicator(target, DropBeforeIndicatorName) is { } before)
            before.Visibility = Visibility.Collapsed;

        if (FindDropIndicator(target, DropAfterIndicatorName) is { } after)
            after.Visibility = Visibility.Collapsed;
    }

    internal static void ShowSlideDropIndicatorBar(FrameworkElement target, ShowSlideDropIndicator indicator)
    {
        ClearSlideDropIndicator(target);

        string? indicatorName = indicator switch
        {
            ShowSlideDropIndicator.Before => DropBeforeIndicatorName,
            ShowSlideDropIndicator.After => DropAfterIndicatorName,
            _ => null,
        };

        if (indicatorName != null && FindDropIndicator(target, indicatorName) is { } border)
            border.Visibility = Visibility.Visible;
    }

    private static Border? FindDropIndicator(FrameworkElement target, string name)
    {
        int childCount = VisualTreeHelper.GetChildrenCount(target);
        for (int i = 0; i < childCount; i++)
        {
            if (VisualTreeHelper.GetChild(target, i) is Border border
                && string.Equals(border.Name, name, StringComparison.Ordinal))
            {
                return border;
            }
        }

        return null;
    }
}

