using System.Runtime.InteropServices;
using ChurchPresenter.Data;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>Sound that comes from outside at the speed of its own clock. One thread makes, uses and disposes it.</summary>
interface ILiveSource : IDisposable
{
    int Rate { get; }
    /// <summary>1 or 2.</summary>
    int Channels { get; }
    /// <summary>The next packet of samples, or nothing when none waits. The samples are good until the next call.</summary>
    /// <param name="end">The time of <see cref="FrameClock"/> when the last sample of the packet came in.</param>
    /// <exception cref="InputFeed.Problem">The device stopped.</exception>
    ReadOnlySpan<float> Take(out double end);
}

/// <summary>
/// A beep at each full second of the clock of the app, and a higher and longer one every 4 seconds, when the white line of the test picture
/// starts again at the left. It comes in packets of 10 ms, as from a sound card.
/// </summary>
/// <param name="speed">The speed of its clock. Another one than 1 is a device whose clock drifts.</param>
sealed class TestBeep(double speed = 1) : ILiveSource
{
    public int Rate => 48000;
    public int Channels => 1;
    readonly float[] _packet = new float[480];
    readonly double _start = FrameClock.Now;
    long _count;

    public ReadOnlySpan<float> Take(out double end)
    {
        end = Time(_count + _packet.Length);
        if (end > FrameClock.Now) return default;
        for (int i = 0; i < _packet.Length; i++) _packet[i] = At(Time(_count + i));
        _count += _packet.Length;
        return _packet;
    }

    double Time(long sample) => _start + sample / (Rate * speed);

    static float At(double time)
    {
        double into = time % 1;
        bool high = (long)time % 4 == 0;
        double lasts = high ? 0.12 : 0.05;
        if (into >= lasts) return 0;
        // A soft start and end, so that it does not click.
        double edge = Math.Min(1, Math.Min(into, lasts - into) / 0.004);
        return (float)(0.125 * edge * Math.Sin(2 * Math.PI * (high ? 1500 : 1000) * into));
    }

    public void Dispose() { }
}

/// <summary>
/// The samples between two clocks: a device sends them in, and another one plays them. The two are never equally fast. Follow measures how
/// long a sample waits here and gives the speed that keeps this time. Ensures: the speed is never more than a half percent from 1, which
/// nobody hears. It holds no device and reads no clock, so a test can run hours of it at once. One thread uses it.
/// </summary>
sealed class LiveBuffer(int rate, int channels, double seconds)
{
    /// <summary>How the speed answers: to a wrong time at once, and to a drift of the clocks that stays.</summary>
    const double Quick = 0.1, Slow = 0.0025, Most = 0.005;

    readonly float[] _ring = new float[(int)(rate * seconds) * channels];
    /// <summary>In samples from the first one that came in: what comes in next, what goes out next, and where the player started.</summary>
    long _written, _next, _anchor;
    long _played;
    double _end, _error, _drift, _looked;
    long Room => _ring.Length / channels;

    public void Write(ReadOnlySpan<float> samples, double end)
    {
        foreach (var part in (ReadOnlySpan<int>)[0, 1])
        {
            if (samples.IsEmpty) break;
            int at = (int)(_written % Room) * channels, count = Math.Min(samples.Length, _ring.Length - at);
            samples[..count].CopyTo(_ring.AsSpan(at));
            samples = samples[count..];
            _written += count / channels;
        }
        _end = end;
    }

    /// <summary>Begins at the sample that has waited this many seconds. Before the first sample there is silence.</summary>
    public void Begin(double now, double wait)
    {
        _anchor = _next = Math.Min(_written, _written - (long)Math.Round((wait - (now - _end)) * rate));
        (_played, _error, _looked) = (0, 0, now);
    }

    /// <summary>The next samples to play. False when they are not all there yet.</summary>
    public bool Next(Span<float> to)
    {
        int count = to.Length / channels;
        if (_next + count > _written) return false;
        for (int i = 0; i < count; i++, _next++)
            for (int c = 0; c < channels; c++)
                to[i * channels + c] = _next < 0 || _next < _written - Room ? 0 : _ring[(int)(_next % Room) * channels + c];
        return true;
    }

    /// <summary>The speed for the player from now on.</summary>
    /// <param name="played">The samples that the player took since Begin. It takes many at a time, so only a new number tells something.</param>
    /// <param name="wait">The seconds that a sample must wait.</param>
    public double Follow(double now, long played, double wait)
    {
        if (played != _played)
        {
            double waits = now - _end + (_written - _anchor - played) / (double)rate, passed = Math.Min(now - _looked, 0.1);
            (_played, _looked) = (played, now);
            // The mean of about a half second, because the samples come and go in packets.
            _error += (waits - wait - _error) * Math.Min(1, passed * 2);
            _drift = Math.Clamp(_drift + _error * Slow * passed, -Most, Most);
        }
        return 1 + Math.Clamp(_error * Quick + _drift, -Most, Most);
    }

    /// <summary>Seconds that the samples wait too long. Below 0 when they do not wait long enough.</summary>
    public double Error => _error;
    /// <summary>How much faster the clock of the source is than the clock of the player: 0.0001 is 9 seconds in a day.</summary>
    public double Drift => _drift;
}

/// <summary>What a live sound must do now.</summary>
/// <param name="Heard">False only measures the level, for a settings page.</param>
/// <param name="Level">From 0 to 1; 0 for one with mute.</param>
/// <param name="Fade">Seconds from silent to the full level and back.</param>
/// <param name="Delay">Seconds that the sound waits more than it must.</param>
sealed record LiveWish(bool Heard, double Level, double Fade, double Delay, SoundPath Path);

/// <summary>
/// One live sound: it takes the samples of a source and plays them as soon as it can. The source is on from here until Dispose. A thread of
/// its own does all of it, so a busy UI thread does not stop the sound. The buffer is small: as long as the source needs, and longer after
/// each gap. Ensures: a sound device that goes away does not end it; it goes on with the next one.
/// </summary>
sealed class LiveSound : IDisposable
{
    /// <summary>In seconds: the longest wait for all delays, the time without a packet after which the source is lost, how far the sound can be off before it starts again, and the time before the first sound that shows how large the buffer must be.</summary>
    const double Longest = 3.6, SilentFor = 3, Far = 0.06, Learns = 0.1;
    const int Blocks = 12, Kept = 12, BlocksPerSecond = 200;

    readonly Func<ILiveSource> _open;
    volatile LiveWish _wish;
    volatile bool _isDone, _hasPackets;
    double _peak, _latency;

    /// <summary>The source did not open, or it stopped. It is closed then, and this sound is over.</summary>
    public event Action<string>? Lost;
    /// <summary>The computer has no sound device. The sound says it once, and waits for one.</summary>
    public event Action? NoDevice;
    /// <summary>The first samples came in.</summary>
    public event Action? Came;

    /// <param name="open">Opens the source. The thread of this sound calls it.</param>
    public LiveSound(Func<ILiveSource> open, LiveWish wish)
    {
        (_open, _wish) = (open, wish);
        var thread = new Thread(Work) { IsBackground = true, Name = "Audio input", Priority = ThreadPriority.Highest };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    // ---- Each thread ----

    public LiveWish Wish { get => _wish; set => _wish = value; }
    public bool HasSignal => _hasPackets;
    /// <summary>How loud the source is, before the level and the mute: 0 for -60 dB and less, 100 for the most that it can send.</summary>
    public double Level => LiveSignals.Scale(Volatile.Read(ref _peak));
    /// <summary>Seconds from the source to the room, with the delays, or 0 while nobody hears it.</summary>
    public double Latency => Volatile.Read(ref _latency);
    /// <summary>For a test: what the buffer measured, how often it ran empty, and how often the sound started again.</summary>
    internal double Drift { get; private set; }
    internal double Error { get; private set; }
    internal int Gaps { get; private set; }
    internal int Starts { get; private set; }
    public void Dispose() => _isDone = true;

    // ---- The thread of the sound ----

    SoundEngine? _engine;
    SoundVoice? _voice;
    LiveBuffer _buffer = null!;
    float[] _block = [];
    int _rate, _channels;
    /// <summary>The least time that a sample waits, so that the next packet is there before the player needs it.</summary>
    double _hold = 0.025;
    /// <summary>How loud each side is now, before the level and the mute.</summary>
    double _left, _right;
    double _fade, _level, _speed, _delay, _stepped, _packet, _first, _began, _moved, _gap, _triedDevice = double.NegativeInfinity;
    long _played;
    bool _saidDevice;
    SoundPath? _path;
    VoiceTap _tap = new(0);

    void Work()
    {
        string? why = null;
        try
        {
            using var source = _open();
            using var clock = new Ticks(5);
            (_rate, _channels) = (source.Rate, source.Channels);
            _buffer = new(_rate, _channels, Longest);
            _block = new float[_rate / BlocksPerSecond * _channels];
            _stepped = _packet = FrameClock.Now;
            while (!_isDone)
            {
                clock.Wait();
                double now = FrameClock.Now, passed = now - _stepped;
                _stepped = now;
                Hear(source, now, passed);
                if (now - _packet > SilentFor) throw new InputFeed.Problem("no sound comes from the device");
                if (!_hasPackets) continue;
                if (now - _first > Learns) Play(_wish, now, passed);
            }
        }
        catch (InputFeed.Problem e) { why = e.Message; }
        // A sound that fails must not stop the app. The next try can work.
        catch (Exception) { why = "the device did not start"; }
        finally { EndVoice(); CloseEngine(); Volatile.Write(ref _peak, 0); }
        if (why is not null && !_isDone) Lost?.Invoke(why);
    }

    void Hear(ILiveSource source, double now, double passed)
    {
        double falls = Math.Pow(10, -30 * passed / 20);
        (_left, _right) = (_left * falls, _right * falls);
        while (source.Take(out double end) is { IsEmpty: false } samples)
        {
            var (left, right) = MixedSound.Loudest(samples, _channels);
            (_left, _right) = (Math.Max(_left, left), Math.Max(_right, right));
            _buffer.Write(samples, end);
            // The first packets show how late they come: the packet before this one was the newest sound until now.
            if (_hasPackets && now - _first < Learns) _hold = Math.Clamp(now - end + samples.Length / _channels / (double)_rate + 0.015, _hold, 0.1);
            _packet = now;
            if (_hasPackets) continue;
            (_first, _hasPackets) = (now, true);
            Came?.Invoke();
        }
        // The meter goes up at once and down by 30 dB each second, so the eye can follow it.
        Volatile.Write(ref _peak, Math.Max(_left, _right));
    }

    void Play(LiveWish wish, double now, double passed)
    {
        _fade = Math.Clamp(_fade + (wish.Heard ? 1 : -1) * (wish.Fade > 0 ? passed / wish.Fade : 1), 0, 1);
        if (!wish.Heard && _fade == 0) { EndVoice(); CloseEngine(); return; }
        try
        {
            // A device that is gone takes no more samples, and says nothing.
            if (_engine is not null && (_engine.Wanted != wish.Path.Device || _voice is not null && now - _moved > 1 && now - _packet < 0.1)) { EndVoice(); CloseEngine(); }
            if (_engine is null && !OpenEngine(wish.Path.Device, now)) return;
            if (_voice is not null && _delay != wish.Delay) EndVoice();
            if (_voice is null) Begin(wish, now); else Follow(wish, now);
        }
        catch (SoundDeviceException) { EndVoice(); CloseEngine(); }
    }

    bool OpenEngine(string? device, double now)
    {
        if (now - _triedDevice < 0.5) return false;
        _triedDevice = now;
        try { _engine = SoundEngine.Open(device); return true; }
        catch (SoundDeviceException)
        {
            if (!_saidDevice) NoDevice?.Invoke();
            _saidDevice = true;
            return false;
        }
    }

    void CloseEngine() { _engine?.Dispose(); _engine = null; }

    void Begin(LiveWish wish, double now)
    {
        _voice = new(_engine!, _channels, Blocks + Kept + 2, _block.Length, _rate);
        _tap = new(Kept * _block.Length / _channels);
        (_delay, _path, _level, _played, _speed, _began, _moved) = (wish.Delay, null, 0, 0, double.NaN, now, now);
        _buffer.Begin(now, _hold + wish.Delay);
        Fill();
        Apply(wish);
        _voice.Start();
        Starts++;
    }

    void Follow(LiveWish wish, double now)
    {
        long played = _voice!.Played;
        if (played != _played) (_played, _moved) = (played, now);
        double latency = _engine!.Latency;
        _tap.Follow(_voice, _channels, _rate, _path!, _level, played, now + latency);
        // The player ran empty while packets came in, so they come later than the buffer allows.
        if (_voice.Queued == 0 && now - _began > 0.1 && now - _gap > 0.2 && now - _packet < 0.1)
        {
            _gap = now;
            Gaps++;
            _hold = Math.Min(_hold + 0.01, 0.1);
        }
        double speed = _buffer.Follow(now, played, _hold + wish.Delay);
        (Drift, Error) = (_buffer.Drift, _buffer.Error);
        if (Math.Abs(_buffer.Error) > Far) { EndVoice(); return; }
        if (speed != _speed) _voice.Speed = _speed = speed;
        Volatile.Write(ref _latency, _hold + wish.Delay + _buffer.Error + latency);
        Fill();
        Apply(wish);
    }

    void Fill() { while (_voice!.Queued < Blocks && _buffer.Next(_block)) _voice.Add(_block); }

    void Apply(LiveWish wish)
    {
        if (_path != wish.Path) _voice!.SetLevels(wish.Path.Levels(_channels, _engine!.Channels));
        // On the Windows default, a sound for the headphones or for the band would come into the room.
        double level = _engine!.IsSubstitute && !wish.Path.IsMain ? 0 : wish.Level * Math.Sin(_fade * Math.PI / 2);
        if (_path is null || _level != level) _voice!.Volume = level;
        (_path, _level) = (wish.Path, level);
        if (wish.Path.IsPrivate) level = 0;
        LiveSignals.Loud(this, _left * level, _right * level, wish.Path.InRoom);
    }

    void EndVoice()
    {
        LiveSignals.End(this);
        if (_voice is null) return;
        // A sound that stops in the middle of a wave clicks. The engine makes a change of the volume soft.
        if (_level > 0 && FrameClock.Now - _moved < 0.5)
        {
            try
            {
                _voice.Volume = 0;
                Thread.Sleep(20);
                _tap.Follow(_voice, _channels, _rate, _path!, 0, _voice.Played, FrameClock.Now + _engine!.Latency);
            }
            catch (SoundDeviceException) { }
        }
        _voice.Dispose();
        _voice = null;
        Volatile.Write(ref _latency, 0);
    }

    /// <summary>Wakes the thread at a steady rate. The usual timers of Windows are up to 16 ms late, and that is too much here.</summary>
    internal sealed class Ticks : IDisposable
    {
        const uint HighResolution = 2, All = 0x1F0003;
        readonly nint _timer;

        public Ticks(int milliseconds)
        {
            _timer = CreateWaitableTimerExW(0, 0, HighResolution, All);
            long due = -milliseconds * 10_000L;
            if (_timer == 0 || !SetWaitableTimer(_timer, in due, milliseconds, 0, 0, false)) { Dispose(); throw new InvalidOperationException("Windows gives no timer."); }
        }
        public void Wait() => WaitForSingleObject(_timer, 100);
        public void Dispose() { if (_timer != 0) CloseHandle(_timer); }

        [DllImport("kernel32.dll")] static extern nint CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(nint timer, in long due, int period, nint done, nint about, bool resume);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(nint handle, uint milliseconds);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);
    }
}
