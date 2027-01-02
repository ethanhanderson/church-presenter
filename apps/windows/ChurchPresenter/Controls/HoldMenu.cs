using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;

namespace ChurchPresenter.Controls;

/// <summary>
/// The second use of a button in a live show. A click does the usual thing when the button comes up, with no delay. To hold the button
/// down opens a menu beside it. The operator can go on to a row and let go there, or let go on the button and then pick a row.
/// A right-click, the Menu key, Shift+F10 and Down open the same menu, and a long press with a finger or a pen does too.
/// Ensures: one press does one thing, and none of them by accident: a press that leaves the button before the menu opens does nothing,
/// and to let go beside the menu only closes it. The preview fades what the row under the pointer would clear.
/// </summary>
sealed class HoldMenu
{
    /// <summary>Longer than a slow click, and shorter than the 500 ms after which Windows opens a menu for a finger.</summary>
    const int HoldsFor = 400;
    /// <summary>A hand that lets go where it pressed did not pick the row that came under it.</summary>
    const double Moved = 8;

    readonly ButtonBase _button;
    readonly Action<HoldMenu> _fill;
    readonly StackPanel _list = new() { XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled };
    readonly List<HoldRow> _rows = [];
    readonly DispatcherTimer _hold;
    bool _pressed, _opened;
    Point _start;
    HoldRow? _under;

    public Flyout Flyout { get; }
    public bool AtPointer { get; init; }

    /// <param name="click">What a click does; null for a button that only has the menu.</param>
    /// <param name="fill">Adds the rows, each time the menu opens.</param>
    public HoldMenu(ButtonBase button, Action? click, Action<HoldMenu> fill, FlyoutPlacementMode placement = FlyoutPlacementMode.BottomEdgeAlignedLeft)
    {
        (_button, _fill) = (button, fill);
        Flyout = new Flyout
        {
            Content = _list, Placement = placement, AreOpenCloseAnimationsEnabled = false, ShouldConstrainToRootBounds = false,
            FlyoutPresenterStyle = (Style)Application.Current.Resources["HoldMenuStyle"],
        };
        Flyout.Closed += (_, _) => PointAt(null);
        _hold = Ui.Pause(HoldsFor, () => { if (!_pressed) return; _opened = true; Open(_start, held: true); });
        button.Click += (_, _) =>
        {
            if (_opened) return;
            if (click is not null) click();
            else if (!_pressed) Open(null);
        };
        button.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPressed), true);
        button.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(OnMoved), true);
        button.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(OnReleased), true);
        button.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler((_, _) => End()), true);
        // A button gives up the pointer just before it tells of the release, and the release must still find the press.
        button.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, e) => { if (e.GetCurrentPoint(button).Properties.IsLeftButtonPressed) End(); else button.DispatcherQueue.Post(End); }), true);
        button.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            // A long press with a finger asks for the menu that it already opened.
            if (_opened || Flyout.IsOpen) return;
            bool byPointer = e.TryGetPosition(button, out var at);
            End();
            Open(byPointer ? at : null);
        };
        button.KeyDown += (_, e) =>
        {
            // The button keeps the focus while a menu that a hold opened is there, so Escape comes here.
            if (e.Key == VirtualKey.Escape && Flyout.IsOpen)
            {
                e.Handled = true;
                Flyout.Hide();
                return;
            }
            if (e.Key != VirtualKey.Down || e.KeyStatus.WasKeyDown || Ui.HeldModifiers() != VirtualKeyModifiers.None) return;
            e.Handled = true;
            Open(null);
        };
        AutomationProperties.SetHelpText(button, "Hold, or press Down, for more");
    }

    // ---- The rows ----

    /// <param name="clears">The layers that the row would clear now, for the preview.</param>
    public HoldRow Add(string glyph, string text, Action act, string line = "", bool enabled = true, string id = "", Func<IEnumerable<string>>? clears = null, Panel? to = null)
    {
        var row = new HoldRow(glyph, text, line) { IsEnabled = enabled, Act = act, Clears = clears };
        if (id.Length > 0) AutomationProperties.SetAutomationId(row, id);
        row.Click += (_, _) => Run(row);
        row.PointerEntered += (_, _) => PointAt(row);
        row.PointerExited += (_, _) => { if (_under == row) PointAt(null); };
        row.GotFocus += (_, _) => { if (row.FocusState == FocusState.Keyboard) PointAt(row); };
        row.LostFocus += (_, _) => { if (_under == row) PointAt(null); };
        _rows.Add(row);
        (to ?? _list).Children.Add(row);
        return row;
    }

    /// <summary>A panel inside the list, for rows that stand beside each other.</summary>
    public T Put<T>(T panel) where T : Panel { _list.Children.Add(panel); return panel; }

    /// <summary>A line before the next rows. There is none at the top.</summary>
    public void Line() { if (_list.Children.Count > 0) _list.Children.Add(new MenuFlyoutSeparator()); }

    /// <summary>Opens another panel in the place of the menu. Two flyouts at the same moment would close each other.</summary>
    public void Then(FlyoutBase next, FrameworkElement at) => _button.DispatcherQueue.Post(() => next.ShowAt(at));

    /// <param name="at">Where the pointer asked for the menu; null for the keyboard, which then starts at the first row.</param>
    void Open(Point? at, bool held = false)
    {
        _list.Children.Clear();
        _rows.Clear();
        _fill(this);
        // Transient: the button keeps the pointer, so the move to a row and the end of the press still come to it. Without a press, the menu takes the focus.
        var how = new FlyoutShowOptions { Placement = Flyout.Placement, ShowMode = held ? FlyoutShowMode.Transient : FlyoutShowMode.Standard };
        if (AtPointer) (how.Position, how.Placement) = (at ?? new Point(12, 12), FlyoutPlacementMode.BottomEdgeAlignedLeft);
        Flyout.ShowAt(_button, how);
        if (at is null) _button.DispatcherQueue.Post(() => _rows.Find(r => r.IsEnabled)?.Focus(FocusState.Keyboard));
    }

    void Run(HoldRow row)
    {
        Flyout.Hide();
        row.Act?.Invoke();
    }

    /// <summary>The row that the pointer or the keyboard is on now.</summary>
    void PointAt(HoldRow? row)
    {
        if (_under == row) return;
        if (_under is { } was) { was.Shine(false); LiveState.Current.Undim(was); }
        _under = row;
        if (row?.Clears is { } clears) LiveState.Current.Dim(row, clears());
    }

    // ---- The press ----

    void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        var at = e.GetCurrentPoint(_button);
        if (!at.Properties.IsLeftButtonPressed) return;
        (_pressed, _opened, _start) = (true, false, at.Position);
        _hold.Start();
    }

    void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_pressed) return;
        if (_opened)
        {
            var row = Flyout.IsOpen ? RowAt(e) : null;
            PointAt(row);
            row?.Shine(true);
        }
        else if (!IsOnButton(e)) _hold.Stop();
    }

    void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_pressed) return;
        bool opened = _opened;
        var at = e.GetCurrentPoint(_button).Position;
        var row = opened && Flyout.IsOpen ? RowAt(e) : null;
        bool moved = Math.Abs(at.X - _start.X) > Moved || Math.Abs(at.Y - _start.Y) > Moved;
        End();
        if (!opened || !moved) return;
        if (row is not null) Run(row);
        else if (!IsOnMenu(e) && (AtPointer || !IsOnButton(e))) Flyout.Hide();
    }

    /// <summary>The press is over. The click of the button comes before this or after it, so it can still see that the menu opened.</summary>
    void End()
    {
        _hold.Stop();
        if (!_pressed) return;
        _pressed = false;
        _button.DispatcherQueue.Post(() => { if (!_pressed) _opened = false; });
    }

    bool IsOnButton(PointerRoutedEventArgs e) => IsOn(_button, e);
    bool IsOnMenu(PointerRoutedEventArgs e) => IsOn(_list, e);
    HoldRow? RowAt(PointerRoutedEventArgs e) => _rows.Find(r => r.IsEnabled && IsOn(r, e));
    static bool IsOn(FrameworkElement element, PointerRoutedEventArgs e) =>
        element.IsLoaded && e.GetCurrentPoint(element).Position is var at && at.X >= 0 && at.Y >= 0 && at.X < element.ActualWidth && at.Y < element.ActualHeight;
}

/// <summary>One action of a <see cref="HoldMenu"/>: an icon, its name and, in a second line, what it is about now.</summary>
sealed partial class HoldRow : Button
{
    public Action? Act { get; init; }
    public Func<IEnumerable<string>>? Clears { get; init; }

    public HoldRow(string glyph, string text, string line)
    {
        var res = Application.Current.Resources;
        Style = (Style)res["HoldRowStyle"];
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis } } };
        if (line.Length > 0) words.Children.Add(new TextBlock { Text = line, Style = (Style)res["SecondaryCaptionTextStyle"], MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(words, 1);
        Content = new Grid
        {
            ColumnSpacing = 12, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() },
            Children = { new FontIcon { Glyph = glyph, FontSize = 16, VerticalAlignment = VerticalAlignment.Center }, words },
        };
        AutomationProperties.SetName(this, line.Length > 0 ? $"{text}, {line}" : text);
    }

    /// <summary>The look of a row under the pointer, while the button of the menu still has the pointer.</summary>
    internal void Shine(bool on) => VisualStateManager.GoToState(this, on ? "PointerOver" : "Normal", false);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    sealed partial class Peer(HoldRow row) : ButtonAutomationPeer(row)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.MenuItem;
    }
}
