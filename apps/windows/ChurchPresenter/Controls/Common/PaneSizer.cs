using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.Foundation;
using Windows.System;

namespace ChurchPresenter.Controls;

/// <summary>
/// A thin bar on a pane edge that the user drags (or moves with arrow keys) to resize the pane.
/// Two modes:
/// <list type="bullet">
/// <item>Value mode (no <see cref="TargetControl"/>): drags change <see cref="Value"/>, clamped to <see cref="Minimum"/>..<see cref="Maximum"/>. Bind it TwoWay to a length.</item>
/// <item>Target mode: drags change the <see cref="TargetControl"/> width (vertical bar) or height (horizontal bar), clamped to its Min/Max size.</item>
/// </list>
/// The template is the implicit style in <c>Controls/Common/PaneSizerStyles.xaml</c>.
/// </summary>
public sealed partial class PaneSizer : Control
{
    /// <summary>Identifies the <see cref="Orientation"/> property.</summary>
    public static readonly DependencyProperty OrientationProperty =
        DependencyProperty.Register(nameof(Orientation), typeof(Orientation), typeof(PaneSizer), new PropertyMetadata(Orientation.Vertical, OnOrientationChanged));

    /// <summary>Identifies the <see cref="Value"/> property.</summary>
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(double), typeof(PaneSizer), new PropertyMetadata(0d));

    /// <summary>Identifies the <see cref="Minimum"/> property.</summary>
    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(double), typeof(PaneSizer), new PropertyMetadata(0d));

    /// <summary>Identifies the <see cref="Maximum"/> property.</summary>
    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(PaneSizer), new PropertyMetadata(double.PositiveInfinity));

    /// <summary>Identifies the <see cref="StepSize"/> property.</summary>
    public static readonly DependencyProperty StepSizeProperty =
        DependencyProperty.Register(nameof(StepSize), typeof(double), typeof(PaneSizer), new PropertyMetadata(8d));

    /// <summary>Identifies the <see cref="TargetControl"/> property.</summary>
    public static readonly DependencyProperty TargetControlProperty =
        DependencyProperty.Register(nameof(TargetControl), typeof(FrameworkElement), typeof(PaneSizer), new PropertyMetadata(null));

    /// <summary>Identifies the <see cref="IsDragInverted"/> property.</summary>
    public static readonly DependencyProperty IsDragInvertedProperty =
        DependencyProperty.Register(nameof(IsDragInverted), typeof(bool), typeof(PaneSizer), new PropertyMetadata(false));

    // Same value as the output column resize handle.
    private const double HoverLineOpacity = 0.9;

    private UIElement? _hoverLine;
    private Point _dragStartPoint;
    private double _dragStartValue;
    private bool _isDragging;
    private bool _isPointerOver;

    /// <summary>Creates a vertical sizer that takes keyboard focus.</summary>
    public PaneSizer()
    {
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        UpdateCursor();
    }

    /// <summary>Gets or sets the bar direction. Vertical resizes width (left/right); Horizontal resizes height (up/down).</summary>
    public Orientation Orientation
    {
        get => (Orientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    /// <summary>Gets or sets the length in value mode.</summary>
    /// <remarks>Ensures: a user change stays in <see cref="Minimum"/>..<see cref="Maximum"/>. Values set from outside are not coerced.</remarks>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Gets or sets the smallest length a user change can set in value mode.</summary>
    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <summary>Gets or sets the largest length a user change can set in value mode.</summary>
    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Gets or sets the change for one arrow key press, in DIPs.</summary>
    public double StepSize
    {
        get => (double)GetValue(StepSizeProperty);
        set => SetValue(StepSizeProperty, value);
    }

    /// <summary>Gets or sets the element to resize. Null selects value mode.</summary>
    public FrameworkElement? TargetControl
    {
        get => (FrameworkElement?)GetValue(TargetControlProperty);
        set => SetValue(TargetControlProperty, value);
    }

    /// <summary>
    /// Gets or sets whether a drag toward the left or top makes the length larger.
    /// Use it when the sizer is on the leading edge of the pane it resizes.
    /// </summary>
    public bool IsDragInverted
    {
        get => (bool)GetValue(IsDragInvertedProperty);
        set => SetValue(IsDragInvertedProperty, value);
    }

    /// <summary>Gets the current length: the target's actual size in target mode, else <see cref="Value"/>.</summary>
    internal double CurrentLength => TargetControl is { } target
        ? (Orientation == Orientation.Horizontal ? target.ActualHeight : target.ActualWidth)
        : Value;

    /// <summary>Gets the smallest length a user change can set in the current mode.</summary>
    internal double EffectiveMinimum => TargetControl is { } target
        ? (Orientation == Orientation.Horizontal ? target.MinHeight : target.MinWidth)
        : Minimum;

    /// <summary>Gets the largest length a user change can set in the current mode.</summary>
    internal double EffectiveMaximum => TargetControl is { } target
        ? (Orientation == Orientation.Horizontal ? target.MaxHeight : target.MaxWidth)
        : Maximum;

    /// <summary>Sets the length as a user change.</summary>
    /// <remarks>
    /// Requires: <paramref name="length"/> is a finite number.
    /// Ensures: the length is clamped to <see cref="EffectiveMinimum"/>..<see cref="EffectiveMaximum"/>, then written to the
    /// target's Width or Height (target mode) or to <see cref="Value"/> (value mode).
    /// </remarks>
    internal void ApplyLength(double length)
    {
        double clamped = Math.Max(EffectiveMinimum, Math.Min(EffectiveMaximum, length));
        if (TargetControl is not { } target)
            Value = clamped;
        else if (Orientation == Orientation.Horizontal)
            target.Height = clamped;
        else
            target.Width = clamped;
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _hoverLine = GetTemplateChild("HoverLine") as UIElement;
        UpdateOrientationState();
        UpdateCommonState();
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new PaneSizerAutomationPeer(this);

    /// <inheritdoc />
    protected override void OnPointerEntered(PointerRoutedEventArgs e)
    {
        base.OnPointerEntered(e);
        _isPointerOver = true;
        UpdateCommonState();
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        base.OnPointerExited(e);
        _isPointerOver = false;
        UpdateCommonState();
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        // Root-relative points: the sizer itself moves while the pane resizes.
        _dragStartPoint = e.GetCurrentPoint(null).Position;
        _dragStartValue = CurrentLength;
        _isDragging = CapturePointer(e.Pointer);
        Focus(FocusState.Pointer);
        e.Handled = true;
        UpdateCommonState();
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerRoutedEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_isDragging)
        {
            // A move over the sizer shows the line again after a drag cleared it. See EndDrag.
            if (!_isPointerOver)
            {
                _isPointerOver = true;
                UpdateCommonState();
            }

            return;
        }

        Point point = e.GetCurrentPoint(null).Position;
        double delta = Orientation == Orientation.Horizontal ? point.Y - _dragStartPoint.Y : point.X - _dragStartPoint.X;
        ApplyLength(_dragStartValue + Directed(delta));
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerRoutedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_isDragging)
            return;

        ReleasePointerCapture(e.Pointer);
        e.Handled = true;
        EndDrag();
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    /// <summary>Ends a drag and hides the hover line.</summary>
    /// <remarks>
    /// The sizer moves under the pointer while the pane resizes, so WinUI can skip PointerExited after the drag.
    /// A pointer-over flag kept after the drag could then stay set and keep the line visible.
    /// Ensures: not dragging and not pointer-over. The next PointerMoved over the sizer shows the line again.
    /// </remarks>
    private void EndDrag()
    {
        _isDragging = false;
        _isPointerOver = false;
        UpdateCommonState();
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        base.OnKeyDown(e);
        double step = KeyDirection(e.Key) * StepSize;
        if (step == 0)
            return;

        ApplyLength(CurrentLength + Directed(step));
        e.Handled = true;
    }

    // +1 for the arrow that points down/right along the resize axis, -1 for the opposite arrow, 0 otherwise.
    private int KeyDirection(VirtualKey key) => (Orientation, key) switch
    {
        (Orientation.Vertical, VirtualKey.Right) => 1,
        (Orientation.Vertical, VirtualKey.Left) => -1,
        (Orientation.Horizontal, VirtualKey.Down) => 1,
        (Orientation.Horizontal, VirtualKey.Up) => -1,
        _ => 0,
    };

    private double Directed(double delta) => IsDragInverted ? -delta : delta;

    private static void OnOrientationChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var sizer = (PaneSizer)d;
        sizer.UpdateCursor();
        sizer.UpdateOrientationState();
    }

    private void UpdateCursor() =>
        ProtectedCursor = InputSystemCursor.Create(
            Orientation == Orientation.Vertical ? InputSystemCursorShape.SizeWestEast : InputSystemCursorShape.SizeNorthSouth);

    private void UpdateOrientationState() =>
        VisualStateManager.GoToState(this, Orientation == Orientation.Vertical ? "Vertical" : "Horizontal", false);

    private void UpdateCommonState()
    {
        string state = _isDragging ? "Pressed" : _isPointerOver ? "PointerOver" : "Normal";
        VisualStateManager.GoToState(this, state, true);

        // Set the line opacity in code, as the output column handle does. A visual state setter
        // did not reset the opacity to 0, so the line stayed visible at rest.
        if (_hoverLine is not null)
            _hoverLine.Opacity = _isDragging || _isPointerOver ? HoverLineOpacity : 0;
    }
}
