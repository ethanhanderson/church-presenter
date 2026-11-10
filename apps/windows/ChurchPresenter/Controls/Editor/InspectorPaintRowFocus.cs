using System.Runtime.InteropServices;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.Foundation;
using Windows.System;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Selection chrome for an inspector customize row (fill, stroke, shadow, color, transition).
/// The highlight follows focus: pointer press outside the row, Tab away, and Escape clear it.
/// An open customize flyout keeps the highlight until that flyout closes.
/// </summary>
internal sealed class InspectorPaintRowFocus
{
    private static readonly List<InspectorPaintRowFocus> Sessions = [];
    private static UIElement? _scopeRoot;
    private static PointerEventHandler? _pointerHandler;
    private static KeyEventHandler? _keyHandler;
    private static TypedEventHandler<UIElement, GettingFocusEventArgs>? _focusHandler;

    private readonly FrameworkElement _host;
    private readonly Func<bool> _customizeOpen;
    private readonly Func<bool> _nestedPopupOwnsEscape;
    private readonly Action _engageModel;
    private readonly Action _dismissModel;
    private readonly Action _closeCustomize;
    private readonly Action<bool> _applyChrome;
    private readonly Func<Control?> _primaryFocus;
    private bool _engaged;
    private bool _suppressEngage;
    private bool _dismissing;
    private bool _attached;

    public InspectorPaintRowFocus(
        FrameworkElement host,
        Func<bool> customizeOpen,
        Func<bool> nestedPopupOwnsEscape,
        Action engageModel,
        Action dismissModel,
        Action closeCustomize,
        Action<bool> applyChrome,
        Func<Control?> primaryFocus)
    {
        _host = host;
        _customizeOpen = customizeOpen;
        _nestedPopupOwnsEscape = nestedPopupOwnsEscape;
        _engageModel = engageModel;
        _dismissModel = dismissModel;
        _closeCustomize = closeCustomize;
        _applyChrome = applyChrome;
        _primaryFocus = primaryFocus;
        _host.Loaded += OnLoaded;
        _host.Unloaded += OnUnloaded;
        _host.GotFocus += OnHostGotFocus;
        if (_host.IsLoaded)
            OnLoaded(_host, new RoutedEventArgs());
    }

    public void NoteModelSelected()
    {
        if (_dismissing)
            return;

        _suppressEngage = false;
        _engaged = true;
        DismissOthers();
        Apply();
    }

    public void NoteModelCleared()
    {
        if (_dismissing)
            return;

        _engaged = false;
        if (_customizeOpen())
            _closeCustomize();

        Apply();
    }

    public void DismissFromEscape()
    {
        if (!_engaged && !_customizeOpen())
            return;

        _suppressEngage = true;
        _engaged = false;
        _dismissing = true;
        try
        {
            if (_customizeOpen())
                _closeCustomize();

            _dismissModel();
        }
        finally
        {
            _dismissing = false;
        }

        if (InspectorPaintRowSelection.ContainsFocus(_host))
            ReleaseFocus(_host);

        Apply();
        _host.DispatcherQueue.TryEnqueue(() => _suppressEngage = false);
    }

    public void OnCustomizeSurfaceClosed()
    {
        _host.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (_customizeOpen())
                return;

            if (_engaged && IsPointerOver(_host))
            {
                Apply();
                return;
            }

            FinishOutsideDismiss();
        });
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_attached)
            return;

        if (_host.XamlRoot?.Content is not UIElement root)
            return;

        EnsureScope(root);
        Sessions.Add(this);
        _attached = true;
        Apply();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!_attached)
            return;

        Sessions.Remove(this);
        _attached = false;
        if (Sessions.Count == 0)
            DetachScope();
    }

    private void OnHostGotFocus(object sender, RoutedEventArgs e)
    {
        if (_suppressEngage || _engaged)
            return;

        _engaged = true;
        _engageModel();
        DismissOthers();
        Apply();
    }

    private static void EnsureScope(UIElement root)
    {
        if (ReferenceEquals(_scopeRoot, root))
            return;

        DetachScope();
        _scopeRoot = root;
        _pointerHandler = OnScopePointerPressed;
        _keyHandler = OnScopePreviewKeyDown;
        _focusHandler = OnScopeGettingFocus;
        root.AddHandler(UIElement.PointerPressedEvent, _pointerHandler, true);
        root.AddHandler(UIElement.PreviewKeyDownEvent, _keyHandler, true);
        root.GettingFocus += _focusHandler;
    }

    private static void DetachScope()
    {
        if (_scopeRoot is null)
            return;

        if (_pointerHandler is not null)
            _scopeRoot.RemoveHandler(UIElement.PointerPressedEvent, _pointerHandler);

        if (_keyHandler is not null)
            _scopeRoot.RemoveHandler(UIElement.PreviewKeyDownEvent, _keyHandler);

        if (_focusHandler is not null)
            _scopeRoot.GettingFocus -= _focusHandler;

        _scopeRoot = null;
        _pointerHandler = null;
        _keyHandler = null;
        _focusHandler = null;
    }

    private static void OnScopePointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
            return;

        List<InspectorPaintRowFocus> snapshot = [.. Sessions];
        foreach (InspectorPaintRowFocus session in snapshot)
        {
            if (session._attached && !session.OwnsPointer(source))
                session.DismissFromPointer();
        }

        foreach (InspectorPaintRowFocus session in snapshot)
        {
            if (session._attached && session.OwnsPointer(source))
                session.EngageFromPointer(source);
        }
    }

    private static void OnScopePreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || e.Key != VirtualKey.Escape)
            return;

        if (Sessions.Any(session => session._attached && session._nestedPopupOwnsEscape()))
            return;

        if (Sessions.Any(session => session._attached && AncestorHasPointerCapture(session._host)))
            return;

        List<InspectorPaintRowFocus> showing = Sessions
            .Where(session => session._attached && (session._engaged || session._customizeOpen()))
            .ToList();
        if (showing.Count == 0)
            return;

        foreach (InspectorPaintRowFocus session in showing)
            session.DismissFromEscape();

        e.Handled = true;
    }

    private static void OnScopeGettingFocus(UIElement sender, GettingFocusEventArgs e)
    {
        if (e.NewFocusedElement is not DependencyObject next)
            return;

        List<InspectorPaintRowFocus> snapshot = [.. Sessions];
        foreach (InspectorPaintRowFocus session in snapshot)
        {
            if (session._attached && !session._suppressEngage && !session.OwnsFocus(next))
                session.DismissFromFocusMove();
        }

        foreach (InspectorPaintRowFocus session in snapshot)
        {
            if (session._attached && !session._suppressEngage && session.OwnsFocus(next))
                session.EngageFromFocus();
        }
    }

    private void EngageFromPointer(DependencyObject source)
    {
        if (_suppressEngage)
            return;

        _engaged = true;
        _engageModel();
        DismissOthers();
        if (!IsFocusableControl(source))
            FocusPrimary();

        Apply();
    }

    private void EngageFromFocus()
    {
        if (_suppressEngage || _engaged)
            return;

        _engaged = true;
        _engageModel();
        DismissOthers();
        Apply();
    }

    private void DismissFromPointer()
    {
        if (!_engaged && !_customizeOpen())
            return;

        _suppressEngage = true;
        _engaged = false;
        _dismissing = true;
        try
        {
            if (_customizeOpen())
                _closeCustomize();

            _dismissModel();
        }
        finally
        {
            _dismissing = false;
        }

        Apply();
        _host.DispatcherQueue.TryEnqueue(() =>
        {
            if (_engaged || _customizeOpen())
            {
                _suppressEngage = false;
                Apply();
                return;
            }

            FinishOutsideDismiss();
        });
    }

    private void DismissFromFocusMove()
    {
        if (_suppressEngage || (!_engaged && !_customizeOpen()))
            return;

        if (_customizeOpen() && IsInPopup(FocusManager.GetFocusedElement(_host.XamlRoot) as DependencyObject))
            return;

        _engaged = false;
        _dismissing = true;
        try
        {
            _dismissModel();
        }
        finally
        {
            _dismissing = false;
        }

        Apply();
    }

    private void FinishOutsideDismiss()
    {
        _suppressEngage = true;
        _engaged = false;
        _dismissing = true;
        try
        {
            _dismissModel();
        }
        finally
        {
            _dismissing = false;
        }

        if (InspectorPaintRowSelection.ContainsFocus(_host))
            ReleaseFocus(_host);

        Apply();
        _host.DispatcherQueue.TryEnqueue(() => _suppressEngage = false);
    }

    private void DismissOthers()
    {
        foreach (InspectorPaintRowFocus other in Sessions.ToList())
        {
            if (!ReferenceEquals(other, this))
                other.DismissQuiet();
        }
    }

    private void DismissQuiet()
    {
        if (!_engaged && !_customizeOpen())
            return;

        _suppressEngage = true;
        _engaged = false;
        _dismissing = true;
        try
        {
            if (_customizeOpen())
                _closeCustomize();

            _dismissModel();
        }
        finally
        {
            _dismissing = false;
        }

        if (InspectorPaintRowSelection.ContainsFocus(_host))
            ReleaseFocus(_host);

        Apply();
        _host.DispatcherQueue.TryEnqueue(() => _suppressEngage = false);
    }

    private void FocusPrimary()
    {
        if (_primaryFocus() is Control target && target.IsEnabled && target.IsTabStop)
            target.Focus(FocusState.Pointer);
    }

    private void Apply() => _applyChrome(_engaged || _customizeOpen());

    private bool OwnsPointer(DependencyObject source) =>
        InspectorPaintRowSelection.IsInside(_host, source)
        || (_customizeOpen() && IsInPopup(source));

    private bool OwnsFocus(DependencyObject source) =>
        InspectorPaintRowSelection.IsInside(_host, source)
        || (IsInPopup(source) && (_customizeOpen() || _engaged));

    private static bool IsFocusableControl(DependencyObject source)
    {
        for (DependencyObject? current = source; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is Control { IsEnabled: true, IsTabStop: true, Visibility: Visibility.Visible })
                return true;
        }

        return false;
    }

    private static bool IsInPopup(DependencyObject? node)
    {
        for (DependencyObject? current = node; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is Microsoft.UI.Xaml.Controls.Primitives.Popup)
                return true;
        }

        return false;
    }

    private static bool AncestorHasPointerCapture(DependencyObject? node)
    {
        for (DependencyObject? current = node; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement element && element.PointerCaptures is { Count: > 0 })
                return true;
        }

        return false;
    }

    private static void ReleaseFocus(FrameworkElement host)
    {
        for (DependencyObject? current = host; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is not ScrollViewer viewer)
                continue;

            bool wasTabStop = viewer.IsTabStop;
            viewer.IsTabStop = true;
            bool focused = viewer.Focus(FocusState.Programmatic);
            viewer.IsTabStop = wasTabStop;
            if (focused)
                return;
        }

        if (host.XamlRoot?.Content is UIElement content)
            content.Focus(FocusState.Programmatic);
    }

    private static bool IsPointerOver(FrameworkElement element)
    {
        if (element.XamlRoot?.Content is not UIElement root || App.MainWindow is null)
            return false;

        nint hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
        if (!GetCursorPos(out PointNative screen) || !ScreenToClient(hwnd, ref screen))
            return false;

        double scale = element.XamlRoot.RasterizationScale;
        if (scale <= 0)
            scale = 1;

        var dip = new Windows.Foundation.Point(screen.X / scale, screen.Y / scale);
        Windows.Foundation.Point topLeft = element.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(0, 0));
        var bounds = new Windows.Foundation.Rect(topLeft, new Windows.Foundation.Size(element.ActualWidth, element.ActualHeight));
        return bounds.Contains(dip);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointNative
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out PointNative point);

    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(nint hwnd, ref PointNative point);
}
