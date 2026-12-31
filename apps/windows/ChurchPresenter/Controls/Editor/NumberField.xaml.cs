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
    /// <summary>The box in the NumberBox, from the first time that it has the focus.</summary>
    TextBox? _input;

    public NumberField()
    {
        InitializeComponent();
        Box.NumberFormatter = new DecimalFormatter { IntegerDigits = 1, FractionDigits = 0, IsGrouped = false, NumberRounder = new IncrementNumberRounder { Increment = 0.01 } };
        Loaded += (_, _) => ForwardAutomation();
        Box.GotFocus += (_, e) => _input = e.OriginalSource as TextBox ?? _input;
        // LostFocus comes too late: a click on another object has selected it by then, and the number would go there.
        Box.LosingFocus += (_, _) => Commit();
    }

    public event Action<double, bool>? Changed;
    /// <summary>The user typed a change and not a value, such as "+10" or "*2". Without a handler, the field does it to the value that it shows.</summary>
    public event Action<Func<double, double>>? Stepped;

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

    /// <summary>Writes what the user typed and did not enter yet.</summary>
    public void Commit()
    {
        if (_input is not { } input || input.Text == Box.Text) return;
        if (StepOf(input.Text) is not { } by) { Box.Text = input.Text; return; }
        if (Stepped is { } step) step(v => Math.Clamp(Math.Round(by(v), 2), Minimum, Maximum));
        else if (!double.IsNaN(_shown)) { var value = Math.Clamp(Math.Round(by(_shown), 2), Minimum, Maximum); Show(value); Report(value, true); }
        input.Text = Box.Text;
    }

    /// <summary>What "+10", "+=10", "-=10", "*2" and "/2" do; null for other texts. "-10" is a value.</summary>
    internal static Func<double, double>? StepOf(string text)
    {
        text = text.Trim();
        var sign = new[] { "+=", "-=", "*=", "/=", "+", "*", "/" }.FirstOrDefault(text.StartsWith);
        if (sign is null || !double.TryParse(text[sign.Length..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var by) || !double.IsFinite(by)) return null;
        return sign[0] switch { '+' => v => v + by, '-' => v => v - by, '*' => v => v * by, _ => by == 0 ? null : v => v / by };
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
        bool typed = _input is { } input && input.Text != Box.Text;
        var held = Ui.HeldModifiers();
        // The box only knows its own letters. With nothing typed, the keys are for the step before.
        if (!typed && e.Key is VirtualKey.Z or VirtualKey.Y && held is VirtualKeyModifiers.Control or (VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift))
        {
            e.Handled = true;
            if (e.Key == VirtualKey.Z && held == VirtualKeyModifiers.Control) Data.UndoStack.Edit.Undo(); else Data.UndoStack.Edit.Redo();
            return;
        }
        if (e.Key == VirtualKey.Enter && typed && StepOf(_input!.Text) is not null) { e.Handled = true; Commit(); _input.SelectAll(); return; }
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
