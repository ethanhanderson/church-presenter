using ChurchPresenter.Services.Show.Deck;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.ApplicationModel.DataTransfer;

namespace ChurchPresenter.Features.Editor.Navigator;

public sealed partial class EditorSlideGroupExpander
{
    private const string DropBeforeIndicatorName = "DropBeforeIndicator";
    private const string DropAfterIndicatorName = "DropAfterIndicator";

    private void SlideRow_DragStarting(UIElement sender, DragStartingEventArgs args)
    {
        FindNavigator()?.ClearActiveSlideDropIndicator();
        if (!TryResolveSlideRowHost(sender, out _, out WorkspaceSlideCardItem card))
        {
            args.Cancel = true;
            return;
        }

        if (string.IsNullOrWhiteSpace(card.Slide.Id))
        {
            args.Cancel = true;
            return;
        }

        FindNavigator()?.BeginSlideDrag(card.Slide.Id);
        args.Data.SetData(EditorSlideReorderDrag.Format, card.Slide.Id);
        args.AllowedOperations = DataPackageOperation.Move;

        if (TryResolveSlideRowHost(sender, out FrameworkElement row, out _))
            row.Opacity = 0.45;
    }

    private void SlideRow_DragOver(object sender, DragEventArgs e)
    {
        if (!TryReadDragSlideId(out string? sourceSlideId))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            FindNavigator()?.ClearActiveSlideDropIndicator();
            return;
        }

        if (!TryResolveSlideRowHost(sender, out FrameworkElement row, out WorkspaceSlideCardItem targetCard))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }

        if (string.Equals(sourceSlideId, targetCard.Slide.Id, StringComparison.OrdinalIgnoreCase))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            FindNavigator()?.ClearActiveSlideDropIndicator();
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Move;
        e.DragUIOverride.IsCaptionVisible = true;
        e.DragUIOverride.Caption = "Reorder slide";
        e.Handled = true;

        FindNavigator()?.SetActiveSlideDropIndicator(
            row,
            ResolveDropIndicator(row, e));
    }

    private void SlideRow_DragLeave(object sender, DragEventArgs e)
    {
        if (!TryResolveSlideRowHost(sender, out FrameworkElement row, out _))
            return;

        if (ReferenceEquals(FindNavigator()?.ActiveSlideDropTarget, row))
            FindNavigator()?.ClearActiveSlideDropIndicator();
    }

    private async void SlideRow_Drop(object sender, DragEventArgs e)
    {
        FindNavigator()?.ClearActiveSlideDropIndicator();
        if (ViewModel == null)
            return;

        if (!TryResolveSlideRowHost(sender, out FrameworkElement row, out WorkspaceSlideCardItem targetCard))
            return;

        string? sourceSlideId = FindNavigator()?.ActiveDragSlideId;
        if (string.IsNullOrWhiteSpace(sourceSlideId) && e.DataView.Contains(EditorSlideReorderDrag.Format))
            sourceSlideId = await e.DataView.GetDataAsync(EditorSlideReorderDrag.Format) as string;

        if (string.IsNullOrWhiteSpace(sourceSlideId))
            return;

        if (string.Equals(sourceSlideId, targetCard.Slide.Id, StringComparison.OrdinalIgnoreCase))
            return;

        var position = ResolveDropIndicator(row, e) == EditorSlideDropIndicator.Before
            ? SlidePastePosition.Before
            : SlidePastePosition.After;

        e.Handled = true;
        await ViewModel.ReorderSlideAsync(sourceSlideId, targetCard.Slide.Id, position, Group).ConfigureAwait(true);
        FindNavigator()?.SyncSelection();
    }

    private void SlideRow_DropCompleted(UIElement sender, DropCompletedEventArgs e)
    {
        if (TryResolveSlideRowHost(sender, out FrameworkElement row, out _))
            row.Opacity = 1;

        FindNavigator()?.EndSlideDrag();
        FindNavigator()?.ClearActiveSlideDropIndicator();
    }

    private void GroupExpander_DragOver(object sender, DragEventArgs e)
    {
        if (Group is null || Group.Slides.Count == 0)
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }

        if (TryResolveSlideRowHost(e.OriginalSource as DependencyObject, out _, out _))
            return;

        if (!TryReadDragSlideId(out string? sourceSlideId))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            FindNavigator()?.ClearActiveSlideDropIndicator();
            return;
        }

        WorkspaceSlideCardItem anchorCard = ResolveGroupDropAnchor(e);
        if (string.Equals(sourceSlideId, anchorCard.Slide.Id, StringComparison.OrdinalIgnoreCase))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            FindNavigator()?.ClearActiveSlideDropIndicator();
            return;
        }

        FrameworkElement? row = FindRowHostForSlide(anchorCard.Slide.Id);
        if (row is null)
            return;

        e.AcceptedOperation = DataPackageOperation.Move;
        e.DragUIOverride.IsCaptionVisible = true;
        e.DragUIOverride.Caption = "Reorder slide";
        e.Handled = true;

        FindNavigator()?.SetActiveSlideDropIndicator(
            row,
            ReferenceEquals(anchorCard, Group.Slides[0])
                ? EditorSlideDropIndicator.Before
                : EditorSlideDropIndicator.After);
    }

    private void GroupExpander_DragLeave(object sender, DragEventArgs e)
    {
        if (TryResolveSlideRowHost(e.OriginalSource as DependencyObject, out FrameworkElement row, out _)
            && ReferenceEquals(FindNavigator()?.ActiveSlideDropTarget, row))
        {
            FindNavigator()?.ClearActiveSlideDropIndicator();
        }
    }

    private async void GroupExpander_Drop(object sender, DragEventArgs e)
    {
        FindNavigator()?.ClearActiveSlideDropIndicator();
        if (ViewModel == null || Group is null || Group.Slides.Count == 0)
            return;

        if (TryResolveSlideRowHost(e.OriginalSource as DependencyObject, out _, out _))
            return;

        string? sourceSlideId = FindNavigator()?.ActiveDragSlideId;
        if (string.IsNullOrWhiteSpace(sourceSlideId) && e.DataView.Contains(EditorSlideReorderDrag.Format))
            sourceSlideId = await e.DataView.GetDataAsync(EditorSlideReorderDrag.Format) as string;

        if (string.IsNullOrWhiteSpace(sourceSlideId))
            return;

        WorkspaceSlideCardItem anchorCard = ResolveGroupDropAnchor(e);
        if (string.Equals(sourceSlideId, anchorCard.Slide.Id, StringComparison.OrdinalIgnoreCase))
            return;

        var position = ReferenceEquals(anchorCard, Group.Slides[0])
            ? SlidePastePosition.Before
            : SlidePastePosition.After;

        e.Handled = true;
        await ViewModel.ReorderSlideAsync(sourceSlideId, anchorCard.Slide.Id, position, Group).ConfigureAwait(true);
        FindNavigator()?.SyncSelection();
    }

    private WorkspaceSlideCardItem ResolveGroupDropAnchor(DragEventArgs e)
    {
        if (GroupExpander.ActualHeight <= 0)
            return Group!.Slides[0];

        var position = e.GetPosition(GroupExpander);
        return position.Y <= GroupExpander.ActualHeight * 0.5
            ? Group!.Slides[0]
            : Group!.Slides[^1];
    }

    private bool TryReadDragSlideId(out string? slideId)
    {
        slideId = FindNavigator()?.ActiveDragSlideId;
        return !string.IsNullOrWhiteSpace(slideId);
    }

    private FrameworkElement? FindRowHostForSlide(string slideId)
    {
        return FindRowHostInSubtree(GroupExpander, slideId);
    }

    private static FrameworkElement? FindRowHostInSubtree(DependencyObject root, string slideId)
    {
        if (root is FrameworkElement element
            && element.Tag is WorkspaceSlideCardItem item
            && string.Equals(item.Slide.Id, slideId, StringComparison.OrdinalIgnoreCase))
        {
            return element;
        }

        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < childCount; i++)
        {
            FrameworkElement? found = FindRowHostInSubtree(VisualTreeHelper.GetChild(root, i), slideId);
            if (found != null)
                return found;
        }

        return null;
    }

    private static bool TryResolveSlideRowHost(
        object? sender,
        out FrameworkElement row,
        out WorkspaceSlideCardItem card)
    {
        card = null!;
        row = null!;

        DependencyObject? current = sender as DependencyObject;
        while (current != null)
        {
            if (current is FrameworkElement element && element.Tag is WorkspaceSlideCardItem item)
            {
                row = element;
                card = item;
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private static EditorSlideDropIndicator ResolveDropIndicator(FrameworkElement targetElement, DragEventArgs e)
    {
        if (targetElement.ActualHeight <= 0)
            return EditorSlideDropIndicator.Before;

        var position = e.GetPosition(targetElement);
        return position.Y > targetElement.ActualHeight * 0.5
            ? EditorSlideDropIndicator.After
            : EditorSlideDropIndicator.Before;
    }

    internal static void ClearSlideDropIndicator(FrameworkElement target)
    {
        if (FindDropIndicator(target, DropBeforeIndicatorName) is { } before)
            before.Visibility = Visibility.Collapsed;

        if (FindDropIndicator(target, DropAfterIndicatorName) is { } after)
            after.Visibility = Visibility.Collapsed;
    }

    internal static void ShowSlideDropIndicator(FrameworkElement target, EditorSlideDropIndicator indicator)
    {
        ClearSlideDropIndicator(target);

        var indicatorName = indicator switch
        {
            EditorSlideDropIndicator.Before => DropBeforeIndicatorName,
            EditorSlideDropIndicator.After => DropAfterIndicatorName,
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
