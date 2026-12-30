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

/// <summary>
/// What Main plays now, for one capture: a <see cref="SoundLine"/> for each voice, because each one has its own rate and its own place in
/// time. One thread uses it.
/// </summary>
sealed class MainLines : IDisposable
{
    readonly System.Collections.Concurrent.ConcurrentQueue<MainSound.Part> _parts = MainSound.Open();
    readonly Dictionary<object, (SoundLine Line, double Until)> _lines = [];

    /// <summary>Takes what the sounds gave since the last time.</summary>
    public void Hear()
    {
        while (_parts.TryDequeue(out var p))
        {
            if (!_lines.TryGetValue(p.Voice, out var known)) known.Line = new(p.Rate, 2);
            known.Line.Write(p.Samples.AsSpan(0, p.Count), p.End);
            _lines[p.Voice] = (known.Line, p.End);
            System.Buffers.ArrayPool<float>.Shared.Return(p.Samples);
        }
        // A voice that ended is in no later part of the capture.
        foreach (var (voice, (_, until)) in _lines) if (FrameClock.Now - until > 5) _lines.Remove(voice);
    }

    public void Mix(Span<float> to, double from, double until, float level, float then) { foreach (var (line, _) in _lines.Values) line.Mix(to, from, until, level, then); }

    public void Dispose() => MainSound.Close(_parts);
}

/// <summary>A source of a capture: how it opens, how loud it is and how much later it comes, in seconds. Less than 0 is earlier. The UI thread can change both while it runs.</summary>
/// <param name="open">Opens the device; null for what Main plays.</param>
sealed class CapturedSound(string name, Func<ILiveSource>? open)
{
    public string Name => name;
    public Func<ILiveSource>? Open => open;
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

    sealed class Line(CapturedSound from) { public readonly CapturedSound From = from; public ILiveSource? Source; public MainLines? Main; public SoundLine? Samples; public double Tried = double.NegativeInfinity; public double Level = from.Level; public string Why = ""; }

    readonly List<Line> _lines = [.. sources.Select(s => new Line(s))];

    /// <summary>The sources that do not work now, for the operator. Empty when all do.</summary>
    public string Trouble => string.Join(". ", _lines.Where(l => l.Why.Length > 0).Select(l => $"{l.From.Name} has no sound: {l.Why}"));

    /// <summary>Takes what the devices have. Call it often: Windows keeps a fifth of a second.</summary>
    public void Hear()
    {
        foreach (var l in _lines)
            try
            {
                if (l.From.Open is not { } open) { (l.Main ??= new()).Hear(); continue; }
                if (l.Source is null)
                {
                    if (FrameClock.Now - l.Tried < Again) continue;
                    l.Tried = FrameClock.Now;
                    l.Source = open();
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
            l.Main?.Mix(to, from - delay, until - delay, (float)l.Level, (float)level);
            l.Level = level;
        }
    }

    public void Dispose() { foreach (var l in _lines) { l.Source?.Dispose(); l.Main?.Dispose(); } _lines.Clear(); }
}
