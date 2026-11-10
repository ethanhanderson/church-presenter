using ChurchPresenter.Services.Editor;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.Foundation;
using Windows.System;

namespace ChurchPresenter.Controls.Editor;

/// <summary>Routes pointer, wheel, and keyboard input for the editor pasteboard viewport.</summary>
public sealed class EditorCanvasGestureCoordinator
{
    private const double ZoomWheelBase = 1.0011;
    private const double PanArrowStep = 24;
    private const double ClickDragThreshold = 4;

    private readonly IEditorCanvasViewportService _viewport;
    private readonly FrameworkElement _inputSurface;
    private readonly Func<double> _getViewportWidth;
    private readonly Func<double> _getViewportHeight;
    private readonly Func<double> _getRulerInset;
    private readonly Func<Point, Point> _toContentViewportPoint;
    private readonly Action _requestLayoutUpdate;

    private bool _isMarqueeActive;
    private bool _isTransformActive;
    private bool _transformDragArmed;
    private bool _isPanActive;
    private EditorTransformHandle _activeTransformHandle;
    private bool _activeRotationFromZone;
    private Point _marqueeStart;
    private Point _marqueeCurrent;
    private Point _transformStartHost;
    private Point _panStart;
    private double _panOriginOffsetX;
    private double _panOriginOffsetY;
    private readonly PointerEventHandler _pointerWheelHandler;

    /// <summary>True when the pointer event came from the in-place text editor, so the canvas must not steal it.</summary>
    public Func<DependencyObject?, bool>? IsCanvasTextEditorSource { get; set; }

    public EditorCanvasGestureCoordinator(
        IEditorCanvasViewportService viewport,
        FrameworkElement inputSurface,
        Func<double> getViewportWidth,
        Func<double> getViewportHeight,
        Func<double> getRulerInset,
        Func<Point, Point> toContentViewportPoint,
        Action requestLayoutUpdate)
    {
        _viewport = viewport;
        _inputSurface = inputSurface;
        _getViewportWidth = getViewportWidth;
        _getViewportHeight = getViewportHeight;
        _getRulerInset = getRulerInset;
        _toContentViewportPoint = toContentViewportPoint;
        _requestLayoutUpdate = requestLayoutUpdate;
        _pointerWheelHandler = InputSurface_PointerWheelChanged;

        _inputSurface.PointerPressed += InputSurface_PointerPressed;
        _inputSurface.PointerMoved += InputSurface_PointerMoved;
        _inputSurface.PointerReleased += InputSurface_PointerReleased;
        _inputSurface.PointerExited += InputSurface_PointerExited;
        _inputSurface.AddHandler(UIElement.PointerWheelChangedEvent, _pointerWheelHandler, handledEventsToo: true);
        _inputSurface.DoubleTapped += InputSurface_DoubleTapped;
        _inputSurface.KeyDown += InputSurface_KeyDown;
        _inputSurface.KeyUp += InputSurface_KeyUp;
    }

    public event EventHandler<MarqueeState>? MarqueeChanged;

    /// <summary>Commits an open canvas text edit before a canvas press or Escape.</summary>
    public Action? CommitCanvasTextEdit { get; set; }

    public EditorWorkspaceViewModel? ViewModel { get; set; }

    public void Detach()
    {
        _inputSurface.PointerPressed -= InputSurface_PointerPressed;
        _inputSurface.PointerMoved -= InputSurface_PointerMoved;
        _inputSurface.PointerReleased -= InputSurface_PointerReleased;
        _inputSurface.PointerExited -= InputSurface_PointerExited;
        _inputSurface.RemoveHandler(UIElement.PointerWheelChangedEvent, _pointerWheelHandler);
        _inputSurface.DoubleTapped -= InputSurface_DoubleTapped;
        _inputSurface.KeyDown -= InputSurface_KeyDown;
        _inputSurface.KeyUp -= InputSurface_KeyUp;
    }

    private static bool IsKeyDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private (bool Control, bool Shift, bool Alt) ReadModifiers() =>
        (IsKeyDown(VirtualKey.Control), IsKeyDown(VirtualKey.Shift), IsKeyDown(VirtualKey.Menu));

    private void InputSurface_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel == null)
            return;

        if (e.Key == VirtualKey.Space)
        {
            ViewModel.IsSpacePanActive = true;
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.Escape)
        {
            if (ViewModel.IsCanvasTextEditing)
            {
                CommitCanvasTextEdit?.Invoke();
                e.Handled = true;
                return;
            }

            if (ViewModel.IsInteractiveGeometryPreview)
                ViewModel.CancelCanvasTransform();
            else
                ViewModel.ClearLayerSelection();
            e.Handled = true;
            return;
        }

        (bool control, bool shift, _) = ReadModifiers();
        double vw = _getViewportWidth();
        double vh = _getViewportHeight();

        if (control && ViewModel.HasCanvasLayerSelection)
        {
            double resizeDelta = shift ? 10 : 1;
            switch (e.Key)
            {
                case VirtualKey.Left:
                    ViewModel.KeyboardResizeSelection(EditorTransformHandle.Right, -resizeDelta);
                    e.Handled = true;
                    return;
                case VirtualKey.Right:
                    ViewModel.KeyboardResizeSelection(EditorTransformHandle.Right, resizeDelta);
                    e.Handled = true;
                    return;
                case VirtualKey.Up:
                    ViewModel.KeyboardResizeSelection(EditorTransformHandle.Bottom, -resizeDelta);
                    e.Handled = true;
                    return;
                case VirtualKey.Down:
                    ViewModel.KeyboardResizeSelection(EditorTransformHandle.Bottom, resizeDelta);
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case VirtualKey.Add:
            case (VirtualKey)187 when control:
                ViewModel.ZoomIn(vw, vh);
                e.Handled = true;
                break;
            case VirtualKey.Subtract:
            case (VirtualKey)189 when control:
                ViewModel.ZoomOut(vw, vh);
                e.Handled = true;
                break;
            case VirtualKey.Number0 when control:
                ViewModel.ToggleFitZoomMode(vw, vh);
                e.Handled = true;
                break;
            case VirtualKey.Number1 when control:
                ViewModel.ResetZoom(vw, vh);
                e.Handled = true;
                break;
            case VirtualKey.Left when ViewModel.HasCanvasLayerSelection:
                ViewModel.NudgeSelection(shift ? -10 : -1, 0);
                e.Handled = true;
                break;
            case VirtualKey.Right when ViewModel.HasCanvasLayerSelection:
                ViewModel.NudgeSelection(shift ? 10 : 1, 0);
                e.Handled = true;
                break;
            case VirtualKey.Up when ViewModel.HasCanvasLayerSelection:
                ViewModel.NudgeSelection(0, shift ? -10 : -1);
                e.Handled = true;
                break;
            case VirtualKey.Down when ViewModel.HasCanvasLayerSelection:
                ViewModel.NudgeSelection(0, shift ? 10 : 1);
                e.Handled = true;
                break;
            case VirtualKey.Left:
                ViewModel.PanByViewportDelta(PanArrowStep, 0, vw, vh);
                e.Handled = true;
                break;
            case VirtualKey.Right:
                ViewModel.PanByViewportDelta(-PanArrowStep, 0, vw, vh);
                e.Handled = true;
                break;
            case VirtualKey.Up:
                ViewModel.PanByViewportDelta(0, PanArrowStep, vw, vh);
                e.Handled = true;
                break;
            case VirtualKey.Down:
                ViewModel.PanByViewportDelta(0, -PanArrowStep, vw, vh);
                e.Handled = true;
                break;
        }
    }

    private void InputSurface_KeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Space && ViewModel != null)
        {
            ViewModel.IsSpacePanActive = false;
            if (_isPanActive)
            {
                _isPanActive = false;
                ViewModel.IsCanvasPanDragging = false;
                _inputSurface.ReleasePointerCaptures();
                _requestLayoutUpdate();
            }
        }
    }

    private void InputSurface_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (ViewModel == null)
            return;

        int delta = e.GetCurrentPoint(_inputSurface).Properties.MouseWheelDelta;
        if (delta == 0)
            return;

        (bool control, bool shift, _) = ReadModifiers();
        Point contentPoint = _toContentViewportPoint(e.GetCurrentPoint(_inputSurface).Position);
        double vw = _getViewportWidth();
        double vh = _getViewportHeight();

        if (control)
        {
            double multiplier = Math.Pow(ZoomWheelBase, -delta);
            ViewModel.ZoomAtViewportPointWithMultiplier(vw, vh, contentPoint.X, contentPoint.Y, multiplier);
        }
        else if (shift)
        {
            ViewModel.PanByViewportDelta(-delta * 0.5, 0, vw, vh);
        }
        else
        {
            ViewModel.PanByViewportDelta(0, -delta * 0.5, vw, vh);
        }

        _requestLayoutUpdate();
        e.Handled = true;
    }

    private void InputSurface_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (ViewModel == null || IsCanvasTextEditorSource?.Invoke(e.OriginalSource as DependencyObject) == true)
            return;

        _inputSurface.Focus(FocusState.Pointer);
        if (ViewModel.IsCanvasTextEditing)
            CommitCanvasTextEdit?.Invoke();

        var hostPoint = e.GetCurrentPoint(_inputSurface).Position;
        var properties = e.GetCurrentPoint(_inputSurface).Properties;

        if (ViewModel.IsSpacePanActive || IsKeyDown(VirtualKey.Space) || properties.IsMiddleButtonPressed)
        {
            _isPanActive = true;
            ViewModel.IsCanvasPanDragging = true;
            _panStart = hostPoint;
            _panOriginOffsetX = ViewModel.ViewOffsetX;
            _panOriginOffsetY = ViewModel.ViewOffsetY;
            _inputSurface.CapturePointer(e.Pointer);
            e.Handled = true;
            return;
        }

        if (!properties.IsLeftButtonPressed)
            return;

        Point contentPoint = _toContentViewportPoint(hostPoint);
        (bool control, bool shift, bool alt) = ReadModifiers();
        EditorTransformHandle chromeHandle = ViewModel.HitTestCanvasChrome(contentPoint.X, contentPoint.Y, alt);
        if (chromeHandle != EditorTransformHandle.None)
        {
            BeginTransform(chromeHandle, hostPoint, shift, alt, control);
            _inputSurface.CapturePointer(e.Pointer);
            e.Handled = true;
            return;
        }

        if (ViewModel.HasCanvasLayerSelection
            && ViewModel.TryHitSelectedLayerAtViewport(contentPoint.X, contentPoint.Y))
        {
            BeginTransform(EditorTransformHandle.Move, hostPoint, shift, alt, control);
            _inputSurface.CapturePointer(e.Pointer);
            e.Handled = true;
            return;
        }

        // Select on press so the same gesture can move the layer, and so the editor scene
        // for that layer (including resolved text) is ready before the overlay starts.
        string? hitLayerId = ViewModel.GetTopSelectableLayerIdAtViewport(contentPoint.X, contentPoint.Y);
        if (!string.IsNullOrWhiteSpace(hitLayerId))
        {
            ViewModel.HandleCanvasPointer(contentPoint.X, contentPoint.Y, shift);
            BeginTransform(EditorTransformHandle.Move, hostPoint, shift, alt, control);
            _inputSurface.CapturePointer(e.Pointer);
            e.Handled = true;
            return;
        }

        _isMarqueeActive = true;
        _marqueeStart = hostPoint;
        _marqueeCurrent = hostPoint;
        _inputSurface.CapturePointer(e.Pointer);
        RaiseMarquee();
        e.Handled = true;
    }

    private void InputSurface_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel == null || IsCanvasTextEditorSource?.Invoke(e.OriginalSource as DependencyObject) == true)
            return;

        Point hostPoint = e.GetPosition(_inputSurface);
        Point contentPoint = _toContentViewportPoint(hostPoint);
        if (!ViewModel.TryBeginCanvasTextEdit(contentPoint.X, contentPoint.Y))
            return;

        _isTransformActive = false;
        _transformDragArmed = false;
        _isMarqueeActive = false;
        ViewModel.CancelCanvasTransform();
        _inputSurface.ReleasePointerCaptures();
        MarqueeChanged?.Invoke(this, MarqueeState.Empty);
        e.Handled = true;
    }

    private void BeginTransform(
        EditorTransformHandle handle,
        Point hostPoint,
        bool shift,
        bool alt,
        bool control)
    {
        _isTransformActive = true;
        _transformDragArmed = false;
        _activeTransformHandle = handle;
        _activeRotationFromZone = handle == EditorTransformHandle.Rotate;
        _transformStartHost = hostPoint;
        ViewModel?.BeginCanvasTransform(handle, shift, alt, control);
    }

    private void InputSurface_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (ViewModel == null)
            return;

        var hostPoint = e.GetCurrentPoint(_inputSurface).Position;

        if (_isPanActive)
        {
            (double offsetX, double offsetY) = _viewport.Pan(
                _panOriginOffsetX,
                _panOriginOffsetY,
                ViewModel.ZoomPercent / 100.0,
                hostPoint.X - _panStart.X,
                hostPoint.Y - _panStart.Y);
            ViewModel.ApplyDragPan(offsetX, offsetY, _getViewportWidth(), _getViewportHeight());
            _requestLayoutUpdate();
            e.Handled = true;
            return;
        }

        if (_isTransformActive)
        {
            (bool control, bool shift, bool alt) = ReadModifiers();
            if (!_transformDragArmed)
            {
                double movement = Math.Max(
                    Math.Abs(hostPoint.X - _transformStartHost.X),
                    Math.Abs(hostPoint.Y - _transformStartHost.Y));
                if (movement < ClickDragThreshold)
                {
                    e.Handled = true;
                    return;
                }

                _transformDragArmed = true;
            }

            ViewModel.UpdateCanvasTransform(
                _activeTransformHandle,
                _transformStartHost,
                hostPoint,
                shift,
                alt,
                control);
            e.Handled = true;
            return;
        }

        if (_isMarqueeActive)
        {
            _marqueeCurrent = hostPoint;
            RaiseMarquee();
            e.Handled = true;
            return;
        }

        Point contentPoint = _toContentViewportPoint(hostPoint);
        ViewModel.SetCanvasHover(contentPoint.X, contentPoint.Y);
    }

    private void InputSurface_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (_isTransformActive || _isMarqueeActive || _isPanActive)
            return;

        Point position = e.GetCurrentPoint(_inputSurface).Position;
        if (position.X >= 0
            && position.Y >= 0
            && position.X <= _inputSurface.ActualWidth
            && position.Y <= _inputSurface.ActualHeight)
        {
            return;
        }

        ViewModel?.ClearCanvasHover();
    }

    private void InputSurface_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (ViewModel == null)
            return;

        if (_isPanActive)
        {
            _isPanActive = false;
            ViewModel.IsCanvasPanDragging = false;
            _inputSurface.ReleasePointerCapture(e.Pointer);
            _requestLayoutUpdate();
            e.Handled = true;
            return;
        }

        if (_isTransformActive)
        {
            var hostPoint = e.GetCurrentPoint(_inputSurface).Position;
            double movement = Math.Max(
                Math.Abs(hostPoint.X - _transformStartHost.X),
                Math.Abs(hostPoint.Y - _transformStartHost.Y));
            bool isClick = !_transformDragArmed && movement < ClickDragThreshold;
            bool passThroughRotateZone = _activeTransformHandle == EditorTransformHandle.Rotate
                && _activeRotationFromZone
                && isClick;

            _isTransformActive = false;
            _transformDragArmed = false;
            _inputSurface.ReleasePointerCapture(e.Pointer);

            if (passThroughRotateZone)
            {
                ViewModel.CancelCanvasTransform();
                Point contentPoint = _toContentViewportPoint(hostPoint);
                string? skipLayerId = ViewModel.GetTopSelectableLayerIdAtViewport(contentPoint.X, contentPoint.Y);
                ViewModel.HandleCanvasPointer(contentPoint.X, contentPoint.Y, IsKeyDown(VirtualKey.Shift), skipLayerId);
            }
            else if (isClick)
            {
                ViewModel.CancelCanvasTransform();
            }
            else
            {
                ViewModel.CommitCanvasTransform();
            }

            RestoreHover(hostPoint);
            e.Handled = true;
            return;
        }

        if (!_isMarqueeActive)
            return;

        _isMarqueeActive = false;
        _inputSurface.ReleasePointerCapture(e.Pointer);
        MarqueeChanged?.Invoke(this, MarqueeState.Empty);

        double left = Math.Min(_marqueeStart.X, _marqueeCurrent.X);
        double top = Math.Min(_marqueeStart.Y, _marqueeCurrent.Y);
        double width = Math.Abs(_marqueeCurrent.X - _marqueeStart.X);
        double height = Math.Abs(_marqueeCurrent.Y - _marqueeStart.Y);

        bool shift = IsKeyDown(VirtualKey.Shift);
        Point contentStart = _toContentViewportPoint(new Point(left, top));
        Point contentEnd = _toContentViewportPoint(new Point(left + width, top + height));
        var hostPointAfterMarquee = e.GetCurrentPoint(_inputSurface).Position;

        if (width < ClickDragThreshold && height < ClickDragThreshold)
        {
            ViewModel.HandleCanvasPointer(contentStart.X, contentStart.Y, shift);
            RestoreHover(hostPointAfterMarquee);
            e.Handled = true;
            return;
        }

        (double px, double py) = ViewModel.ViewportPointToPresentation(contentStart.X, contentStart.Y);
        (double px2, double py2) = ViewModel.ViewportPointToPresentation(contentEnd.X, contentEnd.Y);
        ViewModel.SelectLayersInPresentationRect(
            Math.Min(px, px2),
            Math.Min(py, py2),
            Math.Abs(px2 - px),
            Math.Abs(py2 - py),
            addToSelection: shift);
        RestoreHover(hostPointAfterMarquee);
        e.Handled = true;
    }

    private void RestoreHover(Point hostPoint)
    {
        if (ViewModel == null)
            return;

        Point contentPoint = _toContentViewportPoint(hostPoint);
        ViewModel.SetCanvasHover(contentPoint.X, contentPoint.Y);
    }

    private void RaiseMarquee()
    {
        double left = Math.Min(_marqueeStart.X, _marqueeCurrent.X);
        double top = Math.Min(_marqueeStart.Y, _marqueeCurrent.Y);
        double width = Math.Abs(_marqueeCurrent.X - _marqueeStart.X);
        double height = Math.Abs(_marqueeCurrent.Y - _marqueeStart.Y);
        MarqueeChanged?.Invoke(this, new MarqueeState(left, top, width, height, width >= ClickDragThreshold || height >= ClickDragThreshold));
    }
}

public readonly record struct MarqueeState(double Left, double Top, double Width, double Height, bool IsVisible)
{
    public static MarqueeState Empty => new(0, 0, 0, 0, false);
}
