using System.Runtime.CompilerServices;
using ChurchPresenter.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Drag left/right on an inspector label to change the associated
/// <see cref="NumberBox"/> value. Uses <see cref="UIElement.CapturePointer"/>
/// per
/// <see href="https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.uielement.capturepointer"/>.
/// Pointer X is taken in window space so 1 DIP of mouse motion is 1 value step
/// (<see href="https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.input.pointerroutedeventargs.getcurrentpoint"/>).
/// </summary>
internal static class InspectorNumberScrubber
{
    private const double DragThresholdDips = 3;
    private static readonly ConditionalWeakTable<UIElement, object> Attached = new();

    public static void Attach(
        UIElement handle,
        NumberBox numberBox,
        Func<bool>? liveGeometryPreview = null,
        Action<double>? applyLiveValue = null,
        Func<(InspectorGeometryComponent Component, int EntryIndex)?>? getPaintPreviewArm = null)
    {
        if (!Attached.TryAdd(handle, true))
            return;

        var state = new ScrubState(handle, numberBox, liveGeometryPreview, applyLiveValue, getPaintPreviewArm);
        handle.PointerPressed += state.OnPressed;
        handle.PointerMoved += state.OnMoved;
        handle.PointerReleased += state.OnReleased;
        handle.PointerCanceled += state.OnCanceled;
        handle.PointerCaptureLost += state.OnCaptureLost;
    }

    internal static EditorWorkspaceViewModel? FindWorkspace(DependencyObject start)
    {
        DependencyObject? current = start;
        while (current != null)
        {
            if (current is FrameworkElement element && element.DataContext is EditorWorkspaceViewModel workspace)
                return workspace;

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private sealed class ScrubState(
        UIElement handle,
        NumberBox numberBox,
        Func<bool>? liveGeometryPreview,
        Action<double>? applyLiveValue,
        Func<(InspectorGeometryComponent Component, int EntryIndex)?>? getPaintPreviewArm)
    {
        private bool _pressed;
        private bool _dragging;
        private bool _geometrySession;
        private uint _pointerId;
        private double _originX;
        private double _originValue;
        private double _lastApplied = double.NaN;

        public void OnPressed(object sender, PointerRoutedEventArgs e)
        {
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
                return;

            _pressed = true;
            _dragging = false;
            _pointerId = e.Pointer.PointerId;
            _originX = GetWindowX(e);
            _originValue = double.IsNaN(numberBox.Value) ? 0 : numberBox.Value;
            _lastApplied = double.NaN;
            if (!handle.CapturePointer(e.Pointer))
            {
                _pressed = false;
                return;
            }
            e.Handled = true;
        }

        public void OnMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!_pressed || e.Pointer.PointerId != _pointerId)
                return;

            var dx = GetWindowX(e) - _originX;
        if (!_dragging)
        {
            if (Math.Abs(dx) < DragThresholdDips)
                return;

            _dragging = true;
            if (liveGeometryPreview?.Invoke() != false
                && FindWorkspace(handle) is EditorWorkspaceViewModel workspace)
            {
                workspace.BeginInteractiveGeometryPreview();
                if (getPaintPreviewArm?.Invoke() is { } arm)
                    workspace.ArmInteractivePaintPreview(arm.Component, arm.EntryIndex);
                _geometrySession = true;
            }
        }

            ApplyScrub(dx, e.KeyModifiers);
            e.Handled = true;
        }

        public void OnReleased(object sender, PointerRoutedEventArgs e)
        {
            if (!_pressed || e.Pointer.PointerId != _pointerId)
                return;

            var wasDragging = _dragging;
            EndGesture(e.Pointer);
            if (!wasDragging)
                InspectorNumberBoxChrome.TryFocusInputBox(numberBox);

            e.Handled = true;
        }

        public void OnCanceled(object sender, PointerRoutedEventArgs e) => EndGesture(e.Pointer);

        public void OnCaptureLost(object sender, PointerRoutedEventArgs e)
        {
            if (_pressed && e.Pointer.PointerId == _pointerId)
                EndGesture(null);
        }

        private void EndGesture(Pointer? pointer)
        {
            bool geometrySession = _geometrySession;
            _pressed = false;
            _dragging = false;
            _geometrySession = false;
            if (pointer is not null)
                handle.ReleasePointerCapture(pointer);

            if (geometrySession && FindWorkspace(handle) is EditorWorkspaceViewModel workspace)
                workspace.EndInteractiveGeometryPreview();
        }

        private void ApplyScrub(double dx, VirtualKeyModifiers modifiers)
        {
            var step = numberBox.SmallChange;
            if (step <= 0 || double.IsNaN(step))
                step = 1;

            if (modifiers.HasFlag(VirtualKeyModifiers.Shift))
                step /= 10;

            // One window DIP of mouse travel is one SmallChange unit (Shift → 0.1×).
            int pixels = (int)Math.Round(dx, MidpointRounding.AwayFromZero);
            var next = _originValue + (pixels * step);
            next = Clamp(next, numberBox.Minimum, numberBox.Maximum);
            next = InspectorNumberBoxChrome.RoundToField(numberBox, next);
            if (double.IsNaN(next) || next == _lastApplied)
                return;

            _lastApplied = next;

            if (_geometrySession && applyLiveValue is not null)
            {
                applyLiveValue(next);
                return;
            }

            if (numberBox.Value == next)
                return;

            numberBox.Value = next;
        }

        private static double GetWindowX(PointerRoutedEventArgs e) =>
            e.GetCurrentPoint(null).Position.X;

        private static EditorWorkspaceViewModel? FindWorkspace(DependencyObject start) =>
            InspectorNumberScrubber.FindWorkspace(start);

        private static double Clamp(double value, double min, double max)
        {
            if (!double.IsNaN(min) && !double.IsInfinity(min) && value < min)
                return min;
            if (!double.IsNaN(max) && !double.IsInfinity(max) && value > max)
                return max;
            return value;
        }
    }
}
