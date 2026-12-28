using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>
/// Small functions for x:Bind function syntax. The engine types stay free of XAML types, so the show-control panels
/// turn their data colors, flags and texts into brushes and visibility here.
/// </summary>
public static class Ui
{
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

    /// <summary>Ctrl or Shift: a click with either selects and never cues.</summary>
    public static bool SelectModifier() => KeyHeld(Windows.System.VirtualKey.Control) || KeyHeld(Windows.System.VirtualKey.Shift);
}
