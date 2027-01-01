using System.Diagnostics;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace ChurchPresenter.Controls;

/// <summary>
/// The place of the peak mark of a <see cref="LevelMeter"/>. Ensures: it is never below the level, it stands still for <see cref="Holds"/>
/// seconds after the last new peak, and it then falls until the level catches it.
/// </summary>
public sealed class PeakMark
{
    /// <summary>Seconds, and the part of the scale in a second. The scale has 60 dB, so it falls by 24 dB each second.</summary>
    public const double Holds = 1.5, Falls = 40;
    double _held;
    public double At { get; private set; }

    public double Step(double level, double seconds)
    {
        _held += seconds;
        double falls = At - Falls * Math.Clamp(_held - Holds, 0, seconds);
        if (level >= falls) (At, _held) = (level, 0); else At = falls;
        return At;
    }

    public void Clear() => (At, _held) = (0, 0);
}

/// <summary>
/// A level from 0 (-60 dB) to 100 (0 dB) as a thin bar with a mark at the last peak. It asks <see cref="Source"/> for the level 30 times
/// a second and gives the compositor of Windows the path between the answers, with their times. The compositor draws that path
/// <see cref="Late"/> later at the rate of the display, so a timer that comes late does not make the bar uneven.
/// Ensures: nothing runs while <see cref="Source"/> is null or the meter is not on a page.
/// </summary>
public sealed partial class LevelMeter : UserControl
{
    /// <summary>Longer than the time between two answers, also when the timer is late, so the bar always has a place to go.</summary>
    static readonly TimeSpan Late = TimeSpan.FromMilliseconds(60), Asks = TimeSpan.FromMilliseconds(30);
    const float MarkWidth = 3;

    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(Func<double>), typeof(LevelMeter), new PropertyMetadata(null, (o, _) => ((LevelMeter)o).Run()));

    readonly DispatcherTimer _clock = new() { Interval = Asks };
    readonly PeakMark _peak = new();
    readonly CompositionPropertySet _shown;
    /// <summary>The answers that the display did not show yet.</summary>
    readonly List<(long At, double Level, double Peak)> _path = [];
    readonly bool _upright;
    long _asked;

    public LevelMeter() : this(0) { }

    /// <param name="width">The width of an upright meter, which is as high as its place, or 0 for a flat one.</param>
    internal LevelMeter(double width)
    {
        InitializeComponent();
        _upright = width > 0;
        var c = ElementCompositionPreview.GetElementVisual(this).Compositor;
        _shown = c.CreatePropertySet();
        foreach (var name in new[] { "Level", "Peak", "Length" }) _shown.InsertScalar(name, 0);
        if (_upright)
        {
            (Place.Height, Place.Width, Bar.Height, Line.Height) = (double.NaN, width, double.NaN, double.NaN);
            (Line.RadiusX, Line.RadiusY) = (width / 2, width / 2);
            Line.Style = (Style)Resources["UprightLine"];
            Bar.Style = Mark.Style = (Style)Resources["UprightStrip"];
        }
        Strip(Bar, _upright ? width : 4, "0", "s.Level * s.Length");
        Strip(Mark, _upright ? width : 8, $"s.Peak * s.Length - {MarkWidth}", "s.Peak * s.Length");
        _clock.Tick += (_, _) => Ask();
        Loaded += (_, _) => Run();
        Unloaded += (_, _) => Run();
    }

    /// <summary>Gives the level now. Null while there is nothing to measure.</summary>
    public Func<double>? Source { get => (Func<double>?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    /// <summary>The level that the meter got last.</summary>
    public double Level { get; private set; }

    /// <summary>Shows only the part of a strip between two places, with round ends. An upright meter counts them from the bottom.</summary>
    void Strip(UIElement strip, double thick, string from, string to)
    {
        var visual = ElementCompositionPreview.GetElementVisual(strip);
        var clip = visual.Compositor.CreateRectangleClip();
        if (_upright) clip.Right = (float)thick; else clip.Bottom = (float)thick;
        clip.TopLeftRadius = clip.TopRightRadius = clip.BottomLeftRadius = clip.BottomRightRadius = new Vector2((float)Math.Min(thick, MarkWidth) / 2);
        foreach (var (side, place) in _upright ? new[] { ("Top", $"s.Length - ({to})"), ("Bottom", $"s.Length - ({from})") } : new[] { ("Left", from), ("Right", to) })
        {
            var e = visual.Compositor.CreateExpressionAnimation(place);
            e.SetReferenceParameter("s", _shown);
            clip.StartAnimation(side, e);
        }
        visual.Clip = clip;
    }

    void OnSize(object sender, SizeChangedEventArgs e) => _shown.InsertScalar("Length", (float)(_upright ? e.NewSize.Height : e.NewSize.Width));

    void Run()
    {
        bool runs = Source is not null && IsLoaded;
        if (runs == _clock.IsEnabled) return;
        if (runs) { _asked = Stopwatch.GetTimestamp(); _clock.Start(); return; }
        _clock.Stop();
        _peak.Clear();
        _path.Clear();
        Level = 0;
        _path.Add((Stopwatch.GetTimestamp(), 0, 0));
        Move();
    }

    void Ask()
    {
        if (Source is not { } source) return;
        double passed = Stopwatch.GetElapsedTime(_asked).TotalSeconds;
        _asked = Stopwatch.GetTimestamp();
        double was = Level, mark = _peak.At;
        Level = Math.Clamp(source(), 0, 100);
        _peak.Step(Level, passed);
        _path.RemoveAll(p => Stopwatch.GetElapsedTime(p.At, _asked) >= Late);
        _path.Add((_asked, Level, _peak.At));
        if (_peak.At != mark || Level != was) Move();
    }

    /// <summary>Goes from the place on the display now through the answers of the path, each one <see cref="Late"/> after its own time.</summary>
    void Move()
    {
        var even = _shown.Compositor.CreateLinearEasingFunction();
        ScalarKeyFrameAnimation level = _shown.Compositor.CreateScalarKeyFrameAnimation(), peak = _shown.Compositor.CreateScalarKeyFrameAnimation();
        level.Duration = peak.Duration = Late;
        long now = _path[^1].At;
        foreach (var p in _path)
        {
            float when = (float)(1 - Stopwatch.GetElapsedTime(p.At, now) / Late);
            level.InsertKeyFrame(when, (float)(p.Level / 100), even);
            peak.InsertKeyFrame(when, (float)(p.Peak / 100), even);
        }
        _shown.StartAnimation("Level", level);
        _shown.StartAnimation("Peak", peak);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>Screen readers and tests read it as a progress bar, like the control of Windows that it looks like.</summary>
    sealed partial class Peer(LevelMeter meter) : FrameworkElementAutomationPeer(meter), IRangeValueProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ProgressBar;
        protected override AutomationOrientation GetOrientationCore() => meter._upright ? AutomationOrientation.Vertical : AutomationOrientation.Horizontal;
        protected override string GetClassNameCore() => nameof(LevelMeter);
        protected override object? GetPatternCore(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPatternCore(pattern);
        public double Value => Math.Round(meter.Level);
        public bool IsReadOnly => true;
        public double Minimum => 0;
        public double Maximum => 100;
        public double SmallChange => 0;
        public double LargeChange => 0;
        public void SetValue(double value) => throw new InvalidOperationException("The meter only shows a level.");
    }
}
