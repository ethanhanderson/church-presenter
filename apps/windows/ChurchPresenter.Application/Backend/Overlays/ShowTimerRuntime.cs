namespace ChurchPresenter.Backend.Overlays;

/// <summary>
/// Timer color rule: when the remaining (or elapsed) time crosses <see cref="At"/>, the timer shows <see cref="Color"/> (REQ-STG-032).
/// </summary>
/// <param name="At">Threshold value. Negative values apply during overrun.</param>
/// <param name="Color">Hex color.</param>
public sealed record TimerColorTrigger(TimeSpan At, string Color);

/// <summary>
/// Target runtime timer engine: any number of timers run at once, and one runtime-owned tick drives them
/// (REQ-STG-032, REQ-STG-033). Target replacement for the single-timer state in <c>IShowTimerService</c>. Gap: C615.
/// </summary>
public interface IShowTimerRuntime
{
    /// <summary>Snapshots of every timer that is not stopped, keyed by timer id.</summary>
    IReadOnlyDictionary<string, TimerSnapshot> Running { get; }

    /// <summary>
    /// Starts or resumes a timer.
    /// Ensures: other running timers keep running; unknown id returns false and publishes nothing.
    /// </summary>
    bool Start(string timerId, DateTimeOffset now);

    /// <summary>Stops a timer and keeps its last value. Ensures: unknown id returns false.</summary>
    bool Stop(string timerId);

    /// <summary>Resets a timer to its configured start value. Ensures: unknown id returns false.</summary>
    bool Reset(string timerId);

    /// <summary>
    /// Advances every running timer to <paramref name="now"/>.
    /// Ensures: publishes one <c>ICueDispatcher.SetTimerAsync</c> per timer whose display value or color changed;
    /// a countdown past zero with overrun allowed goes negative; an elapsed timer continues past its end (See I115).
    /// </summary>
    void Tick(DateTimeOffset now);
}

/// <summary>
/// Formats timer values for display (REQ-STG-031, REQ-ADM-041).
/// </summary>
public static class TimerDisplayFormat
{
    /// <summary>
    /// Formats a remaining or elapsed value.
    /// Ensures: <c>mm:ss</c> under one hour, <c>h:mm:ss</c> otherwise; whole seconds (a fraction is cut off); a negative value with
    /// <paramref name="allowsOverrun"/> starts with <c>-</c> (for example <c>-00:05</c>); a negative value without overrun shows <c>00:00</c>.
    /// </summary>
    public static string Format(TimeSpan value, bool allowsOverrun)
    {
        long seconds = (long)value.TotalSeconds;
        if (seconds >= 0)
            return Positive(seconds);

        return allowsOverrun ? "-" + Positive(-seconds) : "00:00";
    }

    /// <summary>
    /// The value a timer shows at <paramref name="now"/>, from the snapshot alone (no pipeline read, no stored end time).
    /// Ensures: a Running countdown shows <see cref="TimerSnapshot.EndsAt"/> minus <paramref name="now"/>, rounded up to a whole second, so zero shows only at the end;
    /// past the end it is negative and <see cref="Format(TimeSpan, bool)"/> applies <paramref name="allowsOverrun"/>; a Running elapsed timer shows <see cref="TimerSnapshot.Elapsed"/> plus
    /// now minus <see cref="TimerSnapshot.StartedAt"/>; every other state shows the value the snapshot holds (<see cref="TimerSnapshot.Remaining"/> for a countdown, <see cref="TimerSnapshot.Elapsed"/> for elapsed).
    /// </summary>
    public static string Format(TimerSnapshot timer, bool allowsOverrun, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(timer);
        return Format(Shown(timer, now), allowsOverrun);
    }

    /// <summary>
    /// The status a reader reports at <paramref name="now"/>. A snapshot is static, so a Running countdown that passed its <see cref="TimerSnapshot.EndsAt"/> still says Running.
    /// Ensures: such a countdown is <see cref="GeneratedTimerStatus.Overrun"/> when <paramref name="allowsOverrun"/>, else <see cref="GeneratedTimerStatus.Completed"/> (it stops at zero); every other snapshot keeps its status.
    /// </summary>
    public static GeneratedTimerStatus StatusAt(TimerSnapshot timer, bool allowsOverrun, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(timer);
        bool pastEnd = timer.Status == GeneratedTimerStatus.Running && timer.Kind != GeneratedTimerKind.ElapsedTime && timer.EndsAt is { } ends && ends <= now;
        if (!pastEnd)
            return timer.Status;

        return allowsOverrun ? GeneratedTimerStatus.Overrun : GeneratedTimerStatus.Completed;
    }

    /// <summary>
    /// Whole seconds left for a countdown (rounded up) at <paramref name="now"/>, or null for an elapsed timer.
    /// Ensures: negative only while an allowed overrun keeps counting; a countdown that cannot overrun stops at 0.
    /// </summary>
    public static long? RemainingSecondsAt(TimerSnapshot timer, bool allowsOverrun, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(timer);
        if (timer.Kind == GeneratedTimerKind.ElapsedTime)
            return null;

        long seconds = (long)Shown(timer, now).TotalSeconds;
        return allowsOverrun ? seconds : Math.Max(0, seconds);
    }

    private static TimeSpan Shown(TimerSnapshot timer, DateTimeOffset now)
    {
        bool running = timer.Status == GeneratedTimerStatus.Running;
        if (timer.Kind == GeneratedTimerKind.ElapsedTime)
            return running && timer.StartedAt is { } started ? timer.Elapsed + (now - started) : timer.Elapsed;

        TimeSpan remaining = running && timer.EndsAt is { } ends ? ends - now : timer.Remaining ?? TimeSpan.Zero;
        return TimeSpan.FromSeconds(Math.Ceiling(remaining.TotalSeconds));
    }

    private static string Positive(long seconds) =>
        seconds >= 3600
            ? TimeSpan.FromSeconds(seconds).ToString(@"h\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture)
            : TimeSpan.FromSeconds(seconds).ToString(@"mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Hides audience messages by their dismiss policy (REQ-STG-040, AC-STG-009). Gap: C618.
/// </summary>
public interface IMessageDismissScheduler
{
    /// <summary>
    /// Registers a shown message.
    /// Requires: <paramref name="dismissMode"/> is <c>manual</c>, <c>afterDuration</c>, or <c>onTimerExpire</c>.
    /// Ensures: <c>manual</c> schedules nothing.
    /// </summary>
    void OnShown(string messageId, string dismissMode, TimeSpan? duration, string? timerId, DateTimeOffset now);

    /// <summary>
    /// Ensures: hides an <c>afterDuration</c> message once its duration has passed; hides an <c>onTimerExpire</c>
    /// message once when its bound timer reaches zero; overrun never shows it again. Hides through <c>ICueDispatcher</c> only.
    /// </summary>
    void OnTick(IReadOnlyDictionary<string, TimerSnapshot> timers, DateTimeOffset now);
}
