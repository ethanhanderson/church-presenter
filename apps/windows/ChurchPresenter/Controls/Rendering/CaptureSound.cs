using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// The samples of one source on the clock of the app. A device has a clock of its own, and a source that is silent sends nothing, so a
/// sample is found by its time and not by its number. Ensures: a small drift of the clocks is not heard, and a gap is silent. It holds no
/// device and reads no clock, so a test can run hours of it at once. One thread uses it.
/// </summary>
sealed class SoundLine(int rate, int channels)
{
    /// <summary>In seconds: the sound that it keeps, and the step in time after which it is another place and no drift.</summary>
    const double Keeps = 4, Far = 0.05;

    readonly float[] _ring = new float[(int)(rate * Keeps) * 2];
    long _written;
    /// <summary>The time of the sample number 0.</summary>
    double _zero = double.NaN;
    int Room => _ring.Length / 2;

    /// <param name="end">The time at the end of the last sample.</param>
    public void Write(ReadOnlySpan<float> samples, double end)
    {
        int count = samples.Length / channels;
        double zero = end - (_written + count) / (double)rate, off = zero - _zero;
        if (double.IsNaN(_zero)) _zero = zero;
        else if (Math.Abs(off) < Far) _zero += off * 0.01;
        // The source was silent, and sent nothing. What it left out is silence.
        else if (off > 0) for (long gap = Math.Min(Room, (long)(off * rate)); gap > 0; gap--) Put(0, 0);
        if (Math.Abs(end - (_written + count) / (double)rate - _zero) >= Far) _zero = end - (_written + count) / (double)rate;
        for (int i = 0; i < count; i++) Put(samples[i * channels], samples[i * channels + channels - 1]);
    }

    void Put(float left, float right)
    {
        int at = (int)(_written++ % Room) * 2;
        (_ring[at], _ring[at + 1]) = (left, right);
    }

    /// <summary>Adds this part of the sound, from one time to another, to samples with left and right in turn. The level goes from one value to the other, so nobody hears a click.</summary>
    public void Mix(Span<float> to, double from, double until, float level, float then)
    {
        if (double.IsNaN(_zero)) return;
        int count = to.Length / 2;
        // The place at the end of a block is the place at the start of the next one, so a drift bends the sound and does not cut it.
        double at = (from - _zero) * rate, end = (until - _zero) * rate;
        if (Math.Abs(_place - at) < rate * 0.02) at = _place;
        double step = (end - at) / count;
        for (int i = 0; i < count; i++, at += step)
        {
            long n = (long)Math.Floor(at);
            if (n < 1 || n + 2 >= _written || n - 1 < _written - Room) continue;
            float t = (float)(at - n), loud = level + (then - level) * i / count;
            for (int side = 0; side < 2; side++)
            {
                float a = At(n - 1, side), b = At(n, side), c = At(n + 1, side), d = At(n + 2, side);
                // A curve through four samples. A straight line would take the high tones away.
                to[i * 2 + side] += loud * (b + t / 2 * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a))));
            }
        }
        _place = end;
    }
    double _place = double.NaN;

    float At(long n, int side) => _ring[(int)(n % Room) * 2 + side];
}

/// <summary>A source of a capture: how it opens, how loud it is and how much later it comes, in seconds. Less than 0 is earlier. The UI thread can change both while it runs.</summary>
sealed class CapturedSound(string name, Func<ILiveSource> open)
{
    public string Name => name;
    public Func<ILiveSource> Open => open;
    double _level = 1, _delay;
    public double Level { get => Volatile.Read(ref _level); set => Volatile.Write(ref _level, value); }
    public double Delay { get => Volatile.Read(ref _delay); set => Volatile.Write(ref _delay, value); }
}

/// <summary>
/// The sound of a capture: its sources together, on the clock of the pictures. Ensures: a source that does not open or that stops is silent,
/// and the capture goes on; the app tries the source again. One thread makes, uses and disposes it.
/// </summary>
sealed class CaptureSound(IReadOnlyList<CapturedSound> sources) : IDisposable
{
    /// <summary>In seconds: what a device needs until its sound is surely here, and the time until the next try.</summary>
    const double Comes = 0.2, Again = 3;

    /// <summary>Seconds after which the sound of a moment is surely here.</summary>
    public double Late => Comes + Math.Max(0, sources.Select(s => -s.Delay).DefaultIfEmpty().Max());

    sealed class Line(CapturedSound from) { public readonly CapturedSound From = from; public ILiveSource? Source; public SoundLine? Samples; public double Tried = double.NegativeInfinity; public double Level = from.Level; public string Why = ""; }

    readonly List<Line> _lines = [.. sources.Select(s => new Line(s))];

    /// <summary>The sources that do not work now, for the operator. Empty when all do.</summary>
    public string Trouble => string.Join(". ", _lines.Where(l => l.Why.Length > 0).Select(l => $"{l.From.Name} has no sound: {l.Why}"));

    /// <summary>Takes what the devices have. Call it often: Windows keeps a fifth of a second.</summary>
    public void Hear()
    {
        foreach (var l in _lines)
            try
            {
                if (l.Source is null)
                {
                    if (FrameClock.Now - l.Tried < Again) continue;
                    l.Tried = FrameClock.Now;
                    l.Source = l.From.Open();
                    l.Samples = new(l.Source.Rate, l.Source.Channels);
                    l.Why = "";
                }
                while (l.Source.Take(out double end) is { IsEmpty: false } samples) l.Samples!.Write(samples, end);
            }
            catch (Exception e) when (e is InputFeed.Problem or COMException or InvalidCastException)
            {
                l.Source?.Dispose();
                l.Source = null;
                l.Why = e is InputFeed.Problem ? e.Message : "the device did not start";
            }
    }

    /// <summary>The sound between two times, left and right in turn. Requires: the end is <see cref="Late"/> ago.</summary>
    public void Mix(Span<float> to, double from, double until)
    {
        to.Clear();
        foreach (var l in _lines)
        {
            double level = l.From.Level, delay = l.From.Delay;
            l.Samples?.Mix(to, from - delay, until - delay, (float)l.Level, (float)level);
            l.Level = level;
        }
    }

    public void Dispose() { foreach (var l in _lines) l.Source?.Dispose(); _lines.Clear(); }
}

/// <summary>
/// What this app plays, and no other app: Windows gives the sound of one process. So a notification of Windows is not in a recording. The sound comes
/// after the volume of Main. While the app is silent, nothing comes.
/// </summary>
sealed unsafe class AppSoundFeed : ILiveSource
{
    const uint Loopback = 0x20000, ThisApp = 0;
    const long Buffer = 2_000_000;

    nint _client, _capture;
    float[] _packet = [];
    public int Rate => CaptureFormat.SoundRate;
    public int Channels => 2;

    /// <summary>Requires: a thread that is not the UI thread.</summary>
    public AppSoundFeed()
    {
        // The three numbers of AUDIOCLIENT_ACTIVATION_PARAMS, in a PROPVARIANT that points to them.
        uint* what = stackalloc uint[3] { 1, (uint)Environment.ProcessId, ThisApp };
        var wrap = new Variant { Kind = 65, Size = 12, Data = (nint)what };
        var opened = new Opened();
        try
        {
            Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", AudioClient, (nint)(&wrap), opened, out var asks));
            if (!opened.Done.WaitOne(3000)) throw new InputFeed.Problem("Windows did not give the sound of the app");
            asks.GetActivateResult(out int result, out nint client);
            Check(result);
            // The interface that comes back is IUnknown.
            Check(Marshal.QueryInterface(client, in AudioClient, out _client));
            Marshal.Release(client);
            var form = new Wave { Tag = 3, Channels = 2, Rate = CaptureFormat.SoundRate, BytesPerSecond = CaptureFormat.SoundRate * 8, Align = 8, Bits = 32 };
            Check(((delegate* unmanaged<nint, int, uint, long, long, nint, nint, int>)SoundEngine.Method(_client, 3))(_client, 0, Loopback, Buffer, 0, (nint)(&form), 0));
            nint capture = 0;
            fixed (Guid* id = &CaptureClient) Check(((delegate* unmanaged<nint, Guid*, nint*, int>)SoundEngine.Method(_client, 14))(_client, id, &capture));
            _capture = capture;
            Check(((delegate* unmanaged<nint, int>)SoundEngine.Method(_client, 10))(_client));
        }
        catch { Dispose(); throw; }
    }

    public ReadOnlySpan<float> Take(out double end)
    {
        end = 0;
        uint waits = 0;
        Check(((delegate* unmanaged<nint, uint*, int>)SoundEngine.Method(_capture, 5))(_capture, &waits));
        if (waits == 0) return default;
        float* data;
        uint count, flags;
        ulong place, time;
        int result = ((delegate* unmanaged<nint, float**, uint*, uint*, ulong*, ulong*, int>)SoundEngine.Method(_capture, 3))(_capture, &data, &count, &flags, &place, &time);
        Check(result);
        if (result != 0 || count == 0) return default;
        if (_packet.Length < count * 2) _packet = new float[count * 2];
        var to = _packet.AsSpan(0, (int)count * 2);
        if ((flags & 2) != 0) to.Clear(); else new ReadOnlySpan<float>(data, to.Length).CopyTo(to);
        Check(((delegate* unmanaged<nint, uint, int>)SoundEngine.Method(_capture, 4))(_capture, count));
        double now = FrameClock.Now;
        end = (flags & 4) != 0 || time == 0 ? now : now - (Stopwatch.GetTimestamp() * (1e7 / Stopwatch.Frequency) - time) / 1e7 + count / (double)Rate;
        return to;
    }

    public void Dispose()
    {
        if (_client != 0) ((delegate* unmanaged<nint, int>)SoundEngine.Method(_client, 11))(_client);
        foreach (nint thing in (ReadOnlySpan<nint>)[_capture, _client]) if (thing != 0) Marshal.Release(thing);
        (_capture, _client) = (0, 0);
    }

    static void Check(int result) { if (result < 0) throw new InputFeed.Problem($"Windows did not give the sound of the app (0x{result:X8})"); }

    static readonly Guid AudioClient = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), CaptureClient = new("C8ADBD64-E71E-48A0-A4DE-185C395CD317");

    /// <summary>Hears that Windows is ready. Windows calls it on a thread of its own, so it says that it belongs to no thread.</summary>
    [ComVisible(true)]
    sealed class Opened : IOpened, IAgile
    {
        public readonly ManualResetEvent Done = new(false);
        public void ActivateCompleted(IOpening asks) => Done.Set();
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOpened { void ActivateCompleted(IOpening asks); }
    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOpening { void GetActivateResult(out int result, out nint opened); }
    [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgile;

    [StructLayout(LayoutKind.Sequential)] struct Variant { public ushort Kind, A, B, C; public uint Size; public nint Data; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Wave { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort Align, Bits, Extra; }

    [DllImport("mmdevapi.dll", CharSet = CharSet.Unicode)]
    static extern int ActivateAudioInterfaceAsync(string device, in Guid face, nint how, IOpened done, out IOpening asks);
}
