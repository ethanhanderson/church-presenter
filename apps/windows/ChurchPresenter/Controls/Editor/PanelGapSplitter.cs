using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Invisible resize target that fills the gap between two editor panels. Hover shows a short pill handle in the gap;
/// a drag reports the pointer travel and a double-tap asks the owner to restore the default size.
/// The owner applies sizes and limits, so the same control serves column and row splits.
/// </summary>
public sealed partial class PanelGapSplitter : Grid
{
    private const double HandleLength = 32;
    private const double HandleThickness = 4;

    public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
        nameof(Orientation),
        typeof(Orientation),
        typeof(PanelGapSplitter),
        new PropertyMetadata(Orientation.Vertical, (d, _) => ((PanelGapSplitter)d).ApplyOrientation()));

    private readonly Border _handle;
    private bool _isDragging;
    private bool _isPointerOver;
    private Point _dragStart;

    public PanelGapSplitter()
    {
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        // Built from markup so the ThemeResource brush follows light, dark, and high-contrast changes.
        _handle = (Border)XamlReader.Load(
            "<Border xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" "
            + "Background=\"{ThemeResource ControlStrongFillColorDefaultBrush}\" />");
        _handle.HorizontalAlignment = HorizontalAlignment.Center;
        _handle.VerticalAlignment = VerticalAlignment.Center;
        _handle.CornerRadius = new CornerRadius(HandleThickness / 2);
        _handle.Opacity = 0;
        _handle.IsHitTestVisible = false;
        _handle.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(120) };
        Children.Add(_handle);
        ApplyOrientation();

        PointerEntered += OnPointerEntered;
        PointerExited += OnPointerExited;
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += OnPointerCaptureLost;
        DoubleTapped += OnDoubleTapped;
    }

    /// <summary>Vertical: a gap between columns, dragged left and right. Horizontal: a gap between rows, dragged up and down.</summary>
    public Orientation Orientation
    {
        get => (Orientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    /// <summary>Raised when a drag starts, so the owner can record the size to drag from.</summary>
    public event EventHandler? DragStarted;

    /// <summary>Raised during a drag with the pointer travel in DIPs since the drag started, along the split axis.</summary>
    public event EventHandler<double>? DragDelta;

    /// <summary>Raised on double-tap; the owner restores the default size.</summary>
    public event EventHandler? ResetRequested;

    private bool IsVertical => Orientation == Orientation.Vertical;

    private void ApplyOrientation()
    {
        _handle.Width = IsVertical ? HandleThickness : HandleLength;
        _handle.Height = IsVertical ? HandleLength : HandleThickness;
        AutomationProperties.SetName(this, IsVertical ? "Resize panel width" : "Resize panel height");
    }

    private void SetResizeCursor(bool active) =>
        ProtectedCursor = active
            ? InputSystemCursor.Create(IsVertical ? InputSystemCursorShape.SizeWestEast : InputSystemCursorShape.SizeNorthSouth)
            : null;

    private void UpdateHandle() => _handle.Opacity = _isPointerOver || _isDragging ? 1 : 0;

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOver = true;
        SetResizeCursor(true);
        UpdateHandle();
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOver = false;
        if (!_isDragging)
            SetResizeCursor(false);
        UpdateHandle();
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (XamlRoot?.Content is not UIElement root)
            return;

        _isDragging = true;
        _dragStart = e.GetCurrentPoint(root).Position;
        CapturePointer(e.Pointer);
        DragStarted?.Invoke(this, EventArgs.Empty);
        UpdateHandle();
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging || XamlRoot?.Content is not UIElement root)
            return;

        Point current = e.GetCurrentPoint(root).Position;
        DragDelta?.Invoke(this, IsVertical ? current.X - _dragStart.X : current.Y - _dragStart.Y);
        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        ReleasePointerCapture(e.Pointer);
        UpdateHandle();
        e.Handled = true;
    }

    private void OnPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _isDragging = false;
        Point position = e.GetCurrentPoint(this).Position;
        _isPointerOver = new Rect(0, 0, ActualWidth, ActualHeight).Contains(position);
        SetResizeCursor(_isPointerOver);
        UpdateHandle();
    }

    private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        e.Handled = true;
        _isDragging = false;
        ReleasePointerCaptures();
        ResetRequested?.Invoke(this, EventArgs.Empty);
    }
}
