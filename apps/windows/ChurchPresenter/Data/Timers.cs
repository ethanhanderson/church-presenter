using System.Text.Json.Serialization;

namespace ChurchPresenter.Data;

public enum TimerKind { Countdown, CountdownTo, Elapsed }

/// <summary>What the user sets for a timer.</summary>
public sealed record TimerSetup(string Name, TimerKind Kind, double Duration, TimeSpan Target, double CueAt, bool AllowOverrun);

/// <summary>
/// A show timer: a countdown of a set length, a countdown to a time of day, or a count up.
/// LiveState.Tick drives it, so it keeps time on every page. When a countdown reaches zero it raises its end once:
/// macros can start on that, which ProPresenter cannot do.
/// </summary>
public sealed class ShowTimer : Observable, ISelectable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    bool _selected;
    [JsonIgnore] public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    string _name = "";
    public string Name { get => _name; set { if (Set(ref _name, value)) { Raise(nameof(PlayTip)); Raise(nameof(StateName)); } } }
    public TimerKind Kind { get; set; }
    /// <summary>Countdown length in seconds.</summary>
    public double Duration { get; set; }
    /// <summary>Countdown target, as a time of day.</summary>
    public TimeSpan Target { get; set; }
    /// <summary>Elapsed: the point at which the stage sees a warning, in seconds. 0 for none.</summary>
    public double CueAt { get; set; }
    bool _overrun = true;
    /// <summary>
    /// Countdowns only: true keeps counting below zero (shown with a minus, in red); false holds at 00:00, and a
    /// countdown stops there. Count up timers have no end, so this does not apply to them. See <see cref="HasEnd"/>.
    /// </summary>
    public bool AllowOverrun
    {
        get => _overrun;
        set
        {
            if (!Set(ref _overrun, value)) return;
            if (!value && Kind == TimerKind.Countdown && _elapsed >= Duration) { _elapsed = Duration; IsRunning = false; }
            Paint(DateTime.Now);
        }
    }
    /// <summary>True for the kinds that reach zero, where <see cref="AllowOverrun"/> applies.</summary>
    public bool HasEnd => Kind != TimerKind.Elapsed;
    public string Shows { get; set; } = "";

    /// <summary>All settings together. A new kind starts from the beginning; else the timer keeps what it has counted.</summary>
    internal TimerSetup Setup
    {
        get => new(Name, Kind, Duration, Target, CueAt, AllowOverrun);
        set
        {
            bool otherKind = Kind != value.Kind;
            (Name, Kind, Duration, Target, CueAt) = (value.Name, value.Kind, value.Duration, value.Target, value.CueAt);
            AllowOverrun = value.AllowOverrun;
            if (otherKind) Reset();
            Edited();
        }
    }

    double _elapsed;
    /// <summary>Countdown to a time only: the seconds that the operator gave or took. A reset ends them.</summary>
    double _shift;
    bool _running, _ended;
    /// <summary>
    /// Countdown to a time only: the value shown while stopped. Null until the first stop or reset, so a new timer
    /// shows the real time left. Running, the timer reads the clock instead.
    /// </summary>
    double? _held;
    public bool IsRunning { get => _running; private set { if (Set(ref _running, value)) { Raise(nameof(PlayGlyph)); Raise(nameof(PlayTip)); Raise(nameof(StateName)); } } }
    public string PlayGlyph => IsRunning ? "" : "";
    public string PlayTip => IsRunning ? $"Pause {Name}" : IsFinished ? $"Restart {Name}" : $"Start {Name}";
    /// <summary>A countdown that holds at 00:00. Start runs it again from its full length.</summary>
    bool IsFinished => Kind == TimerKind.Countdown && !AllowOverrun && _elapsed >= Duration;

    /// <summary>
    /// True when Reset would change the timer: it has counted or raised its end, or, for a stopped countdown to a time,
    /// the time it shows is no longer the real time left.
    /// </summary>
    public bool CanReset => _ended || Kind switch
    {
        TimerKind.CountdownTo => !IsRunning && _held is { } h && Math.Abs(h - Live(DateTime.Now)) >= 1,
        _ => _elapsed != 0,
    } || _shift != 0;

    /// <summary>
    /// Seconds to the target time by the clock, before any hold at zero. The target is the nearest time of day with that
    /// clock reading: a target more than 12 hours behind is tomorrow's, so a countdown to 12:05 AM started at 11:58 PM
    /// shows 7 minutes, not minus 24 hours. In the same way, a target more than 12 hours ahead was yesterday's, so it has
    /// passed and counts below zero.
    /// </summary>
    double Live(DateTime now)
    {
        var left = now.Date + Target - now;
        if (left < TimeSpan.FromHours(-12)) left += TimeSpan.FromDays(1);
        else if (left > TimeSpan.FromHours(12)) left -= TimeSpan.FromDays(1);
        return left.TotalSeconds + _shift;
    }

    /// <summary>
    /// Seconds left for a countdown (negative after zero), or seconds counted for a count up. A stopped countdown to a
    /// time shows where it stopped; Start picks up the clock again.
    /// </summary>
    public double Value(DateTime now)
    {
        var v = Kind switch
        {
            TimerKind.Countdown => Duration - _elapsed,
            TimerKind.CountdownTo => IsRunning ? Live(now) : _held ?? Live(now),
            _ => _elapsed,
        };
        return HasEnd && !AllowOverrun ? Math.Max(0, v) : v;
    }

    double _shown;
    public string Text => Format(_shown);
    public bool IsOverrun => Kind != TimerKind.Elapsed ? _shown < 0 : CueAt > 0 && _shown >= CueAt;
    /// <summary>
    /// The timer's target, only when it has one: the clock time a countdown runs to, or the point a count up runs to.
    /// Empty otherwise. The kind, the screens and the stage cue are setup, not something the operator reads live.
    /// </summary>
    public string TargetText => Kind switch
    {
        TimerKind.CountdownTo => $"Until {DateTime.Today.Add(Target).AddSeconds(_shift):h:mm tt}",
        TimerKind.Elapsed when CueAt > 0 => $"Up to {Format(CueAt)}",
        _ => "",
    };
    public string StateName => $"{Name}, {Text}{(TargetText.Length > 0 ? $", {TargetText.ToLowerInvariant()}" : "")}, {(IsRunning ? "running" : "stopped")}{(IsOverrun ? ", over time" : "")}";

    /// <summary>
    /// Starts counting. A finished countdown starts again from its full length. A countdown to a time jumps to the real
    /// time left, because its target does not move while it is stopped.
    /// </summary>
    public void Start()
    {
        if (IsFinished) { _elapsed = 0; _ended = false; }
        IsRunning = true;
        Paint(DateTime.Now);
    }

    /// <summary>Pauses counting. A countdown to a time keeps showing the time left when it stopped.</summary>
    public void Stop()
    {
        if (Kind == TimerKind.CountdownTo) _held = Live(DateTime.Now);
        IsRunning = false;
        Paint(DateTime.Now);
    }

    public void Toggle() { if (IsRunning) Stop(); else Start(); }

    /// <summary>
    /// Goes back to the start and allows the end to fire again; a running timer keeps running from there. A countdown to
    /// a time cannot go back past the clock, so a reset shows the real time left now.
    /// </summary>
    public void Reset()
    {
        _elapsed = _shift = 0;
        _ended = false;
        if (Kind == TimerKind.CountdownTo) _held = Live(DateTime.Now);
        Raise(nameof(TargetText));
        Paint(DateTime.Now);
    }

    /// <summary>
    /// Gives a timer more seconds, or takes some with a minus, until its next reset. A countdown that has reached zero and stopped goes on
    /// when it gets time again.
    /// </summary>
    public void AddTime(double seconds)
    {
        bool stoppedAtEnd = !IsRunning && _ended && !AllowOverrun;
        if (Kind == TimerKind.CountdownTo) { _shift += seconds; if (!IsRunning) _held = (_held ?? Live(DateTime.Now) - seconds) + seconds; }
        else if (Kind == TimerKind.Countdown) _elapsed -= seconds;
        else _elapsed = Math.Max(0, _elapsed + seconds);
        if (HasEnd && Value(DateTime.Now) > 0) { _ended = false; if (stoppedAtEnd) IsRunning = true; }
        Raise(nameof(TargetText));
        Paint(DateTime.Now);
    }

    /// <summary>Moves the timer on. Returns true once, on the tick that reaches zero.</summary>
    /// <param name="seconds">The seconds since the last tick.</param>
    public bool Tick(DateTime now, int seconds = 1)
    {
        bool counting = IsRunning;
        if (IsRunning && Kind != TimerKind.CountdownTo) _elapsed += seconds;
        var v = Value(now);
        // A countdown that may not pass zero stops there, holding 00:00.
        if (IsRunning && !AllowOverrun && v <= 0 && Kind != TimerKind.Elapsed)
        {
            if (Kind == TimerKind.Countdown) _elapsed = Duration; else _held = 0;
            IsRunning = false;
            v = 0;
        }
        Paint(now);
        bool ends = counting && Kind != TimerKind.Elapsed && !_ended && v <= 0;
        if (ends) _ended = true;
        return ends;
    }

    /// <summary>Call after a change to the kind, the length or the target. The timer keeps what it has counted.</summary>
    public void Edited()
    {
        // A new target shows its real time, not the time that the old one stopped at.
        if (!IsRunning) _held = null;
        if (Value(DateTime.Now) > 0) _ended = false;
        Raise(nameof(HasEnd)); Raise(nameof(TargetText));
        Paint(DateTime.Now);
    }

    /// <summary>The seconds that a running countdown to a time had at its start, because nothing else says what the whole way is.</summary>
    double _whole;

    void Paint(DateTime now)
    {
        _shown = Value(now);
        if (Kind == TimerKind.CountdownTo && IsRunning) _whole = Math.Max(_whole, _shown); else if (!IsRunning) _whole = 0;
        double whole = Kind switch { TimerKind.Countdown => Duration, TimerKind.CountdownTo => _whole, _ => CueAt };
        double part = whole > 0 ? Math.Clamp((HasEnd ? whole - _shown : _shown) / whole, 0, 1) : 0;
        LiveSignals.Timer(Name, part, IsRunning && whole > 0 ? 1 / whole : 0);
        Raise(nameof(Text)); Raise(nameof(IsOverrun)); Raise(nameof(StateName)); Raise(nameof(CanReset)); Raise(nameof(PlayTip));
    }

    public static string Format(double s)
    {
        var neg = s < 0;
        var t = TimeSpan.FromSeconds(Math.Abs(Math.Round(s)));
        var text = t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
        return neg ? "−" + text : text;
    }
}
