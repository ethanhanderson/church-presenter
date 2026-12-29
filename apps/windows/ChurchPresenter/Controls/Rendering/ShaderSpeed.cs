using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.UI;
using WinRT;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>What the painter may do with a shader. Wait: nobody knows its speed yet. Stops: one picture takes so long that the graphics card can stop.</summary>
enum ShaderPace { Wait, Runs, Stops }

/// <summary>
/// Measures how long shaders take on the graphics card that draws the outputs. Windows restarts a card that works on one picture for
/// two seconds, and then every screen is dark for a moment. So code that is not of the app draws nowhere before it has a time here.
/// One thread with its own graphics device measures, with a low priority on the processor and on the card. It starts with 144 pixels,
/// and takes four times as many only when that needs at most <see cref="Step"/>. Ensures: a time stays, also in the Cache folder of
/// the library, until the code, the card or its driver changes. The methods return at once and work from every thread.
/// </summary>
static class ShaderSpeed
{
    /// <summary>Milliseconds that one picture of an output has.</summary>
    const double Frame = 1000 / 60.0;
    /// <summary>
    /// The part of them that shaders can take before they get a mark. The other layers need the rest. Also, the check uses small pictures, and
    /// code that reads far apart takes longer in a large one: Noisy Zoom has 15 ms here and 21 ms on a 4K output.
    /// </summary>
    const double Share = 0.85;
    /// <summary>Milliseconds that one draw may take on a screen. Windows stops the card after 2000. The rest is for a card that saves power or has other work.</summary>
    const double Longest = 250;
    /// <summary>Milliseconds that one draw of the check may take, so an output that waits for it is not late.</summary>
    const double Step = 4;
    /// <summary>The largest picture of a screen that the check looks at, in millions of pixels: 3840×2160.</summary>
    const double Largest = 8.2944;
    /// <summary>
    /// The picture that the marks are about, in millions of pixels: 1920×1080 for code that only makes light, and the size of the
    /// largest output for a filter, a transition, and code that works on what is below it. A shape has a third of that.
    /// </summary>
    internal static double Usual(CodeUse use) => !use.IsFull ? Least : Volatile.Read(ref _output) * (use.Code.Contains("Shape(", StringComparison.Ordinal) ? 1 / 3.0 : 1);
    const double Least = 2.0736;
    static double _output = Least;

    /// <summary>The sizes of the pictures of all outputs that are set up, also of those that are off now. The marks count the largest one.</summary>
    public static void Outputs(IEnumerable<(int W, int H)> sizes)
    {
        double size = Math.Min(sizes.Select(s => s.W * (double)s.H / 1e6).Append(Least).Max(), Largest);
        if (size == Volatile.Read(ref _output)) return;
        Volatile.Write(ref _output, size);
        Changed?.Invoke();
    }
    const int MostKept = 3000;

    /// <summary>Milliseconds for one million pixels: with the first values of the code, and with the values that take longest.</summary>
    sealed record Cost(double First, double Most);

    /// <summary>One code to measure, or that code with these values only.</summary>
    sealed record Job(string Code, ShaderValues? Values);

    static readonly ConcurrentDictionary<string, Cost> _costs = new();
    static readonly ConcurrentDictionary<(string Code, ShaderValues Values), double> _exact = new();
    /// <summary>What a picture waits for goes first. The marks of a gallery can come later.</summary>
    static readonly ConcurrentQueue<Job> _needed = new(), _marks = new();
    static readonly ConcurrentDictionary<(Job Job, bool Mark), bool> _asked = new();
    static readonly SemaphoreSlim _work = new(0);
    static Thread? _thread;

    /// <summary>There is a new time. It comes on the thread of the check.</summary>
    public static event Action? Changed;

    // ---- Questions ----

    /// <summary>Whether this code may draw a picture of this size now. The code of the app always may: the slowest one is far from the limit also on weak cards.</summary>
    public static ShaderPace Of(string code, ShaderValues values, int w, int h) => Of(code, values, w * (double)h / 1e6);

    static ShaderPace Of(string code, ShaderValues values, double size)
    {
        if (ShaderCatalog.IsKept(code)) return ShaderPace.Runs;
        if (!_costs.TryGetValue(code, out var cost)) { Ask(new(code, null)); return ShaderPace.Wait; }
        if (cost.Most * size <= Longest) return ShaderPace.Runs;
        // Slow with some values. What counts is the time with these ones.
        double ms = cost.First;
        values = values.Highest;
        if (values.Count > 0 && !_exact.TryGetValue((code, values), out ms)) { Ask(new(code, values)); return ShaderPace.Wait; }
        return ms * size <= Longest ? ShaderPace.Runs : ShaderPace.Stops;
    }

    /// <summary>Starts what a picture with this code needs, and returns whether all of it is there. Code with an error is ready too, because it draws nothing.</summary>
    public static bool IsReady(string code, ShaderValues values) =>
        ShaderCode.Compile(code) is { IsCompleted: true } made && (made is not { IsCompletedSuccessfully: true, Result.Code: not null } || Of(code, values, Largest) != ShaderPace.Wait);

    /// <summary>
    /// What a person must know about the speed of these codes together, or null when they are fast enough or have no time yet. A code
    /// without a time gets one soon, and then Changed comes.
    /// </summary>
    public static string? Note(IEnumerable<CodeUse> uses)
    {
        double ms = 0;
        foreach (var use in uses)
        {
            var code = use.Code;
            if (_costs.TryGetValue(code, out var cost))
            {
                double one = cost.First * Usual(use);
                if (one > Longest && !ShaderCatalog.IsKept(code)) return "Much too slow for this graphics card. The screens leave it out, because it could stop the graphics card.";
                ms += one;
            }
            else Ask(new(code, null), mark: true);
        }
        return ms <= Frame * Share ? null : $"Slow on this graphics card: it takes {ms.ToString("0", CultureInfo.CurrentCulture)} ms, and a smooth picture has {Frame.ToString("0", CultureInfo.CurrentCulture)} ms for everything.";
    }

    /// <summary>The same as Note, after the times are there. A check that takes too long gives no note.</summary>
    public static async Task<string?> NoteAsync(IEnumerable<CodeUse> uses)
    {
        var all = uses.Distinct().ToList();
        foreach (var use in all) if (!_costs.ContainsKey(use.Code)) Ask(new(use.Code, null));
        for (int i = 0; i < 500 && all.Exists(u => !_costs.ContainsKey(u.Code)); i++) await Task.Delay(10);
        return Note(all);
    }

    /// <param name="mark">No picture waits for it. A code that waits for its mark can still be needed, and then it is in both queues.</param>
    static void Ask(Job job, bool mark = false)
    {
        if (!_asked.TryAdd((job, mark), true)) return;
        (mark ? _marks : _needed).Enqueue(job);
        _work.Release();
        if (_thread is not null) return;
        var thread = new Thread(Run) { Name = "Shader speed", IsBackground = true, Priority = ThreadPriority.BelowNormal };
        if (Interlocked.CompareExchange(ref _thread, thread, null) is null) thread.Start();
    }

    // ---- What the screens do not show ----

    /// <summary>An output left this code out. It comes on the thread of the output, each time that it makes a picture without the code.</summary>
    public static event Action<string>? LeftOut;
    public static void Leave(string code) => LeftOut?.Invoke(code);

    // ---- The check ----

    static void Run()
    {
        Job? open = null;
        int failed = 0;
        while (true)
        {
            if (open is null) { _work.Wait(); if (Next() is not { } first) continue; open = first; }
            try
            {
                // The outputs use the first graphics card too: CanvasDevice takes it when nobody names another one.
                using var device = new CanvasDevice();
                using var clock = new GpuClock(device);
                if (_card != clock.Card) { _costs.Clear(); _exact.Clear(); (_card, _stored, _from) = (clock.Card, [], ""); }
                do
                {
                    Load();
                    Measure(device, clock, open);
                    Done(open);
                    (open, failed) = (null, 0);
                    if (_needed.IsEmpty) Thread.Sleep(_marks.IsEmpty ? 0 : 10);
                    if (_work.CurrentCount == 0) Write();
                }
                while (_work.Wait(5000) && (open = Next()) is not null);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                App.LogCrash("The speed check makes its device again", e);
                // The card stopped, for this code or for another reason. The second time this code gets the blame, and does not run in this session.
                if (open is not null && ++failed > 1) { Keep(open, new(1e6, 1e6)); Done(open); (open, failed) = (null, 0); }
                Thread.Sleep(200);
            }
        }
    }

    static void Done(Job job)
    {
        _asked.TryRemove((job, false), out _);
        _asked.TryRemove((job, true), out _);
        Changed?.Invoke();
    }

    static Job? Next() => _needed.TryDequeue(out var job) || _marks.TryDequeue(out job) ? job : null;

    static void Keep(Job job, Cost cost)
    {
        if (job.Values is { } values) { if (_exact.Count > MostKept) _exact.Clear(); _exact[(job.Code, values)] = cost.First; }
        else { if (_costs.Count > MostKept) _costs.Clear(); _costs[job.Code] = cost; }
    }

    static void Measure(CanvasDevice device, GpuClock clock, Job job)
    {
        var (code, values) = job;
        if (values is null ? _costs.ContainsKey(code) : _exact.ContainsKey((code, values))) return;
        if (ShaderCode.Compile(code).GetAwaiter().GetResult() is not { Code: { } made } program) { Keep(job, new(0, 0)); return; }
        var key = Convert.ToHexStringLower(SHA256.HashData([.. Encoding.UTF8.GetBytes(code), .. made, .. program.First?.Code ?? []]).AsSpan(0, 12));
        if (values is null && _stored.TryGetValue(key, out var known) && known is [var a, var b]) { Keep(job, new(a, b)); return; }
        using var painter = new PlanPainter(device);
        double first = Time(values ?? ShaderValues.None), most = first;
        // The code of the app has ranges that are good on every card.
        if (values is null && !ShaderCatalog.IsKept(code)) foreach (var v in Extremes(code)) most = Math.Max(most, Time(v));
        Keep(job, new(first, most));
        if (values is null) { _stored[key] = [Math.Round(first, 4), Math.Round(most, 4)]; _changed = true; }

        double Time(ShaderValues v)
        {
            for (int w = 16; ; w *= 2)
            {
                int h = w * 9 / 16;
                using var trial = painter.Try(program, code, v, w, h);
                double ms = clock.Time(trial.Run);
                // A card that rests is slow at first, and other work can come between. The shortest time is the right one.
                long since = Environment.TickCount64;
                for (int i = 0; i < 40 && Environment.TickCount64 - since < 250 && (ms * 4 > Step || w >= 2048 && i < 2); i++) ms = Math.Min(ms, clock.Time(trial.Run));
                if (ms * 4 > Step || w >= 2048) return ms / (w * h / 1e6);
            }
        }
    }

    /// <summary>The values that can take longest: all numbers at one end, and each word of a choice.</summary>
    static IEnumerable<ShaderValues> Extremes(string code)
    {
        var inputs = ShaderCode.InputsOf(code).Where(i => i.Kind != InputKind.Color).ToList();
        if (inputs.Count == 0) yield break;
        ShaderValues At(bool high) => new(inputs.Where(i => i.Kind != InputKind.Choice).Select(i => KeyValuePair.Create(i.Name, i.Kind == InputKind.Switch ? high ? "true" : "false" : (high ? i.Max : i.Min).ToString("R", CultureInfo.InvariantCulture))));
        yield return At(false);
        yield return At(true);
        foreach (var (input, word) in inputs.Where(i => i.Kind == InputKind.Choice).SelectMany(i => i.Choices!.Where(c => c != i.Default).Select(c => (i, c))).Take(8)) yield return At(true).With(input.Name, word);
    }

    // ---- The file ----

    /// <summary>The times of this card, by a hash of the code.</summary>
    static Dictionary<string, double[]> _stored = [];
    static bool _changed;
    /// <summary>The card of the times, and the file that they came from.</summary>
    static string _card = "", _from = "";

    /// <summary>The first pictures ask before the library is open. So the file is read when its place is known, and always before a write.</summary>
    static void Load()
    {
        var file = FileNow;
        if (file == _from) return;
        _from = file;
        foreach (var (key, time) in All(file).GetValueOrDefault(_card) ?? []) _stored[key] = time;
    }

    // In a folder of its own, because the app deletes each file of the Cache folder itself that is no still of the media.
    static string FileNow => AppLibrary.Store is { } store ? Path.Combine(store.Paths.Cache, "Shaders", "speed.json") : "";

    static Dictionary<string, Dictionary<string, double[]>> All(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, double[]>>>(File.ReadAllText(file)) ?? [] : []; }
        // The file can be deleted or broken at any time. The check then measures again.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    static void Write()
    {
        Load();
        var file = _from;
        if (!_changed || file.Length == 0) return;
        var all = All(file);
        // Each text that somebody typed has a time, so a file that got long starts again.
        all[_card] = _stored.Count > MostKept ? [] : _stored;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file + ".new", JsonSerializer.Serialize(all));
            File.Move(file + ".new", file, true);
            _changed = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Measures on the graphics card itself, so the wait for the card and the work of the processor do not count. Requires: one thread.</summary>
sealed unsafe class GpuClock : IDisposable
{
    readonly CanvasDevice _device;
    readonly nint _context, _whole, _from, _to;

    /// <summary>The name of the graphics card and the version of its driver.</summary>
    public string Card { get; }

    public GpuClock(CanvasDevice device)
    {
        _device = device;
        nint access = Query(((IWinRTObject)device).NativeObject.ThisPtr, new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1")), d3d = 0, dxgi = 0, adapter = 0;
        try
        {
            Guid id = new("DB6F6DDB-AC77-4E88-8253-819DF9BBF140");
            Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Method(access, 3))(access, &id, &d3d));
            dxgi = Query(d3d, new("54EC77FA-1377-44E6-8C32-88FD5F44C84C"));
            // The outputs go before the check, as before the previews.
            Check(((delegate* unmanaged[Stdcall]<nint, int, int>)Method(dxgi, 10))(dxgi, -7));
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(dxgi, 7))(dxgi, &adapter));
            byte* about = stackalloc byte[320];
            Check(((delegate* unmanaged[Stdcall]<nint, byte*, int>)Method(adapter, 8))(adapter, about));
            long driver = 0;
            Guid of = new("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
            _ = ((delegate* unmanaged[Stdcall]<nint, Guid*, long*, int>)Method(adapter, 9))(adapter, &of, &driver);
            Card = $"{new string((char*)about)} {driver >> 48}.{driver >> 32 & 0xFFFF}.{driver >> 16 & 0xFFFF}.{driver & 0xFFFF}";
            nint context;
            ((delegate* unmanaged[Stdcall]<nint, nint*, void>)Method(d3d, 40))(d3d, &context);
            _context = context;
            (_whole, _from, _to) = (Ask(d3d, 3), Ask(d3d, 2), Ask(d3d, 2));
        }
        finally { foreach (var p in new[] { access, d3d, dxgi, adapter }) if (p != 0) Marshal.Release(p); }
    }

    /// <summary>Milliseconds that the card works on what this draws.</summary>
    public double Time(Action draw)
    {
        ulong* about = stackalloc ulong[2];
        for (int i = 0; ; i++)
        {
            using (_device.Lock()) { Call(27, _whole); Call(28, _from); }
            draw();
            using (_device.Lock()) { Call(28, _to); Call(28, _whole); }
            ulong from, to;
            Get(_whole, about, 16);
            Get(_from, &from, 8);
            Get(_to, &to, 8);
            // The card changed its speed in the middle, so the two numbers do not belong together.
            if ((int)about[1] == 0 || i >= 5) return Math.Max(0, to - (double)from) * 1000 / about[0];
        }
    }

    void Call(int method, nint query) => ((delegate* unmanaged[Stdcall]<nint, nint, void>)Method(_context, method))(_context, query);

    void Get(nint query, void* data, uint size)
    {
        long since = Environment.TickCount64;
        while (true)
        {
            int result;
            using (_device.Lock()) result = ((delegate* unmanaged[Stdcall]<nint, nint, void*, uint, uint, int>)Method(_context, 29))(_context, query, data, size, 0);
            if (result == 0) return;
            Check(result);
            if (Environment.TickCount64 - since > 10_000) throw new TimeoutException("The graphics card does not answer.");
            Thread.Sleep(0);
        }
    }

    static nint Ask(nint d3d, int kind)
    {
        int* what = stackalloc int[2] { kind, 0 };
        nint query;
        Check(((delegate* unmanaged[Stdcall]<nint, int*, nint*, int>)Method(d3d, 24))(d3d, what, &query));
        return query;
    }

    static nint Method(nint on, int at) => (*(nint**)on)[at];
    static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    static nint Query(nint from, Guid id) { Check(Marshal.QueryInterface(from, in id, out var p)); return p; }

    public void Dispose() { foreach (var p in new[] { _whole, _from, _to, _context }) Marshal.Release(p); }
}

sealed partial class PlanPainter
{
    /// <summary>Code on a picture of its own, as an effect or a transition uses it: also the blurred pictures and the last frame that it asks for.</summary>
    public Trial Try(ShaderCode.Program program, string code, ShaderValues values, int w, int h) => new(this, program, code, values, w, h);

    public sealed partial class Trial : IDisposable
    {
        readonly PlanPainter _painter;
        readonly CanvasRenderTarget _picture;
        readonly Runner _runner;

        public Trial(PlanPainter painter, ShaderCode.Program program, string code, ShaderValues values, int w, int h)
        {
            _painter = painter;
            _picture = painter.Target(w, h);
            using (var ds = _picture.CreateDrawingSession())
            {
                using var colors = new CanvasLinearGradientBrush(_picture, Colors.Orange, Colors.MidnightBlue) { EndPoint = new(w, h) };
                ds.FillRectangle(_picture.Bounds, colors);
                ds.FillCircle(w * 0.4f, h * 0.5f, h * 0.3f, Colors.White);
            }
            _runner = new(program, code, values, w, h, new(0.05, 0.05, 0.9, 0.9), h / 1080.0, true, new(ShapeForm.Star, 5, 0.5, 20, 12));
        }

        public void Run()
        {
            var soft = _painter.SoftFor(_runner, ShaderCode.Reads.Soft, _picture, 10, _picture, 0.5);
            var softTo = _painter.SoftFor(_runner, ShaderCode.Reads.SoftSecond, _picture, 10, _picture, 0.5);
            var made = _painter.Take((int)_picture.SizeInPixels.Width, (int)_picture.SizeInPixels.Height, _runner.Has(ShaderCode.Reads.Past));
            _runner.Run(made, new(_picture, _picture, soft, softTo, _runner.Has(ShaderCode.Reads.Past) ? _picture : null, 1 / 60.0), 10, 0.5);
            _painter.Give(soft);
            _painter.Give(softTo);
            _painter.Give(made);
        }

        public void Dispose() { _runner.Dispose(); _picture.Dispose(); _painter.Tidy(); }
    }
}
