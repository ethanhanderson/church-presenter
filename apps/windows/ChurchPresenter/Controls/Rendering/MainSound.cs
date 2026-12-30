using System.Buffers;
using System.Collections.Concurrent;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// What Main plays, for the captures. Each sound on Main puts the samples here that its device just took, at its level, with the time when
/// the room hears them. So a recording never has the sound of another output or of Preview, or a notification of Windows. Without a capture
/// this does nothing. Each thread can use it.
/// </summary>
static class MainSound
{
    /// <param name="Voice">Another voice has another place in time.</param>
    /// <param name="Samples">Left and right in turn. They come from the shared pool, and the reader gives them back.</param>
    /// <param name="End">The time of <see cref="FrameClock"/> at the end of the last sample.</param>
    internal readonly record struct Part(object Voice, int Rate, float[] Samples, int Count, double End);

    static readonly Lock _lock = new();
    static volatile ConcurrentQueue<Part>[] _readers = [];

    public static bool IsHeard => _readers.Length > 0;
    public static ConcurrentQueue<Part> Open() { var made = new ConcurrentQueue<Part>(); lock (_lock) _readers = [.. _readers, made]; return made; }
    public static void Close(ConcurrentQueue<Part> reader) { lock (_lock) _readers = [.. _readers.Where(r => r != reader)]; }

    public static void Give(object voice, int rate, ReadOnlySpan<float> samples, double end)
    {
        foreach (var r in _readers)
        {
            var copy = ArrayPool<float>.Shared.Rent(samples.Length);
            samples.CopyTo(copy);
            r.Enqueue(new(voice, rate, copy, samples.Length, end));
        }
    }
}

/// <summary>Follows one voice and gives <see cref="MainSound"/> what it played. One thread uses it, the one of the sound.</summary>
/// <param name="kept">The samples that the voice surely keeps after it played them.</param>
sealed class VoiceTap(int kept)
{
    long _next;
    /// <summary>The level of each side at the end of the last part. A change goes on from there, so nobody hears a click.</summary>
    float _left, _right;
    float[] _raw = [], _sides = [];

    /// <param name="played">The samples that the engine took.</param>
    /// <param name="end">The time when the room hears the last one of them.</param>
    public void Follow(SoundVoice voice, int channels, int rate, SoundPath path, double level, long played, double end)
    {
        if (!MainSound.IsHeard || !path.IsMain) { (_next, _left, _right) = (played, 0, 0); return; }
        // The thread was late by more than the voice keeps. The gap is silent, and what comes is at its time.
        _next = Math.Max(_next, played - kept);
        int count = (int)(played - _next);
        if (count <= 0) return;
        if (_raw.Length < count * channels) _raw = new float[count * channels];
        if (_sides.Length < count * 2) _sides = new float[count * 2];
        voice.Read(_next, _raw.AsSpan(0, count * channels));
        _next = played;
        float left = path.Routes.Any(r => r.Side == 0) ? (float)level : 0, right = path.Routes.Any(r => r.Side == 1) ? (float)level : 0;
        for (int i = 0; i < count; i++)
        {
            float t = (i + 1f) / count;
            _sides[i * 2] = _raw[i * channels] * (_left + (left - _left) * t);
            _sides[i * 2 + 1] = _raw[i * channels + Math.Min(1, channels - 1)] * (_right + (right - _right) * t);
        }
        (_left, _right) = (left, right);
        MainSound.Give(this, rate, _sides.AsSpan(0, count * 2), end);
    }
}
