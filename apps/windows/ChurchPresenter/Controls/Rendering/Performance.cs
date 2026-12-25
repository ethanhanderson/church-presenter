using System.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>What the app times by itself.</summary>
public enum Timed { Click, Command, On, Off }

/// <summary>
/// The times that decide if the app is fast enough, measured by the app itself while it works. Each time ends when Windows gives the
/// picture to the display. The display adds its own delay after that, and no program can see it.
/// </summary>
static class Performance
{
    /// <summary>The longest time in milliseconds that is good enough, as docs/roadmap.md has it.</summary>
    public const double StartLimit = 1500, ClickLimit = 60, SwitchLimit = 50, VideoLimit = 50;

    /// <summary>The last times of one kind, in milliseconds.</summary>
    public sealed record Times(int Count, double Last, double Median, double Longest);

    const int Kept = 100;
    static readonly Lock _lock = new();
    static readonly Dictionary<Timed, (List<double> Last, int Count, double Longest)> _times = [];

    /// <summary>Seconds on the clock that Windows also uses for the pictures.</summary>
    public static double Now => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

    /// <summary>Milliseconds from the start of the program to its first picture with the service. Null when it started without a window.</summary>
    public static double? Start { get; private set; }
    /// <summary>The moment since which the numbers count.</summary>
    public static DateTime Since { get; private set; } = DateTime.Now;

    /// <summary>Requires: the window of the operator was opened just now, with the service in it.</summary>
    public static void WindowOpened()
    {
        if (Environment.GetCommandLineArgs().Contains(App.Background)) return;
        void First(object? sender, RenderedEventArgs e)
        {
            CompositionTarget.Rendered -= First;
            using var app = Process.GetCurrentProcess();
            Start = (DateTime.Now - app.StartTime).TotalMilliseconds;
        }
        CompositionTarget.Rendered += First;
    }

    /// <summary>Works from every thread.</summary>
    public static void Add(Timed kind, double seconds)
    {
        double ms = seconds * 1000;
        lock (_lock)
        {
            var (last, count, longest) = _times.GetValueOrDefault(kind, ([], 0, 0));
            if (last.Count == Kept) last.RemoveAt(0);
            last.Add(ms);
            _times[kind] = (last, count + 1, Math.Max(longest, ms));
        }
    }

    public static Times? Of(Timed kind)
    {
        lock (_lock)
            return _times.TryGetValue(kind, out var t) ? new(t.Count, t.Last[^1], t.Last.Order().ElementAt(t.Last.Count / 2), t.Longest) : null;
    }

    static readonly List<(string Name, WeakReference<object> Page)> _pages = [];

    /// <summary>Remembers each page that the frame shows, without holding it.</summary>
    public static void Follow(Frame frame) => frame.Navigated += (_, e) =>
    {
        _pages.RemoveAll(p => !p.Page.TryGetTarget(out _));
        if (e.Content is { } page && !_pages.Exists(p => p.Page.TryGetTarget(out var known) && ReferenceEquals(known, page))) _pages.Add((page.GetType().Name, new(page)));
    };

    /// <summary>
    /// The pages that are still in memory. An old page stays until the next garbage collection, so 2 or 3 of one kind are normal. A number
    /// that grows with each visit is a fault: something holds the old pages, and each collection then stops the outputs for longer.
    /// Requires: the thread of the window.
    /// </summary>
    public static IEnumerable<(string Name, int Count)> Pages => _pages.Where(p => p.Page.TryGetTarget(out _)).GroupBy(p => p.Name).Select(g => (g.Key, g.Count()));

    /// <summary>The numbers count from now on. The time of the start stays.</summary>
    public static void Reset()
    {
        lock (_lock) _times.Clear();
        foreach (var (_, _, count) in OutputWindows.Counts) count.Reset();
        Since = DateTime.Now;
    }
}

/// <summary>
/// Counts the pictures of one output that came late, and the gaps in what it shows. Windows says for each picture at which refresh it
/// came on the display. Only a picture that follows another one in a movement can be late; a slide that stands still has no pictures
/// to miss. Requires: the thread of the output calls everything but Now and Reset, which work from every thread.
/// </summary>
sealed class PictureCount
{
    /// <summary>
    /// Pictures that should follow each other without a gap. Late: they came at least half a picture after their time. Longest is
    /// the longest time in milliseconds that one of them stayed. Held counts how many stayed for 1, 2, 3, 4 and for more pictures.
    /// </summary>
    public sealed record Series(int Pictures, int Late, double Longest, int[] Held);
    /// <param name="Rate">Pictures in a second.</param>
    /// <param name="Moves">Everything that moves: videos, transitions, shaders.</param>
    /// <param name="Video">Only the new pictures of the video. Late: it came after a longer gap than Normal.</param>
    /// <param name="Normal">
    /// The longest time in milliseconds for which a picture of this video stays when nothing is wrong. A video with 24 pictures each second
    /// shows each one for 2 or 3 pictures of a display with 60, so 50 ms. 0 while it is not known.
    /// </param>
    public sealed record Numbers(double Rate, int Bits, Series Moves, Series Video, double Normal);

    /// <summary>The count of the output that draws on this thread, or null.</summary>
    [ThreadStatic] public static PictureCount? Here;

    /// <summary>What the app knows about a picture that it gave to Windows.</summary>
    struct Given { public uint Id; public bool Follows, IsVideo, NewVideo; public int Breaks; public Ask? Ask; }
    /// <summary>A time that ends with the next picture, and the moment at which it started.</summary>
    public sealed record Ask(Timed Kind, double From);

    sealed class Tally
    {
        public int Pictures, Late;
        public double Longest;
        public int[] Held = new int[5];
        public void Add(double gap, double length, bool late)
        {
            Pictures++;
            if (late) Late++;
            Longest = Math.Max(Longest, gap);
            Held[Math.Clamp((int)Math.Round(gap / length), 1, 5) - 1]++;
        }
        public Series Now => new(Pictures, Late, Longest * 1000, [.. Held]);
    }

    readonly Lock _lock = new();
    readonly Given[] _given = new Given[8];
    Tally _moves = new(), _video = new();
    double _length = 1 / 60.0, _at = double.NaN, _videoAt = double.NaN;
    int _bits = 8;
    uint _seen;

    public Numbers Now { get { lock (_lock) return new(1 / _length, _bits, _moves.Now, _video.Now, Normal * 1000); } }
    /// <summary>Seconds. See <see cref="Numbers"/>.</summary>
    double Normal => Math.Ceiling(_every / _length - 0.1) * _length;
    public void Reset() { lock (_lock) (_moves, _video, _videoAt) = (new(), new(), double.NaN); }

    /// <summary>The next picture starts new: the output rested, or its size or its display changed.</summary>
    /// <param name="length">Seconds for which the display must show each picture.</param>
    public void Cut(double length, int bits)
    {
        lock (_lock) (_length, _bits, _at, _videoAt) = (length, bits, double.NaN, double.NaN);
        Array.Clear(_given);
        Waits = false;
    }

    // ---- The video ----

    static int _breaks;
    /// <summary>Somebody stopped a video or moved it, so its next gap is not a fault. Works from every thread.</summary>
    public static void VideoBreaks() => Interlocked.Increment(ref _breaks);

    // One video at a time: with two of them, the pictures of one would hide the gaps of the other.
    object? _source;
    double _due, _step;
    /// <summary>Seconds between two pictures of the video, from its own times. 0 while it is not known.</summary>
    double _every;
    bool _shows, _new;

    /// <summary>The picture that is drawn now has the frame of this video that is for this time.</summary>
    public void Video(object source, double due)
    {
        if (_source is null) (_source, _due, _new, _step, _every) = (source, due, true, 0, 0);
        if (_source != source) return;
        _shows = true;
        if (_due == due) return;
        // Two equal steps are the step of the video. One long step is a picture that the output left out, and a jump has any length.
        double step = due - _due;
        if (step > 0 && Math.Abs(step - _step) < 0.002 && (_every == 0 || step < _every)) _every = step;
        (_step, _due, _new) = (step, due, true);
    }

    // ---- The pictures ----

    /// <summary>A time waits for Windows to say when its picture came.</summary>
    public bool Waits { get; private set; }
    uint _asked;

    /// <summary>The output gave this picture to Windows.</summary>
    /// <param name="follows">The picture before it moved, so this one has to come at the next possible moment.</param>
    public void Gave(uint id, bool follows, Ask? ask)
    {
        _given[id % 8] = new() { Id = id, Follows = follows, IsVideo = _shows, NewVideo = _new, Breaks = _breaks, Ask = ask };
        if (!_shows) _source = null;
        (_shows, _new) = (false, false);
        if (ask is not null) (Waits, _asked) = (true, id);
    }

    int _broke;

    /// <summary>
    /// Windows gave this picture to the display. The times of the ones before it follow from it, as long as they moved without a rest.
    /// </summary>
    public void Came(WaitableSwapChain.Shown? shown)
    {
        if (shown is not { } last || last.Picture == _seen) return;
        // After a new chain, or a long stop, there is nothing to compare with.
        uint from = last.Picture - _seen is > 0 and <= 7 ? _seen + 1 : last.Picture;
        _seen = last.Picture;
        if (Waits && (int)(last.Picture - _asked) >= 0) Waits = false;
        // A rest between two pictures has no known length, so what came before it has no time.
        uint known = last.Picture;
        while (known != from && _given[known % 8] is var k && k.Id == known && k.Follows) known--;
        lock (_lock)
        {
            for (uint id = from; id != last.Picture + 1; id++)
            {
                var g = _given[id % 8];
                if (g.Id != id || id < known) { (_at, _videoAt) = (double.NaN, double.NaN); continue; }
                double at = last.At - (last.Picture - id) * _length;
                if (g.Follows && !double.IsNaN(_at) && at > _at) _moves.Add(at - _at, _length, at - _at > _length * 1.5);
                _at = at;
                if (!g.IsVideo || g.Breaks != _broke) (_videoAt, _broke) = (double.NaN, g.Breaks);
                if (g.NewVideo)
                {
                    if (!double.IsNaN(_videoAt) && at > _videoAt) _video.Add(at - _videoAt, _length, at - _videoAt > (_every > 0 ? Normal : Performance.VideoLimit / 1000) + _length / 2);
                    _videoAt = at;
                }
                if (g.Ask is { } ask) Performance.Add(ask.Kind, at - ask.From);
            }
        }
    }
}
