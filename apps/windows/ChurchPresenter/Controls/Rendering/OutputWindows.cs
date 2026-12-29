using System.Runtime.InteropServices;
using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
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
/// other one. When the display is gone the window closes, and it opens again when that display is back. While a screen is off its
/// windows are hidden and black, and stay ready, because the operator expects the picture at once. The windows never take the
/// focus, so the keys always go to the operator's window. The windows have no XAML: an <see cref="OutputRenderer"/> draws each one,
/// and this class gives it a new plan when the live state changes.
/// </summary>
static class OutputWindows
{
    sealed record Open(Screen Screen, AppWindow Window, OutputRenderer Picture) { public required ScreenOutput Output { get; set; } public RectInt32 Bounds { get; set; } public bool Under { get; set; } public bool IsOn { get; set; }
        /// <summary>The time to measure until the window is on the display with its picture.</summary>
        public PictureCount.Ask? On { get; set; } }

    static readonly Dictionary<Guid, Open> _open = [];
    /// <summary>One builder for each picture: the displays of a wall show parts of the same plan, so their fades start together.</summary>
    static Dictionary<(string Screen, double Shape), PlanBuilder> _builders = [];
    /// <summary>The rehearsal windows that the operator closed. They stay closed until the screen goes off or the operator opens them.</summary>
    static readonly HashSet<Guid> _closed = [];
    static Window? _main;
    static bool _waiting;
    /// <summary>When the operator last used the mouse or the keys, and when the change that waits now came. On the clock of <see cref="Performance.Now"/>.</summary>
    static double _input = double.NaN, _asked = double.NaN;

    /// <summary>What came late on each output that is open now.</summary>
    public static IEnumerable<(Screen Screen, ScreenOutput Output, PictureCount Count)> Counts => _open.Values.Select(o => (o.Screen, o.Output, o.Picture.Count));

    /// <summary>Raised when an output came or went, or the test pattern changed.</summary>
    public static event Action? Changed;

    /// <summary>Shows the screens from now on. Requires: the operator's window is open, because nobody can turn off a screen without it.</summary>
    public static void Start(Window main)
    {
        _main = main;
        // Windows puts a white copy over the windows of a thread that is busy for 5 seconds. The outputs have their own threads.
        DisableProcessWindowsGhosting();
        VideoDeck.Start();
        LiveState.Current.OutputChanged += Later;
        LiveState.Current.Ticked += OnTick;
        SourceCatalog.Changed += Later;
        // The operator's window can move to the display of an output.
        main.AppWindow.Changed += (_, e) => { if (e.DidPositionChange) Later(); };
        // Buttons mark these events as handled. The key comes before its command, and the mouse says itself when it was.
        main.Content.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, e) => _input = Performance.Now is var now && now - e.GetCurrentPoint(null).Timestamp / 1e6 is var ago and >= 0 and < 1 ? now - ago : now), true);
        main.Content.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler((_, _) => _input = Performance.Now), true);
        Later();
        Performance.WindowOpened();
    }

    /// <summary>A page changes now, and the garbage collections after it stop all threads for a moment. What moves on the outputs goes on.</summary>
    public static void PageChanges() => GetAhead(1);
    /// <summary>All collections come within 0.9 seconds, or soon after the clean-up. Not longer, because a click shows one picture later in this time.</summary>
    static void GetAhead(double seconds) { foreach (var open in _open.Values.Where(o => o.IsOn)) open.Picture.GetAhead(seconds); }

    /// <summary>
    /// Cleans up the memory. That stops all threads, so an output with a movement says when. With several of them it is right for one only.
    /// </summary>
    public static void CleanUp()
    {
        GetAhead(0.5);
        if (_open.Values.Where(o => o.IsOn).MaxBy(o => o.Picture.Moves) is { } open) open.Picture.AfterPicture(GC.Collect); else GC.Collect();
    }

    /// <summary>Closes every output with the operator's window.</summary>
    public static void Stop()
    {
        LiveState.Current.OutputChanged -= Later;
        LiveState.Current.Ticked -= OnTick;
        SourceCatalog.Changed -= Later;
        _main = null;
        _pattern = null;
        var open = _open.Values.ToList();
        _open.Clear();
        foreach (var o in open) { o.Window.Hide(); o.Picture.Stop(() => { }); }
        // The app ends now, so nothing would come after the threads.
        foreach (var o in open) { o.Picture.Join(1000); o.Window.Destroy(); }
        _builders = [];
        VideoDeck.Stop();
    }

    /// <summary>The clock and the timers of a stage screen move with no other change.</summary>
    static void OnTick() { if (_open.Values.Any(o => o.IsOn && o.Screen.Group == ScreenGroup.Stage)) { Later(); _asked = double.NaN; } }

    public static OutputState StateOf(Screen s, ScreenOutput o) =>
        !s.IsEnabled ? OutputState.Off : o.IsMissing ? OutputState.Waits : _closed.Contains(o.Id) ? OutputState.Closed : OutputState.Shows;

    /// <summary>Opens a rehearsal window that the operator closed.</summary>
    public static void OpenAgain(ScreenOutput o) { _closed.Remove(o.Id); Later(); }

    /// <summary>Many changes come in one step, such as a macro. The windows follow once, after the last one.</summary>
    static void Later()
    {
        if (_waiting || App.Queue is not { } queue) return;
        _asked = Performance.Now;
        _waiting = queue.TryEnqueue(DispatcherQueuePriority.Normal, () => { _waiting = false; Sync(); });
    }

    /// <summary>
    /// The time to measure for the change that came now. A click or a key counts from that moment, when the change came at once after
    /// it. A change of a macro, of an agent or of a timer counts from the change.
    /// </summary>
    static PictureCount.Ask? TakeAsk(Timed? kind = null)
    {
        if (double.IsNaN(_asked)) return null;
        bool input = _asked - _input is >= 0 and < 0.25;
        return new(kind ?? (input ? Timed.Click : Timed.Command), input ? _input : _asked);
    }

    static void Sync()
    {
        if (_main is null) return;
        var live = LiveState.Current;
        bool changed = false;
        foreach (var s in live.Screens.Where(s => !s.IsEnabled)) foreach (var o in s.Outputs) changed |= _closed.Remove(o.Id);
        var want = live.Screens.SelectMany(s => s.Outputs.Where(o => StateOf(s, o) is OutputState.Shows or OutputState.Off && !o.IsMissing).Select(o => (Screen: s, Output: o))).ToDictionary(x => x.Output.Id);
        foreach (var (id, open) in _open.ToList())
            if (!want.TryGetValue(id, out var w) || w.Screen != open.Screen || w.Output.Display != open.Output.Display) { Close(id); changed = true; }
        var here = Displays.Of(_main.AppWindow);
        foreach (var (id, w) in want)
        {
            bool isNew = !_open.TryGetValue(id, out var open);
            if (isNew) { _open[id] = open = Make(w.Screen, w.Output); changed = true; }
            open!.Output = w.Output;
            if (open.Window.Title != TitleOf(w.Screen)) open.Window.Title = TitleOf(w.Screen);
            if (w.Output.Connected is { } display) Place(open, display, under: display == here);
            if (open.IsOn == w.Screen.IsEnabled) continue;
            open.IsOn = w.Screen.IsEnabled;
            changed = true;
            // The plan that comes now makes the picture, and the window comes with it.
            // A new output also makes its window and its device. That is not the time of the switch.
            if (open.IsOn) { open.On = isNew ? null : TakeAsk(Timed.On); continue; }
            open.On = null;
            open.Window.Hide();
            open.Picture.Rest();
            if (TakeAsk(Timed.Off) is { } off) Performance.Add(off.Kind, Performance.Now - off.From);
        }
        Measure();
        Draw(TakeAsk());
        (_asked, _input) = (double.NaN, double.NaN);
        if (changed) Changed?.Invoke();
    }

    /// <summary>The marks for slow shaders count the size of the screens. An output that is off has its size too, so the marks are right before it shows a picture.</summary>
    static void Measure() => ShaderSpeed.Outputs(_open.Values.Select(o => (o.Screen, o.Output, Size: o.Window.ClientSize)).Where(o => o.Size is { Width: > 0, Height: > 0 }).Select(o =>
        PlanPainter.SizeOf(PlanOf(o.Screen, o.Output, PlanBuilder.Blank(o.Screen, ShapeOf(o.Screen, o.Output, (double)o.Size.Width / o.Size.Height))), o.Size.Width, o.Size.Height)));

    /// <summary>Gives each output its plan.</summary>
    /// <param name="ask">The time to measure until the change is on the displays.</param>
    static void Draw(PictureCount.Ask? ask = null)
    {
        var now = LiveState.Current.Snapshot();
        var used = new Dictionary<(string, double), PlanBuilder>();
        var made = new Dictionary<(string, double), FramePlan>();
        foreach (var open in _open.Values.Where(o => o.IsOn))
        {
            var (s, o) = (open.Screen, open.Output);
            var size = open.Window.ClientSize;
            if (size.Width < 1 || size.Height < 1) continue; // Minimized.
            double shape = ShapeOf(s, o, (double)size.Width / size.Height);
            var key = (s.Key, shape);
            if (!made.TryGetValue(key, out var frame))
            {
                var builder = used[key] = _builders.GetValueOrDefault(key) ?? new PlanBuilder(XamlFonts.Measure, VideoDeck.On, null, VideoDeck.Clip);
                made[key] = frame = FrameOf(builder, now, s, o, shape);
            }
            open.Picture.Bits = o.Bits;
            open.Picture.Delay = o.DelayMs / 1000.0;
            // The first picture of an output also makes its device, so its time says nothing about a change.
            open.Picture.Show(PlanOf(s, o, frame), open.On is null && open.Picture.HasPicture ? ask : null);
        }
        _builders = used;
    }

    // The preview of an output uses the same three steps.

    /// <summary>The shape of the picture. A rehearsal window has its own; it shows the whole picture, so a wall gets bars above and below it.</summary>
    public static double ShapeOf(Screen s, ScreenOutput o, double window) => o.Kind != OutputKind.Window ? s.Slice(o).Shape : s.IsWall ? s.Shape : window;

    /// <summary>The show, or the test pattern when one covers the screen.</summary>
    public static FramePlan FrameOf(PlanBuilder builder, OutputSnapshot now, Screen s, ScreenOutput o, double shape) =>
        _pattern is { } p && p.Covers(s) ? builder.Build(p, s.Name, shape, s.IsWall ? "" : o.Connected?.Size ?? "") : builder.Build(now, s, shape);

    public static OutputPlan PlanOf(Screen s, ScreenOutput o, FramePlan frame) => new(frame, s.Slice(o), o.Kind == OutputKind.Window, s.Arrangement.Curve, o.Corners, o.Color, o.Key);

    static string TitleOf(Screen s) => $"{s.Name} - ChurchPresenter output";

    static Open Make(Screen s, ScreenOutput o)
    {
        var app = AppWindow.Create(OverlappedPresenter.Create());
        app.Title = TitleOf(s);
        var handle = Win32Interop.GetWindowFromWindowId(app.Id);
        if (o.Kind == OutputKind.Window)
        {
            double scale = GetDpiForWindow(handle) / 96.0;
            app.ResizeClient(new((int)(960 * scale), (int)(540 * scale)));
            app.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        }
        else Bare(app);
        app.Closing += (_, e) =>
        {
            // The picture must stop first, so the window does not close by itself. Nobody closes a display; the screen turns off.
            e.Cancel = true;
            if (o.Kind != OutputKind.Window || !_open.ContainsKey(o.Id)) return;
            Close(o.Id);
            _closed.Add(o.Id);
            Changed?.Invoke();
        };
        var queue = App.Queue!;
        // The window comes when it has a picture, so the audience never sees an empty one.
        var open = new Open(s, app, new OutputRenderer(handle, s.Name, () => queue.TryEnqueue(() => { if (_open.TryGetValue(o.Id, out var it) && it.Window == app) Appear(it); }))) { Output = o };
        app.Changed += (_, e) => { if (e.DidSizeChange && _open.GetValueOrDefault(o.Id) == open) { Fit(open); Measure(); Draw(); } };
        Fit(open);
        return open;
    }

    static void Fit(Open open) { var size = open.Window.ClientSize; if (size.Width > 0 && size.Height > 0) open.Picture.Resize(size.Width, size.Height); }

    static void Appear(Open open)
    {
        // The screen can be off again, or off and on.
        if (!open.IsOn || !open.Picture.HasPicture) return;
        // AppWindow.Show would put the frame of a bare window back, and the audience could see it for a moment.
        const int noActivate = 4;
        ShowWindow(Win32Interop.GetWindowFromWindowId(open.Window.Id), noActivate);
        if (open.Under) open.Window.MoveInZOrderBelow(_main!.AppWindow.Id);
        open.Picture.Appeared(open.On);
        open.On = null;
    }

    static void Close(Guid id)
    {
        if (!_open.Remove(id, out var open)) return;
        open.Window.Hide();
        var queue = App.Queue!;
        // A lambda: C#/WinRT cannot pass a delegate that points at a method of a Windows object.
        open.Picture.Stop(() => queue.TryEnqueue(() => open.Window.Destroy()));
    }

    /// <summary>
    /// Fills the display. The picture stays above the taskbar and other windows. On the display of the operator's window it goes
    /// below that window, or the operator could not reach the switch that turns it off.
    /// </summary>
    static void Place(Open open, Display display, bool under)
    {
        var app = open.Window;
        if (open.Bounds == display.Bounds && open.Under == under) return;
        (open.Bounds, open.Under) = (display.Bounds, under);
        ((OverlappedPresenter)app.Presenter).IsAlwaysOnTop = !under;
        // The first move can go to a display with another scale, and Windows then changes the size.
        app.MoveAndResize(display.Bounds);
        app.MoveAndResize(display.Bounds);
        // Also when the size stays: the display can have another refresh rate now.
        Fit(open);
        if (app.IsVisible && under) app.MoveInZOrderBelow(_main!.AppWindow.Id);
    }

    /// <summary>No frame, no rounded corners, no place in Alt+Tab, and a click does not take the focus from the operator's window.</summary>
    static void Bare(AppWindow app)
    {
        app.IsShownInSwitchers = false;
        var p = (OverlappedPresenter)app.Presenter;
        p.SetBorderAndTitleBar(false, false);
        (p.IsResizable, p.IsMaximizable, p.IsMinimizable, p.IsAlwaysOnTop) = (false, false, false, true);
        var handle = Win32Interop.GetWindowFromWindowId(app.Id);
        const int corners = 33, border = 34;
        int square = 1, none = unchecked((int)0xFFFFFFFE);
        DwmSetWindowAttribute(handle, corners, ref square, 4);
        DwmSetWindowAttribute(handle, border, ref none, 4);
        const int exStyle = -20;
        const nint noActivate = 0x08000000;
        SetWindowLongPtr(handle, exStyle, GetWindowLongPtr(handle, exStyle) | noActivate);
        // Without a border the presenter still leaves the old dialog frame, 3 pixels of light gray on each side. The audience would
        // see it. The presenter also puts it back when the style changes, so the window says that its picture has the whole size.
        SetWindowSubclass(handle, WholeSize, 1, 0);
        const uint keepAll = 0x0001 | 0x0002 | 0x0004 | 0x0010, frameChanged = 0x0020;
        SetWindowPos(handle, 0, 0, 0, 0, 0, keepAll | frameChanged);
    }

    delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr w, IntPtr l, nuint id, nuint data);
    // A field, so the garbage collector does not take it while Windows uses it.
    static readonly WindowProcedure WholeSize = (window, message, w, l, id, data) =>
    {
        const uint calculateSize = 0x0083, destroyed = 0x0082;
        if (message == calculateSize && w != 0) return 0;
        if (message == destroyed) RemoveWindowSubclass(window, WholeSize!, id);
        return DefSubclassProc(window, message, w, l);
    };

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
            VideoDeck.Sync(); // The clip of the sync pattern.
            Draw();
            Changed?.Invoke();
        }
    }

    // ---- Identify ----

    static readonly List<Window> _labels = [];

    /// <summary>Shows on every display its number, its name and its screen, for some seconds.</summary>
    /// <param name="use">What a display is for, when that is not in the settings yet.</param>
    public static async void Identify(Func<Display, string>? use = null)
    {
        if (_labels.Count > 0) return;
        foreach (var d in Displays.All)
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 4 };
            TextBlock Line(string t, double size) => new() { Text = t, FontSize = size, Foreground = new SolidColorBrush(Colors.White), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            text.Children.Add(Line(d.Number.ToString(), 96));
            text.Children.Add(Line($"{d.Name} · {d.Size}", 18));
            text.Children.Add(Line(use?.Invoke(d) ?? LiveState.Current.ScreenOn(d.Id)?.Name ?? "No screen", 24));
            var w = new Window { Title = $"Display {d.Number}", Content = new Grid { Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x20, 0x20, 0x20)), Children = { text } } };
            Bare(w.AppWindow);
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
    [DllImport("user32.dll")] static extern void DisableProcessWindowsGhosting();
    [DllImport("comctl32.dll")] static extern bool SetWindowSubclass(IntPtr window, WindowProcedure procedure, nuint id, nuint data);
    [DllImport("comctl32.dll")] static extern bool RemoveWindowSubclass(IntPtr window, WindowProcedure procedure, nuint id);
    [DllImport("comctl32.dll")] static extern IntPtr DefSubclassProc(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
