using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.UI;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Draws one output, or one preview in the app, on its own thread, with its own graphics device, at the speed of its own display. So a
/// busy operator window, a slow display or a heavy picture on another output does not stop this one. Before the first plan and while
/// it rests, it keeps the device and a black picture ready, so a screen comes on in a moment. Ensures: it reads only plans; when the graphics card goes
/// away, it makes everything again from the last plan. The methods return at once and work from every thread.
/// </summary>
sealed class OutputRenderer
{
    /// <summary>A display that is faster shows each picture for 2, 3 or 4 refreshes. More pictures would only cost graphics power.</summary>
    const double Rate = 60;
    /// <summary>A preview needs less. A display with 240 refreshes still shows 60, because Windows holds a picture for 4 at most.</summary>
    const double PreviewRate = 30;

    readonly IntPtr _window;
    readonly Thread _thread;
    readonly AutoResetEvent _wake = new(false);
    readonly Action _shows;
    readonly Action<IntPtr>? _panel;
    readonly double _radius;
    volatile OutputPlan? _plan;
    long _size;
    volatile float _scale = 1;
    volatile bool _stop, _moved;
    volatile int _bits = 8;
    volatile PictureCount.Ask? _ask;

    /// <summary>
    /// Requires: the window has no XAML and lives until the thread ended. Shows comes after the first picture is there, and again after
    /// each rest.
    /// </summary>
    /// <param name="panel">For a preview: gives each new swap chain to its panel, and must release the pointer. The window then only
    /// says which display it is on. A preview gets its turn after the outputs.</param>
    /// <param name="radius">For a preview: the round corners of its picture, in units of the panel. What is outside them is clear.</param>
    public OutputRenderer(IntPtr window, string name, Action shows, Action<IntPtr>? panel = null, double radius = 0)
    {
        (_window, _shows, _panel, _radius) = (window, shows, panel, radius);
        _thread = new Thread(Run) { Name = $"{(panel is null ? "Output" : "Preview")} {name}", IsBackground = true, Priority = panel is null ? ThreadPriority.Highest : ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <param name="ask">The time to measure until this plan is on the display.</param>
    public void Show(OutputPlan plan, PictureCount.Ask? ask = null) { if (plan.Equals(_plan)) return; _plan = plan; _ask = ask; _wake.Set(); }

    /// <summary>The window came on the display now, and this time ends with the next picture on it.</summary>
    public void Appeared(PictureCount.Ask? ask) { if (ask is null) return; _ask = ask; _wake.Set(); }

    /// <summary>Takes the picture away until the next plan. That one starts new, so nothing old fades out.</summary>
    public void Rest() { _plan = null; Interlocked.Increment(ref _turn); _wake.Set(); }
    /// <summary>Counts the rests. A picture belongs to the turn in which its thread drew it.</summary>
    volatile int _turn;
    volatile int _shown = -1;
    /// <summary>True when the window has a picture of now, and not black or a picture from before a rest.</summary>
    public bool HasPicture => _shown == _turn;

    /// <summary>The window has this size in pixels now, or it is on another display. Scale is the pixels in one unit of a panel.</summary>
    public void Resize(int width, int height, double scale = 1) { _scale = (float)scale; Interlocked.Exchange(ref _size, (long)width << 32 | (uint)height); _moved = true; _wake.Set(); }

    /// <summary>The bits of each color that go to the display, 8 or 10. The picture goes on without a stop.</summary>
    public int Bits { get => _bits; set { if (_bits == value) return; _bits = value; _moved = true; _wake.Set(); } }

    /// <summary>What came late. A preview does not count.</summary>
    public PictureCount Count { get; } = new();

    /// <summary>Ends the thread. The window can go away after Done, which runs on that thread.</summary>
    public void Stop(Action done) { _done = done; _stop = true; _wake.Set(); }
    volatile Action? _done;

    /// <summary>How many pictures it gave to the display.</summary>
    public int Frames => _frames;
    volatile int _frames;

    public void Join(int milliseconds) => _thread.Join(milliseconds);

    void Run()
    {
        int failed = 0;
        while (!_stop)
        {
            long from = Environment.TickCount64;
            try { Draw(); }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // The driver was updated, the card stopped or was taken out. Windows needs a moment before there is a device again.
                if (Environment.TickCount64 - from > 10_000) failed = 0;
                if (failed++ < 3) App.LogCrash($"{Thread.CurrentThread.Name} makes its device again", e);
                if (!_stop) _wake.WaitOne(Math.Min(2000, 100 * failed));
            }
        }
        _done?.Invoke();
    }

    /// <summary>Draws until the output stops or the device is lost.</summary>
    void Draw()
    {
        while (!_stop && Interlocked.Read(ref _size) == 0) _wake.WaitOne();
        if (_stop) return;
        // One device for each output: Win2D lets one thread at a time into a device, so a shared one would make every display wait.
        using var device = new CanvasDevice();
        var (w, h) = Size();
        using var chain = new WaitableSwapChain(device, _panel is null ? _window : 0, w, h, _radius > 0);
        _panel?.Invoke(chain.Share());
        PlanPainter? painter = null;
        var count = PictureCount.Here = _panel is null ? Count : null;
        double length = 1 / Rate;
        int turn = -1;
        OutputPlan? drawn = null;
        var beat = new Beat();
        int refreshes = 1;
        int bits = 8;
        bool rest = false;
        CanvasGeometry? corners = null;
        _moved = true;
        try
        {
            while (!_stop)
            {
                // Nothing moves: sleep until there is something new. One picture each second finds out if the device is lost.
                if (rest)
                {
                    // The last picture is on the display only now, and somebody waits for its time.
                    bool woke = count is { Waits: true } && _wake.WaitOne(50);
                    if (!woke) { if (count is { Waits: true }) count.Came(chain.LastShown(length)); _wake.WaitOne(1000); }
                }
                bool follows = !rest && chain.Wait(1000);
                if (rest) chain.Wait(1000);
                if (_stop) return;
                count?.Came(chain.LastShown(length));
                if (_moved)
                {
                    _moved = false;
                    (w, h) = Size();
                    if (w != chain.Width || h != chain.Height || bits != _bits) { chain.Resize(w, h, bits = _bits); drawn = null; }
                    if (_panel is not null) chain.Scale(_scale, _scale);
                    corners?.Dispose();
                    corners = _radius > 0 ? Corners(device, w, h, (float)(_radius * _scale)) : null;
                    double hz = Refresh(_window);
                    refreshes = Math.Clamp((int)Math.Round(hz / (_panel is null ? Rate : PreviewRate)), 1, 4);
                    beat = new Beat(length = refreshes / hz);
                    count?.Cut(length, chain.Bits);
                    follows = false;
                }
                // The time first and the plan after it: Show sets them the other way.
                var ask = _ask;
                // The turn first: a rest that comes between the two lines is seen in the next picture.
                int now = _turn;
                var plan = _plan;
                if (painter is null || now != turn) { painter?.Dispose(); painter = new PlanPainter(device, leaves: _panel is null ? ShaderSpeed.Leave : null); (turn, drawn) = (now, null); }
                painter.IsDeep = chain.Bits > 8;
                double time = beat.Next(FrameClock.Now);
                if (plan is not null && !ReferenceEquals(plan, drawn)) painter.Set(drawn = plan, w, h);
                using (var ds = chain.Draw())
                {
                    painter.Paint(ds, time);
                    if (corners is not null)
                    {
                        (ds.Transform, ds.Blend) = (Matrix3x2.Identity, CanvasBlend.Copy);
                        ds.FillGeometry(corners, Colors.Transparent);
                    }
                }
                chain.Present(refreshes);
                _frames++;
                // While the new content still loads, this is not the picture that somebody waits for.
                if (plan is null || painter.IsLoading) ask = null;
                if (ask is not null) Interlocked.CompareExchange(ref _ask, null, ask);
                count?.Gave(chain.Presented, follows, ask);
                rest = plan is null || !painter.Moves;
                if (plan is not null && _shown != turn) { _shown = turn; _shows(); }
            }
        }
        finally { painter?.Dispose(); corners?.Dispose(); }
    }

    /// <summary>What a rectangle with round corners leaves of the picture.</summary>
    static CanvasGeometry Corners(CanvasDevice device, int w, int h, float radius)
    {
        using var all = CanvasGeometry.CreateRectangle(device, 0, 0, w, h);
        using var round = CanvasGeometry.CreateRoundedRectangle(device, 0, 0, w, h, radius, radius);
        return all.CombineWith(round, Matrix3x2.Identity, CanvasGeometryCombine.Exclude);
    }

    (int, int) Size() { long s = Interlocked.Read(ref _size); return (Math.Max(1, (int)(s >> 32)), Math.Max(1, (int)s)); }

    /// <summary>
    /// The times at which the pictures come on the display. The thread wakes a little early or late, but the display does not, so
    /// what moves goes by this clock. It learns the real speed of the display, because the one that Windows gives can be a little off.
    /// </summary>
    struct Beat(double period)
    {
        readonly double _given = period;
        double _period = period, _at = double.NaN;

        /// <summary>The time at which the picture that is drawn now shows.</summary>
        public double Next(double now)
        {
            if (double.IsNaN(_at) || now - _at > 0.25) { _at = now; return _at + _period; }
            double steps = Math.Max(1, Math.Round((now - _at) / _period));
            _at += steps * _period;
            double off = now - _at;
            _at += off * 0.03;
            _period = Math.Clamp(_period + off * 0.0004, _given * 0.98, _given * 1.02);
            return _at + _period;
        }
    }

    // ---- Windows ----

    /// <summary>Refreshes in a second of the display that shows the window.</summary>
    static double Refresh(IntPtr window)
    {
        const uint nearest = 2;
        const int current = -1;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        var mode = new Mode { Size = (short)Marshal.SizeOf<Mode>() };
        return GetMonitorInfo(MonitorFromWindow(window, nearest), ref info) && EnumDisplaySettings(info.Device, current, ref mode) && mode.Frequency > 1 ? mode.Frequency : Rate;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo { public int Size; public Windows.Graphics.RectInt32 Monitor, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Mode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        public short Version, Driver, Size, Extra;
        public int Fields, X, Y, Orientation, Fixed;
        public short Color, Duplex, YResolution, TrueType, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public short LogPixels;
        public int Bits, Width, Height, Flags, Frequency, IcmMethod, IcmIntent, Media, Dither, Reserved1, Reserved2, PanWidth, PanHeight;
    }

    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref Mode found);
}
