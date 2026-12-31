using System.Diagnostics;
using ChurchPresenter.Data;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// The device that a sound plays on, and the channels of the device that its left and right side go to. Device is null for the Windows
/// default. A side is 0 for left and 1 for right, and the channels count from 1. It holds only values, so each thread can read it.
/// </summary>
/// <param name="Output">The key of the output, or empty for none.</param>
sealed record SoundPath(string? Device, (int Side, int Channel)[] Routes, string Output = "")
{
    /// <summary>The way of a sound that plays nowhere.</summary>
    public static SoundPath Nowhere { get; } = new(null, []);
    /// <summary>A recording has this sound, and it can play on another device than its own.</summary>
    public bool IsMain => Output == "main";
    /// <summary>Only the operator hears it, so it moves nothing on the screens.</summary>
    public bool IsPrivate => Output == "preview";

    /// <summary>The channels of the app that the sides go to, for the meters. Only those that reach a channel of the device.</summary>
    public (int Side, int Channel)[] Into { get; init; } = [];
    /// <summary>The same for a sound on Main, else null.</summary>
    public (int Side, int Channel)[]? InRoom => IsMain ? Into : null;

    static SoundPath From(AudioOutput output, IEnumerable<(int Side, int Device)> to, IEnumerable<(int Side, int App)> into) =>
        new(SoundDevices.IdOf(output), [.. to], output.Key) { Into = [.. into.Distinct()] };

    /// <summary>The path of a source that plays into a pair of app channels. An app channel with mute, or without the solo of another one, sends nothing, and a device channel with mute gets nothing.</summary>
    public static SoundPath Of(AudioOutput output, int pair)
    {
        var routes = output.Routes.Where(r => pair >= 0 && (r.App - 1) / 2 == pair && output.IsHeard(r.App) && !output.IsDeviceMuted(r.Device)).ToArray();
        return From(output, routes.Select(r => ((r.App - 1) % 2, r.Device)), routes.Select(r => ((r.App - 1) % 2, r.App)));
    }

    /// <summary>The path of the test tone: from each app channel that has it on, and to each device channel that has it on. Mute and solo are true for the tone too.</summary>
    public static SoundPath OfTone(AudioOutput output)
    {
        var routes = output.Routes.Where(r => output.IsChannelTone(r.App) && output.IsHeard(r.App)).ToArray();
        return From(output, routes.Select(r => r.Device).Union(Enumerable.Range(1, output.DeviceChannels).Where(output.IsDeviceTone)).Where(d => !output.IsDeviceMuted(d)).Select(d => (0, d)),
            routes.Where(r => !output.IsDeviceMuted(r.Device)).Select(r => (0, r.App)));
    }

    /// <summary>
    /// How loud each channel of a sound is on each channel of the device: first all channels of the sound for the first channel of the
    /// device, then for the second one, and so on. A sound with one channel goes to both sides of its pair, at its full level and never
    /// above. Left and right on the same channel add up.
    /// </summary>
    public float[] Levels(int channels, int deviceChannels)
    {
        var levels = new float[channels * deviceChannels];
        foreach (var (side, channel) in Routes)
            if (channel <= deviceChannels && side < Math.Max(2, channels)) levels[(channel - 1) * channels + (channels == 1 ? 0 : side)] = 1;
        return levels;
    }
}

/// <summary>What a sound must do now.</summary>
/// <param name="Level">From 0 to 1.</param>
/// <param name="Delay">Seconds that the sound comes after its picture, or before it when below 0. A sound that follows nothing has none.</param>
sealed record SoundWish(bool Runs, bool Loops, double Level, double Delay, SoundPath Path);

/// <summary>
/// One sound that plays: the sound of a video, a song, or the test tone. A thread of its own opens the file, decodes it about half a
/// second ahead, and gives it to <see cref="SoundEngine"/>, so a slow file or a busy UI thread stops no other sound. A pause, a jump and
/// a new device end what the device has, and the sound starts again at its place.
/// With a picture, the picture leads: the sound starts at the place that the picture gives, and its speed changes by a half percent at
/// most to stay there. In the same way a sound can follow another sound: see <see cref="SpreadSound"/>. Ensures: a device that goes away
/// does not end the sound. It goes on from its place on the device of its path, or on the Windows default. There it is silent when it does
/// not play on Main.
/// </summary>
sealed class MixedSound : IDisposable
{
    /// <summary>In seconds: how far the sound can be from its picture before it starts again, and the time that the speed gets first.</summary>
    const double Far = 0.06, Settles = 0.5;
    const int Blocks = 5, BlocksPerSecond = 10;

    readonly Func<int, ISamples> _open;
    readonly double _start;
    readonly Func<double>? _picture;
    readonly AutoResetEvent _wake = new(false);
    readonly Lock _lock = new();
    volatile SoundWish _wish = new(false, false, 0, 0, new(null, []));
    volatile bool _isDone;
    double _length, _position, _jump = double.NaN, _since = double.NaN;

    /// <summary>The first sample goes to the device.</summary>
    public event Action? Started;
    /// <summary>The sound came to its end and does not loop.</summary>
    public event Action? Ended;
    /// <summary>
    /// The sound cannot play. It is over when the file or its sound is the reason. The error is null when the computer has no sound
    /// device: the sound says it once, and waits for one.
    /// </summary>
    public event Action<Exception?>? Failed;

    /// <param name="open">Opens the samples at the rate of the device. Its thread calls it.</param>
    /// <param name="start">The time in the file where the sound starts, in seconds.</param>
    /// <param name="length">Seconds, or 0 for all of the file.</param>
    /// <param name="picture">For a video: the time in it that shows now, from 0 to its length, or NaN while it cannot tell. Each thread can call it.</param>
    public MixedSound(Func<int, ISamples> open, double start, double length, Func<double>? picture = null)
    {
        (_open, _start, _length, _picture) = (open, start, length, picture);
        new Thread(Work) { IsBackground = true, Name = "Sound", Priority = ThreadPriority.AboveNormal }.Start();
    }

    // ---- Each thread ----

    public SoundWish Wish { set { _wish = value; _wake.Set(); } }
    /// <summary>Seconds. A video knows it only when it is open.</summary>
    public double Length { get => Volatile.Read(ref _length); set => Volatile.Write(ref _length, value); }
    /// <summary>What the room hears now, in seconds from the start.</summary>
    public double Position => Volatile.Read(ref _position);
    /// <summary>The place that the room hears at this moment, for a sound that follows this one, or NaN while nothing plays.</summary>
    public double Now => Math.Max(0, FrameClock.Now - Volatile.Read(ref _since)) is var at && Length is > 0 and var length ? at % length : at;
    /// <summary>Goes to this place. A sound with a picture then waits for the picture.</summary>
    public void Seek(double seconds) { Volatile.Write(ref _since, double.NaN); lock (_lock) _jump = Math.Max(0, seconds); Volatile.Write(ref _position, Math.Max(0, seconds)); _wake.Set(); }
    public void Dispose() { _isDone = true; _wake.Set(); }

    // ---- The thread of the sound ----

    SoundEngine? _engine;
    SoundVoice? _voice;
    ISamples? _samples;
    float[] _block = [];
    int _rate;
    /// <summary>In samples of the sound from its start, counted on through all rounds of a loop: where the voice started, what comes next, and the end of this round.</summary>
    long _anchor, _next, _end;
    /// <summary>The length that the file turned out to have, in samples, or 0.</summary>
    long _found;
    bool _isOver, _isFull, _saidStart, _saidDevice;
    double _error, _level;
    /// <summary>How loud the blocks are that the voice has: the largest sample of each side in each short part, and the sample of the voice where the part ends.</summary>
    readonly Queue<(long End, float Left, float Right)> _peaks = new();
    long _given;
    double _left, _right;
    const int PartsOfBlock = 5;
    SoundPath? _path;
    VoiceTap _tap = new(0);
    long _began, _played, _moved, _triedDevice = long.MinValue;

    static double Since(long moment) => Stopwatch.GetElapsedTime(moment).TotalSeconds;
    long Round => Length > 0 ? (long)Math.Round(Length * _rate) : _found;

    void Work()
    {
        try
        {
            while (!_isDone)
            {
                _wake.WaitOne(_wish.Runs && !_isOver ? 15 : Timeout.Infinite);
                if (!_isDone) Step(_wish);
            }
        }
        // A sound that fails must not stop the app: the picture goes on, and the operator hears why.
        catch (Exception e) { if (!_isDone) Failed?.Invoke(e); }
        finally { EndVoice(); CloseEngine(); }
    }

    void Step(SoundWish wish)
    {
        double jump;
        lock (_lock) (jump, _jump) = (_jump, double.NaN);
        if (!double.IsNaN(jump)) { EndVoice(); _isOver = false; Volatile.Write(ref _position, jump); }
        if (!wish.Runs || _isOver) { EndVoice(); return; }
        try
        {
            // A device that is gone takes no more samples, and says nothing.
            if (_engine is not null && (_engine.Wanted != wish.Path.Device || _voice is not null && Since(_moved) > 1)) { EndVoice(); CloseEngine(); }
            if (_engine is null && !OpenEngine(wish.Path.Device)) return;
            if (_voice is null) Begin(wish); else Follow(wish);
        }
        catch (SoundDeviceException) { EndVoice(); CloseEngine(); }
    }

    bool OpenEngine(string? device)
    {
        if (_triedDevice != long.MinValue && Since(_triedDevice) < 0.5) return false;
        _triedDevice = Stopwatch.GetTimestamp();
        try { _engine = SoundEngine.Open(device); }
        catch (SoundDeviceException)
        {
            if (!_saidDevice) Failed?.Invoke(null);
            _saidDevice = true;
            return false;
        }
        _rate = _engine.Rate;
        _found = 0;
        _samples = _open(_rate);
        _block = new float[_rate / BlocksPerSecond * _samples.Channels];
        return true;
    }

    void CloseEngine()
    {
        _samples?.Dispose();
        _engine?.Dispose();
        (_samples, _engine) = (null, null);
    }

    void Begin(SoundWish wish)
    {
        double at = Position;
        if (_picture is not null)
        {
            at = _picture();
            if (double.IsNaN(at)) return;
            // The first sample is heard only after the time that the device needs.
            at += _engine!.Latency + 0.005 - wish.Delay;
        }
        _anchor = (long)Math.Round(at * _rate);
        if (Round is > 0 and var round && _anchor >= round)
        {
            if (!wish.Loops) { Finish(); return; }
            _anchor %= round;
        }
        (_next, _end, _isFull, _error, _path, _level, _played, _given, _left, _right) = (_anchor, Round, false, 0, null, 0, 0, 0, 0, 0);
        _peaks.Clear();
        _voice = new(_engine!, _samples!.Channels, Blocks + 2, _block.Length);
        _tap = new(_block.Length / _samples.Channels);
        Fill(wish);
        Apply(wish);
        _voice.Start();
        _began = _moved = Stopwatch.GetTimestamp();
        if (!_saidStart) Started?.Invoke();
        _saidStart = true;
    }

    void Follow(SoundWish wish)
    {
        long played = _voice!.Played;
        if (played != _played) (_played, _moved) = (played, Stopwatch.GetTimestamp());
        double latency = _engine!.Latency, heard = (_anchor + played) / (double)_rate - latency;
        _tap.Follow(_voice, _samples!.Channels, _rate, _path!, _level, played, FrameClock.Now + latency);
        long round = Round;
        double length = round / (double)_rate;
        if (round > 0 && heard * _rate >= _end)
        {
            if (!wish.Loops) { Volatile.Write(ref _position, length); Finish(); return; }
            _end = ((long)(heard * _rate) / round + 1) * round;
        }
        // Before the device plays the first sample, the place stays.
        if (heard * _rate >= _anchor)
        {
            Volatile.Write(ref _position, Math.Max(0, round > 0 ? heard % length : heard));
            Volatile.Write(ref _since, FrameClock.Now - heard);
        }
        if (_picture is not null && _picture() is var picture && !double.IsNaN(picture))
        {
            double error = picture - wish.Delay - heard;
            if (length > 0) error -= Math.Round(error / length) * length;
            // The picture made a jump.
            if (Math.Abs(error) > 0.25) { EndVoice(); return; }
            _error += (error - _error) * 0.05;
            if (Since(_began) > Settles)
            {
                if (Math.Abs(_error) > Far) { EndVoice(); return; }
                _voice.Speed = Math.Abs(_error) < 0.002 ? 1 : 1 + Math.Clamp(_error * 0.5, -0.005, 0.005);
            }
        }
        Fill(wish);
        Apply(wish);
    }

    void Fill(SoundWish wish)
    {
        if (wish.Loops) _isFull = false;
        int channels = _samples!.Channels, all = _block.Length / channels;
        while (!_isFull && _voice!.Queued < Blocks)
        {
            Array.Clear(_block);
            for (int done = 0; done < all;)
            {
                long round = Round, count = all - done;
                if (_next < 0) count = Math.Min(count, -_next);
                else
                {
                    if (round > 0 && !wish.Loops && _next >= _end) { _isFull = true; break; }
                    long at = round > 0 ? _next % round : _next;
                    if (round > 0) count = Math.Min(count, round - at);
                    int got = _samples.Take(at + (long)Math.Round(_start * _rate), _block.AsSpan(done * channels, (int)count * channels));
                    if (round == 0 && got < count)
                    {
                        // Nobody knew the length, and here is the end.
                        (_found, _end, count) = (at + got, at + got, got);
                        if (_found == 0) { _isFull = true; break; }
                    }
                }
                done += (int)count;
                _next += count;
            }
            _voice.Add(_block);
            int part = all / PartsOfBlock * channels;
            for (int i = 0; i < PartsOfBlock; i++)
            {
                var (left, right) = Loudest(_block.AsSpan(i * part, part), channels);
                _peaks.Enqueue((_given += all / PartsOfBlock, left, right));
            }
        }
        // What the room hears now is behind what the voice took.
        (_left, _right) = (_left * 0.94, _right * 0.94);
        long heard = _voice!.Played - (long)(_engine!.Latency * _rate);
        while (_peaks.TryPeek(out var next) && next.End <= heard)
        {
            _peaks.Dequeue();
            (_left, _right) = (Math.Max(_left, next.Left), Math.Max(_right, next.Right));
        }
        double level = wish.Path.IsPrivate ? 0 : wish.Level;
        LiveSignals.Loud(this, _left * level, _right * level, wish.Path.InRoom);
    }

    /// <summary>The largest sample of each side. A sound with one channel has it on both sides, and nobody hears more than two.</summary>
    internal static (float Left, float Right) Loudest(ReadOnlySpan<float> samples, int channels)
    {
        float left = 0, right = 0;
        int other = Math.Min(1, channels - 1);
        for (int i = 0; i + other < samples.Length; i += channels) (left, right) = (Math.Max(left, Math.Abs(samples[i])), Math.Max(right, Math.Abs(samples[i + other])));
        return (left, right);
    }

    void Apply(SoundWish wish)
    {
        if (_path != wish.Path) _voice!.SetLevels(wish.Path.Levels(_samples!.Channels, _engine!.Channels));
        // On the Windows default, a sound for the headphones or for the band would come into the room.
        double level = _engine!.IsSubstitute && !wish.Path.IsMain ? 0 : wish.Level;
        if (_path is null || _level != level) _voice!.Volume = level;
        (_path, _level) = (wish.Path, level);
    }

    void Finish() { EndVoice(); _isOver = true; Ended?.Invoke(); }

    void EndVoice()
    {
        LiveSignals.End(this);
        Volatile.Write(ref _since, double.NaN);
        if (_voice is null) return;
        // A sound that stops in the middle of a wave clicks. The engine makes a change of the volume soft.
        if (_level > 0 && Since(_moved) < 0.5)
        {
            try
            {
                _voice.Volume = 0;
                Thread.Sleep(20);
                _tap.Follow(_voice, _samples!.Channels, _rate, _path!, 0, _voice.Played, FrameClock.Now + _engine!.Latency);
            }
            catch (SoundDeviceException) { }
        }
        _voice.Dispose();
        _voice = null;
    }
}
