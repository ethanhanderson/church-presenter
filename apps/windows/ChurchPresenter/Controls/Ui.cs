using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>
/// Small functions for x:Bind function syntax. The engine types stay free of XAML types, so the show-control panels
/// turn their data colors, flags and texts into brushes and visibility here.
/// </summary>
public static class Ui
{
    /// <summary>The first element of this type inside another one.</summary>
    internal static T? FindChild<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) return t;
            if (FindChild<T>(c) is { } found) return found;
        }
        return null;
    }

    /// <summary>
    /// A timer that calls this once, some time after its last start. For a control or a page: XAML knows this timer, so it goes away with
    /// them. A DispatcherQueueTimer holds its handler from outside, so a page that has one stays in memory forever, and then each garbage
    /// collection stops the outputs for longer.
    /// </summary>
    public static DispatcherTimer Pause(int ms, Action act)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); act(); };
        return t;
    }

    public static SolidColorBrush Brush(Color c) => new(c);
    /// <summary>With a capital letter at the start.</summary>
    public static string Sentence(string text) => text.Length == 0 ? "" : $"{char.ToUpper(text[0], System.Globalization.CultureInfo.CurrentCulture)}{text[1..]}";

    /// <summary>Tells when an element becomes at least this wide, and when it no longer is. The first size also counts.</summary>
    public static void WhenWide(FrameworkElement e, double least, Action<bool> put)
    {
        bool? was = null;
        e.SizeChanged += (_, _) =>
        {
            bool wide = e.ActualWidth >= least;
            if (wide == was) return;
            was = wide;
            put(wide);
        };
    }

    public static Visibility Vis(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility Hide(bool b) => b ? Visibility.Collapsed : Visibility.Visible;
    public static Visibility Lacks(string? s) => string.IsNullOrEmpty(s) ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility Has(string? s) => string.IsNullOrEmpty(s) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The color of a text such as "#1F2937". Black when it is something else.</summary>
    public static Color ParseColor(string hex)
    {
        hex = hex.TrimStart('#');
        return hex.Length == 6 && uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var v)
            ? Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v) : Microsoft.UI.Colors.Black;
    }

    static (ContentDialog Dialog, Task Closed)? _dialog;

    /// <summary>
    /// Shows a dialog. WinUI allows one at a time and throws for a second one, which a double click asks for. So a second one does not
    /// open and answers None. A question that cannot wait, such as before the app closes, closes the open dialog and takes its place.
    /// </summary>
    public static async Task<ContentDialogResult> AskAsync(this ContentDialog dialog, bool now = false)
    {
        while (_dialog is { } open)
        {
            if (!now) return ContentDialogResult.None;
            open.Dialog.Hide();
            await open.Closed;
        }
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dialog = (dialog, closed.Task);
        dialog.Opened += (_, _) => dialog.DispatcherQueue.Post(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => KeepFocus(dialog));
        try
        {
            // The menu that asks for a dialog fades out first. When it ends, it gives the focus to its button, and then no key reaches the dialog.
            for (int i = 0; i < 25 && VisualTreeHelper.GetOpenPopupsForXamlRoot(dialog.XamlRoot).Count > 0; i++) await Task.Delay(20);
            return await dialog.ShowAsync();
        }
        finally { _dialog = null; closed.SetResult(); }
    }

    /// <summary>
    /// Puts the focus in a dialog that does not have it, or Escape and Enter do nothing. A name that the dialog proposes is selected, so
    /// typing replaces it; the caret at the start says that the user did not type yet.
    /// </summary>
    static void KeepFocus(ContentDialog dialog)
    {
        if (_dialog?.Dialog != dialog || dialog.XamlRoot is null) return;
        var focused = FocusManager.GetFocusedElement(dialog.XamlRoot) as DependencyObject;
        for (var at = focused; at is not null; at = VisualTreeHelper.GetParent(at))
            if (at == dialog)
            {
                if (focused is TextBox { SelectionStart: 0, SelectionLength: 0, AcceptsReturn: false } box) box.SelectAll();
                return;
            }
        var first = FocusManager.FindFirstFocusableElement(dialog.Content as DependencyObject ?? dialog) as Control;
        first?.Focus(FocusState.Programmatic);
        (first as TextBox)?.SelectAll();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern short GetKeyState(int virtualKey);

    /// <summary>
    /// Whether a key is held, from the window's own input state. InputKeyboardSource.GetKeyStateForCurrentThread
    /// can miss Ctrl and Shift during a click in a desktop app, which took slides live on a Ctrl or Shift click.
    /// </summary>
    public static bool KeyHeld(Windows.System.VirtualKey key) => GetKeyState((int)key) < 0;
    /// <summary>The Ctrl, Alt and Shift keys that are down now.</summary>
    public static Windows.System.VirtualKeyModifiers HeldModifiers() => (KeyHeld(Windows.System.VirtualKey.Control) ? Windows.System.VirtualKeyModifiers.Control : 0)
        | (KeyHeld(Windows.System.VirtualKey.Menu) ? Windows.System.VirtualKeyModifiers.Menu : 0) | (KeyHeld(Windows.System.VirtualKey.Shift) ? Windows.System.VirtualKeyModifiers.Shift : 0);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();
    static object? _clicked;
    static long _clickedAt;
    /// <summary>
    /// True for the second click of a double click on the same thing. Many people double click everything. On a button that turns something
    /// on and off, the second click would take back the first one, and on a card it would play the start again.
    /// </summary>
    public static bool IsTwice(object target)
    {
        long now = Environment.TickCount64;
        bool twice = Equals(_clicked, target) && now - _clickedAt < GetDoubleClickTime();
        (_clicked, _clickedAt) = (target, now);
        return twice;
    }

    public static bool AltDown() => KeyHeld(Windows.System.VirtualKey.Menu);

    /// <summary>Ctrl or Shift: a click with either selects and never cues.</summary>
    public static bool SelectModifier() => KeyHeld(Windows.System.VirtualKey.Control) || KeyHeld(Windows.System.VirtualKey.Shift);
}
