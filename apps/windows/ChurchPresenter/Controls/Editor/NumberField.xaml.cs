using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Globalization.NumberFormatting;
using Windows.System;
using Windows.UI.Core;

namespace ChurchPresenter.Controls.Editor;

/// <summary>The part of a field that a drag to the left or right starts on.</summary>
public sealed partial class DragGrip : Grid
{
    public DragGrip() => ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
}

/// <summary>
/// A compact number for a property panel. It takes sums, such as "1920/2". The arrow keys and a drag on its letter change it by Step,
/// with Shift by ten steps. Ensures: Changed comes only from the user, with false while the value still moves, and never for the
/// value that shows already.
/// </summary>
public sealed partial class NumberField : UserControl
{
    double _shown = double.NaN, _start, _from, _step = 1;
    bool _loading, _keys, _drags, _moved;

    public NumberField()
    {
        InitializeComponent();
        Box.NumberFormatter = new DecimalFormatter { IntegerDigits = 1, FractionDigits = 0, IsGrouped = false, NumberRounder = new IncrementNumberRounder { Increment = 0.01 } };
        Loaded += (_, _) => ForwardAutomation();
    }

    public event Action<double, bool>? Changed;

    /// <summary>A letter or two, or one icon of the symbol font.</summary>
    public string Sign
    {
        get;
        set
        {
            field = value;
            bool icon = value.Length == 1 && value[0] >= '\uE000';
            if (icon) Icon.Glyph = value; else Letter.Text = value;
            Icon.Visibility = Ui.Vis(icon);
            Letter.Visibility = Ui.Hide(icon);
        }
    } = "";

    /// <summary>What the number is, for the tooltip and the screen reader.</summary>
    public string Label
    {
        get;
        set
        {
            field = value;
            AutomationProperties.SetName(Box, value);
            ToolTipService.SetToolTip(this, value);
        }
    } = "";

    public string Unit { get => UnitText.Text; set => UnitText.Text = value; }
    public double Minimum { get => Box.Minimum; set => Box.Minimum = value; }
    public double Maximum { get => Box.Maximum; set => Box.Maximum = value; }
    public double Step { get => _step; set { _step = value; Box.SmallChange = value; Box.LargeChange = value * 10; } }

    /// <summary>Shows a value, or "Mixed" for NaN.</summary>
    public void Show(double value)
    {
        value = Math.Round(value, 2);
        if (value.Equals(_shown) && value.Equals(Box.Value)) return;
        _loading = true;
        _shown = value;
        Box.PlaceholderText = double.IsNaN(value) ? "Mixed" : "";
        Box.Value = value;
        _loading = false;
    }

    /// <summary>The owner sets the AutomationId on the field; the box inside is what UI Automation can use.</summary>
    void ForwardAutomation()
    {
        if (AutomationProperties.GetAutomationId(this) is not { Length: > 0 } id) return;
        AutomationProperties.SetAutomationId(Box, id);
        AutomationProperties.SetAutomationId(this, "");
    }

    void Report(double value, bool done) { _shown = value; Changed?.Invoke(value, done); }

    void OnValue(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (_loading || Box.Value.Equals(_shown)) return;
        // An empty box is no number, so the last one comes back.
        if (double.IsNaN(Box.Value)) { double was = _shown; _shown = double.NaN; Show(was); return; }
        Report(Box.Value, !_keys);
    }

    static bool Shift => InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);

    void OnPreviewKey(object sender, KeyRoutedEventArgs e)
    {
        _keys = e.Key is VirtualKey.Up or VirtualKey.Down or VirtualKey.PageUp or VirtualKey.PageDown;
        Box.SmallChange = Shift ? _step * 10 : _step;
    }

    void OnPreviewKeyUp(object sender, KeyRoutedEventArgs e) => _keys = false;

    // ---- A drag on the letter ----

    void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        (_from, _start, _moved) = (e.GetCurrentPoint(null).Position.X, _shown, false);
        _drags = Grip.CapturePointer(e.Pointer);
    }

    void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_drags || double.IsNaN(_start)) return;
        double by = e.GetCurrentPoint(null).Position.X - _from;
        if (!_moved && Math.Abs(by) < 3) return;
        _moved = true;
        double value = Math.Clamp(Math.Round(_start + Math.Round(by) * _step * (Shift ? 10 : 1), 2), Minimum, Maximum);
        if (value == _shown) return;
        Show(value);
        Report(value, false);
    }

    void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        bool click = _drags && !_moved;
        Grip.ReleasePointerCapture(e.Pointer);
        if (click) Box.Focus(FocusState.Pointer);
    }

    void OnLost(object sender, PointerRoutedEventArgs e)
    {
        if (_drags && _moved) Report(_shown, true);
        _drags = _moved = false;
    }
}
