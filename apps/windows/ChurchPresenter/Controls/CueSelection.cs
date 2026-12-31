using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace ChurchPresenter.Controls;

/// <summary>
/// Selection for a list of cue items, kept apart from keyboard focus as on the slide cards.
/// Arrow keys and Tab select the item they reach; the selection overlay replaces the focus rectangle, so set
/// UseSystemFocusVisuals="False" on the item containers. A click cues and clears the selection; Ctrl+click selects. A right-click
/// selects the item its menu acts on. Enter cues the selected item (the list's own invoke). Delete and Escape
/// act on the selection.
/// Requires: each item container, or an element between it and the list, carries the item in Tag, DataContext or Content.
/// </summary>
public sealed class CueSelection
{
    readonly FrameworkElement _list;
    readonly Action<ISelectable>? _delete;

    public ISelectable? Current { get; private set; }

    public CueSelection(FrameworkElement list, Action<ISelectable>? delete = null)
    {
        _list = list;
        _delete = delete;
        list.GotFocus += OnGotFocus;
        list.AddHandler(UIElement.RightTappedEvent, new RightTappedEventHandler(OnRightTapped), true);
        list.KeyDown += OnKeyDown;
        // The items outlive the page. A mark left on one would stay for good, and a drag would take that item along.
        list.Unloaded += (_, _) => { if (!list.IsLoaded) Select(null); };
    }

    public void Select(ISelectable? item)
    {
        if (ReferenceEquals(Current, item)) return;
        if (Current is not null) Current.IsSelected = false;
        Current = item;
        if (item is not null) item.IsSelected = true;
    }

    /// <summary>Ctrl or Shift click, as on the slide cards: selects or unselects the item and never cues it.</summary>
    public void Toggle(ISelectable item) => Select(ReferenceEquals(Current, item) ? null : item);

    /// <summary>Ctrl or Shift is held: the click selects and does not cue.</summary>
    public static bool CtrlDown() => Ui.SelectModifier();

    /// <summary>A list rebuild makes new item objects: select the new one that stands for the old one.</summary>
    public void Reselect(Func<ISelectable, bool> same, IEnumerable<ISelectable> items)
    {
        var old = Current;
        Current = null;
        if (old is not null) Select(items.FirstOrDefault(same));
    }

    void OnGotFocus(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not UIElement u) return;
        var item = ItemOf(u);
        // Keyboard focus picks the item it lands on (ItemsView moves focus programmatically on an arrow key);
        // a click cues, and clears the selection as a slide click does. Ctrl+click selects instead: see Toggle.
        if (u.FocusState is FocusState.Keyboard or FocusState.Programmatic) { if (item is not null) Select(item); }
        else if (u.FocusState is FocusState.Pointer && !CtrlDown()) Select(null);
    }

    void OnRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemOf(d) is { } item) Select(item);
    }

    void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.OriginalSource is TextBox or PasswordBox or RichEditBox) return;
        if (e.Key == VirtualKey.Escape && Current is not null) { Select(null); e.Handled = true; }
        else if (Arrow(e.Key) is { } dir)
        {
            // An arrow the list left unhandled (ItemsView at times) moves to the nearest item that way, inside this list only.
            var options = new FindNextElementOptions { SearchRoot = _list };
            if (FocusManager.FindNextElement(dir, options) is UIElement next && ItemOf(next) is { } item)
            {
                if (next is Control c) c.Focus(FocusState.Keyboard);
                Select(item);
                e.Handled = true;
            }
        }
        else if (e.Key == VirtualKey.Delete && _delete is not null && Current is { } item)
        {
            // The item takes the focus with it, so the item beside it gets that. Else the arrows and the next Delete would go somewhere else.
            var options = new FindNextElementOptions { SearchRoot = _list };
            var beside = new[] { FocusNavigationDirection.Right, FocusNavigationDirection.Down, FocusNavigationDirection.Left, FocusNavigationDirection.Up }
                .Select(d => FocusManager.FindNextElement(d, options)).OfType<Control>().Select(ItemOf).FirstOrDefault(i => i is not null && !ReferenceEquals(i, item));
            Select(null);
            _delete(item);
            e.Handled = true;
            if (beside is null || !_list.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => Focus(beside))) return;
        }
    }

    /// <summary>Gives the focus to the control that shows this item, if there is one.</summary>
    void Focus(ISelectable item)
    {
        Control? Find(DependencyObject at)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
            {
                var child = VisualTreeHelper.GetChild(at, i);
                if (child is Control { IsTabStop: true } c && ReferenceEquals(ItemOf(c), item)) return c;
                if (Find(child) is { } found) return found;
            }
            return null;
        }
        if (_list.IsLoaded) Find(_list)?.Focus(FocusState.Keyboard);
    }

    static FocusNavigationDirection? Arrow(VirtualKey key) => key switch
    {
        VirtualKey.Left => FocusNavigationDirection.Left,
        VirtualKey.Right => FocusNavigationDirection.Right,
        VirtualKey.Up => FocusNavigationDirection.Up,
        VirtualKey.Down => FocusNavigationDirection.Down,
        _ => null,
    };

    ISelectable? ItemOf(DependencyObject? d)
    {
        while (d is not null && !ReferenceEquals(d, _list))
        {
            if (d is FrameworkElement fe)
            {
                if (fe.Tag is ISelectable t) return t;
                if (fe.DataContext is ISelectable c) return c;
                if (fe is ContentControl { Content: ISelectable s }) return s;
            }
            d = VisualTreeHelper.GetParent(d);
        }
        return null;
    }
}

/// <summary>The "Undo delete" menu item that each list with deletes adds to its menus.</summary>
public static class UndoMenu
{
    const string Tag = "undo-delete";

    /// <summary>
    /// Adds or updates the item at the end of the menu, for the newest delete in this scope.
    /// Ensures: the item is present only when something in this scope can come back; an otherwise empty menu shows it disabled.
    /// </summary>
    public static void Fill(MenuFlyout menu, string scope, Action? restored = null)
    {
        foreach (var old in menu.Items.Where(i => Equals((i as FrameworkElement)?.Tag, Tag)).ToList()) menu.Items.Remove(old);
        var d = Trash.LatestIn(scope);
        bool alone = menu.Items.Count == 0;
        if (d is null && !alone) return;
        if (!alone) menu.Items.Add(new MenuFlyoutSeparator { Tag = Tag });
        var item = new MenuFlyoutItem
        {
            Text = d is null ? "Undo delete" : $"Undo delete “{d.Name}”",
            Tag = Tag,
            IsEnabled = d is not null,
            Icon = new FontIcon { Glyph = "" },
            KeyboardAcceleratorTextOverride = d is not null && ReferenceEquals(d, Trash.Latest) ? "Ctrl+Z" : "",
        };
        item.Click += (_, _) => { if (Trash.Undo(scope) is not null) restored?.Invoke(); };
        menu.Items.Add(item);
    }

    /// <summary>A menu for a list's empty space, holding only the undo item.</summary>
    public static MenuFlyout Background(string scope, Action? restored = null)
    {
        var menu = new MenuFlyout();
        menu.Opening += (_, _) => Fill(menu, scope, restored);
        return menu;
    }
}
