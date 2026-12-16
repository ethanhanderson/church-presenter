using ChurchPresenter.Backend.Overlays;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// The one rule that says whether a timer is expired (ended), for event triggers (<see cref="MacroTriggerState.ExpiredTimerIds"/>) and for
/// <see cref="MacroCondition.TimerIs"/> with <see cref="MacroTimerState.Expired"/> (I165, I168).
/// A running countdown carries its end as <see cref="TimerSnapshot.EndsAt"/>, set by the producer from its clock (I166). This rule keeps no state and records no read time.
/// Elapsed, clock, and paused or stopped timers never expire by time.
/// </summary>
public static class MacroTimerExpiry
{
    /// <summary>
    /// The moment a running countdown reaches zero, or null when the timer does not count down by time.
    /// Ensures: non-null only for a Running <see cref="GeneratedTimerKind.Countdown"/>, <see cref="GeneratedTimerKind.CountdownToTime"/>, or
    /// <see cref="GeneratedTimerKind.VideoCountdown"/> snapshot: its <see cref="TimerSnapshot.EndsAt"/>. A snapshot with no <c>EndsAt</c> has no end.
    /// </summary>
    public static DateTimeOffset? EndsAt(TimerSnapshot timer)
    {
        ArgumentNullException.ThrowIfNull(timer);
        return timer.Status == GeneratedTimerStatus.Running && CountsDown(timer.Kind) ? timer.EndsAt : null;
    }

    /// <summary>
    /// Whether the timer is expired at <paramref name="now"/>.
    /// Ensures: true for status Completed or Overrun, or <see cref="TimerSnapshot.IsOverrun"/>; true for a running countdown whose <see cref="EndsAt"/> is at or before
    /// <paramref name="now"/> (it stays true while an allowed overrun keeps it running); false for every other timer. Pure: it reads only its arguments.
    /// </summary>
    public static bool IsExpired(TimerSnapshot timer, DateTimeOffset now) =>
        timer.Status is GeneratedTimerStatus.Completed or GeneratedTimerStatus.Overrun
        || timer.IsOverrun
        || EndsAt(timer) <= now;

    private static bool CountsDown(GeneratedTimerKind kind) =>
        kind is GeneratedTimerKind.Countdown or GeneratedTimerKind.CountdownToTime or GeneratedTimerKind.VideoCountdown;
}
