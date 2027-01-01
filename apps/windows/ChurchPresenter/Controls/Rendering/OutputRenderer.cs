using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.UI;
using Windows.Graphics.DirectX;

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

    /// <summary>A preview draws as often as an output, while a person moves something in it.</summary>
    public bool IsQuick { get => _isQuick; set { if (_isQuick == value) return; _isQuick = value; _moved = true; _wake.Set(); } }
    volatile bool _isQuick;

    /// <summary>The bits of each color that go to the display, 8 or 10. The picture goes on without a stop.</summary>
    public int Bits { get => _bits; set { if (_bits == value) return; _bits = value; _moved = true; _wake.Set(); } }

    /// <summary>Seconds that each picture waits before it goes to the display.</summary>
    public double Delay { get => Volatile.Read(ref _delay); set { if (Delay == value) return; Volatile.Write(ref _delay, value); _wake.Set(); } }
    double _delay;

    /// <summary>
    /// For these seconds a movement has one more picture ready, because something can stop all threads of the app. What the operator
    /// shows in this time comes one picture later. Outside of it, nothing waits.
    /// </summary>
    public void GetAhead(double seconds) => Volatile.Write(ref _aheadTo, FrameClock.Now + seconds);
    double _aheadTo;
    /// <summary>It draws one picture after the other now.</summary>
    public bool Moves => _moves;
    volatile bool _moves;
    /// <summary>One more picture is ready now.</summary>
    internal bool IsAhead => _isAhead;
    volatile bool _isAhead;

    /// <summary>Does this work on the thread of the output, right after a picture. That is the moment with the most time before the next one.</summary>
    public void AfterPicture(Action work) { _after = work; _wake.Set(); }
    volatile Action? _after;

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
        using var late = new LatePictures(device);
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
                bool follows = !rest && chain.Wait(1000, FrameClock.Now < Volatile.Read(ref _aheadTo));
                if (rest) chain.Wait(1000);
                _isAhead = chain.IsAhead;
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
                    refreshes = Math.Clamp((int)Math.Round(hz / (_panel is null || _isQuick ? Rate : PreviewRate)), 1, 4);
                    beat = new Beat(length = refreshes / hz);
                    count?.Cut(length, chain.Bits);
                    follows = false;
                }
                // The time first and the plan after it: Show sets them the other way.
                var ask = _ask;
                // The turn first: a rest that comes between the two lines is seen in the next picture.
                int now = _turn;
                var plan = _plan;
                if (painter is null || now != turn) { painter?.Dispose(); painter = new PlanPainter(device, leaves: _panel is null ? ShaderSpeed.Leave : null, isPreview: _panel is not null); late.Clear(); (turn, drawn) = (now, null); }
                painter.IsDeep = chain.Bits > 8;
                double time = beat.Next(FrameClock.Now + (chain.IsAhead ? length : 0));
                if (plan is not null && !ReferenceEquals(plan, drawn)) painter.Set(drawn = plan, w, h);
                // While the new content still loads, this is not the picture that somebody waits for.
                bool hasAsk = ask is not null && plan is not null;
                double delay = Delay;
                LatePictures.Picture? old = null;
                if (delay > 0 && plan is not null)
                {
                    // A picture that stands still is painted once, and then the ones before it have their turn.
                    if (painter.Moves || late.IsEmpty)
                    {
                        var next = late.Take(w, h, chain.Bits > 8);
                        using (var into = next.CreateDrawingSession()) painter.Paint(into, time);
                        if (painter.IsLoading) hasAsk = false;
                        late.Add(next, time, hasAsk ? ask! with { From = ask.From + delay } : null);
                        if (hasAsk) Interlocked.CompareExchange(ref _ask, null, ask);
                    }
                    old = late.At(time - delay + length / 2);
                    ask = old?.Ask;
                }
                else late.Clear();
                using (var ds = chain.Draw())
                {
                    // A display that shows a picture already does not go black when the operator sets a delay.
                    if (delay <= 0 || plan is null || old is null && _shown == turn) painter.Paint(ds, time);
                    else if (old is null) ds.Clear(Colors.Black);
                    else { ds.Blend = CanvasBlend.Copy; ds.DrawImage(old.Image); }
                    if (corners is not null)
                    {
                        (ds.Transform, ds.Blend) = (Matrix3x2.Identity, CanvasBlend.Copy);
                        ds.FillGeometry(corners, Colors.Transparent);
                    }
                }
                chain.Present(refreshes);
                _frames++;
                if (old is null && (plan is null || painter.IsLoading || delay > 0)) ask = null;
                if (old is not null) old.Ask = null;
                else if (ask is not null) Interlocked.CompareExchange(ref _ask, null, ask);
                count?.Gave(chain.Presented, follows, ask);
                if (_after is { } work) { _after = null; work(); }
                rest = plan is null || !painter.Moves && !late.Waits;
                _moves = !rest;
                if (plan is not null && (old is not null || delay <= 0) && _shown != turn) { _shown = turn; _shows(); }
            }
        }
        finally { painter?.Dispose(); corners?.Dispose(); }
    }

    /// <summary>The finished pictures of an output with a delay, in the order in which they were painted.</summary>
    internal sealed partial class LatePictures(CanvasDevice device) : IDisposable
    {
        public sealed class Picture(CanvasRenderTarget image, double time) { public CanvasRenderTarget Image => image; public double Time => time; public PictureCount.Ask? Ask { get; set; } }

        readonly Queue<Picture> _next = new();
        readonly Stack<CanvasRenderTarget> _spare = new();
        Picture? _now;

        public bool IsEmpty => _now is null && _next.Count == 0;
        /// <summary>A picture still waits for its time.</summary>
        public bool Waits => _next.Count > 0;

        /// <summary>A picture to paint. All pictures get this size, so the ones of another size go away.</summary>
        public CanvasRenderTarget Take(int w, int h, bool deep)
        {
            var form = deep ? DirectXPixelFormat.R16G16B16A16UIntNormalized : DirectXPixelFormat.B8G8R8A8UIntNormalized;
            if ((_next.TryPeek(out var any) ? any : _now)?.Image is { } has && (has.SizeInPixels.Width != w || has.SizeInPixels.Height != h || has.Format != form)) Clear();
            return _spare.TryPop(out var spare) ? spare : new(device, w, h, 96, form, CanvasAlphaMode.Premultiplied);
        }

        public void Add(CanvasRenderTarget image, double time, PictureCount.Ask? ask) => _next.Enqueue(new(image, time) { Ask = ask });

        /// <summary>The newest picture from this time or before it, or null when there is none yet.</summary>
        public Picture? At(double time)
        {
            while (_next.TryPeek(out var p) && p.Time <= time)
            {
                if (_now is not null) _spare.Push(_now.Image);
                // A picture that never showed still answers for the one after it.
                p.Ask ??= _now?.Ask;
                _now = _next.Dequeue();
            }
            return _now;
        }

        public void Clear()
        {
            _now?.Image.Dispose();
            _now = null;
            while (_next.TryDequeue(out var p)) p.Image.Dispose();
            while (_spare.TryPop(out var s)) s.Dispose();
        }

        public void Dispose() => Clear();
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
