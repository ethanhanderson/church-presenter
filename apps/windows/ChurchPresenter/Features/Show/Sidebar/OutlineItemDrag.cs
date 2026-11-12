using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Features.Show.Sidebar;

/// <summary>
/// Attached behavior that makes a whole outline <c>NavigationViewItem</c> (icon and text) a drag source (LIB-060).
/// The menu items are created by the NavigationView from a data template, so the template cannot name a handler.
/// The behavior does not set <c>CanDrag</c>: a draggable element handles the pointer press, so the item would never see
/// the click and could not select. Instead it watches the press and the first move with <c>handledEventsToo</c> and starts
/// the drag with <c>StartDragAsync</c> once the pointer has moved past a small threshold. A press without movement stays
/// a click. The behavior finds the owning <see cref="ShowSidebarView"/> in the visual tree when a drag starts, so it keeps
/// no static state.
/// </summary>
public static class OutlineItemDrag
{
    /// <summary>Distance in DIP the pointer must move with the button down before a click becomes a drag.</summary>
    private const double DragThreshold = 6;

    public static readonly DependencyProperty IsSourceProperty = DependencyProperty.RegisterAttached(
        "IsSource", typeof(bool), typeof(OutlineItemDrag), new PropertyMetadata(false, OnIsSourceChanged));

    // The press point of the gesture in progress. Null when no press is waiting to become a drag.
    private static readonly DependencyProperty PressPointProperty = DependencyProperty.RegisterAttached(
        "PressPoint", typeof(object), typeof(OutlineItemDrag), new PropertyMetadata(null));

    public static bool GetIsSource(DependencyObject element) => (bool)element.GetValue(IsSourceProperty);

    public static void SetIsSource(DependencyObject element, bool value) => element.SetValue(IsSourceProperty, value);

    private static void OnIsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
            return;

        element.RemoveHandler(UIElement.PointerPressedEvent, new PointerEventHandler(Element_PointerPressed));
        element.RemoveHandler(UIElement.PointerMovedEvent, new PointerEventHandler(Element_PointerMoved));
        element.RemoveHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(Element_PointerEnded));
        element.RemoveHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(Element_PointerEnded));
        element.RemoveHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(Element_PointerEnded));
        element.DragStarting -= Element_DragStarting;
        element.DropCompleted -= Element_DropCompleted;
        if (!(bool)e.NewValue)
            return;

        element.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(Element_PointerPressed), true);
        element.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(Element_PointerMoved), true);
        element.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(Element_PointerEnded), true);
        element.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(Element_PointerEnded), true);
        element.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(Element_PointerEnded), true);
        element.DragStarting += Element_DragStarting;
        element.DropCompleted += Element_DropCompleted;
    }

    private static void Element_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var element = (UIElement)sender;
        var point = e.GetCurrentPoint(null);
        // A press inside the rename box selects text; it never starts an item drag. A folder item holds its children, so a press
        // on a child bubbles to the folder item too. Only the item that owns the pressed element may start the drag.
        var source = e.OriginalSource as DependencyObject;
        var wanted = point.Properties.IsLeftButtonPressed && !IsInsideRenameBox(source) && ReferenceEquals(ItemOf(source), element);
        element.SetValue(PressPointProperty, wanted ? (object)point.Position : null);
    }

    private static void Element_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var element = (UIElement)sender;
        if (element.GetValue(PressPointProperty) is not Windows.Foundation.Point origin)
            return;

        var point = e.GetCurrentPoint(null);
        if (!point.Properties.IsLeftButtonPressed)
        {
            element.SetValue(PressPointProperty, null);
            return;
        }

        if (Math.Abs(point.Position.X - origin.X) < DragThreshold && Math.Abs(point.Position.Y - origin.Y) < DragThreshold)
            return;

        element.SetValue(PressPointProperty, null);
        _ = StartDragAsync(element, point);
    }

    private static void Element_PointerEnded(object sender, PointerRoutedEventArgs e) =>
        ((UIElement)sender).SetValue(PressPointProperty, null);

    private static async Task StartDragAsync(UIElement element, PointerPoint point)
    {
        try
        {
            await element.StartDragAsync(point);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // The pointer was released before the drag could start. The press was a click, so there is nothing to undo.
        }
    }

    private static void Element_DragStarting(UIElement sender, DragStartingEventArgs args)
    {
        if (OwnerOf(sender) is { } view && ItemOf(sender) is { } item && ShowSidebarView.NodeOf(item) is { } node)
            view.OnNodeDragStarting(node, args);
        else
            args.Cancel = true;
    }

    private static void Element_DropCompleted(UIElement sender, DropCompletedEventArgs args) => OwnerOf(sender)?.OnNodeDragCompleted();

    private static bool IsInsideRenameBox(DependencyObject? source)
    {
        for (var node = source; node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is SidebarRenameBox)
                return true;
        }

        return false;
    }

    // The drag source is the item itself, so the item is the element or its nearest NavigationViewItem ancestor.
    private static NavigationViewItem? ItemOf(DependencyObject? element)
    {
        for (var node = element; node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is NavigationViewItem item)
                return item;
        }

        return null;
    }

    private static ShowSidebarView? OwnerOf(DependencyObject element)
    {
        for (var node = element; node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ShowSidebarView view)
                return view;
        }

        return null;
    }
}
