using System.Runtime.InteropServices;
using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace ChurchPresenter.Controls.Rendering;

public enum OutputState
{
    /// <summary>The picture is on the display or in the window.</summary>
    Shows,
    /// <summary>The screen is off.</summary>
    Off,
    /// <summary>The display is not connected. The picture comes when the display does.</summary>
    Waits,
    /// <summary>The operator closed the rehearsal window.</summary>
    Closed,
}

/// <summary>
/// The windows that carry the screens. Ensures: each output of a screen that is on has one window, on its own display and on no
/// other one. When the display is gone the window closes, and it opens again when that display is back. The windows never take the
/// focus, so the keys always go to the operator's window. A GPU compositor changes only what is in <see cref="OutputPane"/>.
/// </summary>
static class OutputWindows
{
    sealed record Open(Screen Screen, Window Window, OutputPane Pane) { public required ScreenOutput Output { get; set; } public RectInt32 Bounds { get; set; } public bool Under { get; set; } }

    static readonly Dictionary<Guid, Open> _open = [];
    /// <summary>The rehearsal windows that the operator closed. They stay closed until the screen goes off or the operator opens them.</summary>
    static readonly HashSet<Guid> _closed = [];
    static Window? _main;
    static bool _waiting;

    /// <summary>Raised when a window opened or closed, or the test pattern changed.</summary>
    public static event Action? Changed;

    /// <summary>Shows the screens from now on. Requires: the operator's window is open, because nobody can turn off a screen without it.</summary>
    public static void Start(Window main)
    {
        _main = main;
        LiveState.Current.OutputChanged += Later;
        // The operator's window can move to the display of an output.
        main.AppWindow.Changed += (_, e) => { if (e.DidPositionChange) Later(); };
        Later();
    }

    /// <summary>Closes every output with the operator's window.</summary>
    public static void Stop()
    {
        LiveState.Current.OutputChanged -= Later;
        _main = null;
        _pattern = null;
        foreach (var id in _open.Keys.ToList()) Close(id);
    }

    public static OutputState StateOf(Screen s, ScreenOutput o) =>
        !s.IsEnabled ? OutputState.Off : o.IsMissing ? OutputState.Waits : _closed.Contains(o.Id) ? OutputState.Closed : OutputState.Shows;

    /// <summary>Opens a rehearsal window that the operator closed.</summary>
    public static void OpenAgain(ScreenOutput o) { _closed.Remove(o.Id); Later(); }

    /// <summary>Many changes come in one step, such as a macro. The windows follow once, after the last one.</summary>
    static void Later()
    {
        if (_waiting || App.Queue is not { } queue) return;
        _waiting = queue.TryEnqueue(DispatcherQueuePriority.Normal, () => { _waiting = false; Sync(); });
    }

    static void Sync()
    {
        if (_main is null) return;
        var live = LiveState.Current;
        bool changed = false;
        foreach (var s in live.Screens.Where(s => !s.IsEnabled)) foreach (var o in s.Outputs) changed |= _closed.Remove(o.Id);
        var want = live.Screens.SelectMany(s => s.Outputs.Where(o => StateOf(s, o) == OutputState.Shows).Select(o => (Screen: s, Output: o))).ToDictionary(x => x.Output.Id);
        foreach (var (id, open) in _open.ToList())
            if (!want.TryGetValue(id, out var w) || w.Screen != open.Screen || w.Output.Display != open.Output.Display) { Close(id); changed = true; }
        var here = Displays.Of(_main.AppWindow);
        foreach (var (id, w) in want)
        {
            if (!_open.TryGetValue(id, out var open)) { _open[id] = open = Make(w.Screen, w.Output); changed = true; }
            open.Output = w.Output;
            open.Pane.Show(w.Screen, w.Output, _pattern);
            if (open.Window.Title != TitleOf(w.Screen)) open.Window.Title = TitleOf(w.Screen);
            if (w.Output.Connected is { } display) Place(open, display, under: display == here);
        }
        if (changed) Changed?.Invoke();
    }

    static string TitleOf(Screen s) => $"{s.Name} - ChurchPresenter output";

    static Open Make(Screen s, ScreenOutput o)
    {
        var pane = new OutputPane();
        AutomationProperties.SetName(pane, s.Name);
        var window = new Window { Title = TitleOf(s), Content = pane };
        var app = window.AppWindow;
        if (o.Kind == OutputKind.Window)
        {
            double scale = GetDpiForWindow(Win32Interop.GetWindowFromWindowId(app.Id)) / 96.0;
            app.ResizeClient(new((int)(960 * scale), (int)(540 * scale)));
            window.Closed += (_, _) =>
            {
                // Close() below takes the window out of the list first, so this is the operator.
                if (!_open.Remove(o.Id)) return;
                _closed.Add(o.Id);
                Changed?.Invoke();
            };
            app.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
            app.Show(false);
        }
        else Bare(window);
        return new(s, window, pane) { Output = o };
    }

    static void Close(Guid id) { if (_open.Remove(id, out var open)) open.Window.Close(); }

    /// <summary>
    /// Fills the display. The picture stays above the taskbar and other windows. On the display of the operator's window it goes
    /// below that window, or the operator could not reach the switch that turns it off.
    /// </summary>
    static void Place(Open open, Display display, bool under)
    {
        var app = open.Window.AppWindow;
        bool shown = app.IsVisible;
        if (shown && open.Bounds == display.Bounds && open.Under == under) return;
        (open.Bounds, open.Under) = (display.Bounds, under);
        ((OverlappedPresenter)app.Presenter).IsAlwaysOnTop = !under;
        // The first move can go to a display with another scale, and Windows then changes the size.
        app.MoveAndResize(display.Bounds);
        app.MoveAndResize(display.Bounds);
        if (!shown) app.Show(false);
        if (under) app.MoveInZOrderBelow(_main!.AppWindow.Id);
    }

    /// <summary>No frame, no rounded corners, no place in Alt+Tab, and a click does not take the focus from the operator's window.</summary>
    static void Bare(Window window)
    {
        var app = window.AppWindow;
        app.IsShownInSwitchers = false;
        var p = (OverlappedPresenter)app.Presenter;
        p.SetBorderAndTitleBar(false, false);
        (p.IsResizable, p.IsMaximizable, p.IsMinimizable, p.IsAlwaysOnTop) = (false, false, false, true);
        var handle = Win32Interop.GetWindowFromWindowId(app.Id);
        const int style = -16, exStyle = -20, noActivate = 0x08000000, corners = 33, border = 34;
        // Without a border the presenter still leaves the old dialog frame, 3 pixels of light gray on each side. The audience would see it.
        const nint frame = 0x00C00000 | 0x00040000, exFrame = 0x00000001 | 0x00000100 | 0x00000200 | 0x00020000;
        SetWindowLongPtr(handle, style, GetWindowLongPtr(handle, style) & ~frame);
        SetWindowLongPtr(handle, exStyle, GetWindowLongPtr(handle, exStyle) & ~exFrame | noActivate);
        const uint keepAll = 0x0001 | 0x0002 | 0x0004 | 0x0010, frameChanged = 0x0020;
        SetWindowPos(handle, 0, 0, 0, 0, 0, keepAll | frameChanged);
        int square = 1, none = unchecked((int)0xFFFFFFFE);
        DwmSetWindowAttribute(handle, corners, ref square, 4);
        DwmSetWindowAttribute(handle, border, ref none, 4);
    }

    // ---- Test pattern ----

    static TestPattern? _pattern;
    /// <summary>What covers the outputs now to set up a projector; null shows the show. It is never saved.</summary>
    public static TestPattern? Pattern
    {
        get => _pattern;
        set
        {
            if (_pattern == value) return;
            _pattern = value;
            foreach (var o in _open.Values) o.Pane.Show(o.Screen, o.Output, value);
            Changed?.Invoke();
        }
    }

    // ---- Identify ----

    static readonly List<Window> _labels = [];

    /// <summary>Shows on every display its number, its name and its screen, for some seconds.</summary>
    public static async void Identify()
    {
        if (_labels.Count > 0) return;
        foreach (var d in Displays.All)
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 4 };
            TextBlock Line(string t, double size) => new() { Text = t, FontSize = size, Foreground = new SolidColorBrush(Colors.White), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            text.Children.Add(Line(d.Number.ToString(), 96));
            text.Children.Add(Line($"{d.Name} · {d.Size}", 18));
            text.Children.Add(Line(LiveState.Current.ScreenOn(d.Id)?.Name ?? "No screen", 24));
            var w = new Window { Title = $"Display {d.Number}", Content = new Grid { Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x20, 0x20, 0x20)), Children = { text } } };
            Bare(w);
            int width = Math.Min(d.Bounds.Width / 3, d.Bounds.Height), height = width * 5 / 8;
            var box = new RectInt32(d.Bounds.X + width / 10, d.Bounds.Y + d.Bounds.Height - height - width / 10, width, height);
            w.AppWindow.MoveAndResize(box);
            w.AppWindow.MoveAndResize(box);
            w.AppWindow.Show(false);
            _labels.Add(w);
        }
        await Task.Delay(4000);
        foreach (var w in _labels) w.Close();
        _labels.Clear();
    }

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int wide, int high, uint flags);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
