namespace ChurchPresenter.Services.Runtime;

/// <summary>
/// The timer override kind rules that the macro timer handler and <see cref="ShowTimerControl"/> share (C807).
/// Strict callers (the macro handler and the macro schema) need an explicit kind countdownToTime for a target time.
/// Lenient callers (<see cref="ShowTimerControl"/>, for direct callers) also take a target time with no kind, and check it against the stored kind later.
/// </summary>
internal static class ShowTimerOverrideRules
{
    /// <summary>The kind that takes a target time.</summary>
    public const string CountdownToTime = "countdownToTime";

    private static readonly string[] KnownKinds = ["countdown", CountdownToTime, "elapsed"];

    /// <summary>Whether <paramref name="kind"/> is <c>countdown</c>, <c>countdownToTime</c>, or <c>elapsed</c> (ordinal).</summary>
    public static bool IsKnownKind(string kind) => KnownKinds.Contains(kind, StringComparer.Ordinal);

    /// <summary>
    /// The problem with a kind and target time pair, or null. Requires: <paramref name="kind"/> is null or known.
    /// Ensures: kind countdownToTime with no target is a problem; a target with another kind is a problem; a target with a null kind is a problem only when <paramref name="strict"/>.
    /// </summary>
    public static string? TargetProblem(string? kind, TimeOnly? target, bool strict)
    {
        if (kind == CountdownToTime)
            return target is null ? "countdownToTime needs a target time" : null;

        if (target is null)
            return null;

        return kind is not null ? $"a target time is only for countdownToTime, not '{kind}'"
            : strict ? "a target time needs kind countdownToTime" : null;
    }
    /// <summary>
    /// The time from now until the next occurrence of <paramref name="target"/> in the clock's local zone.
    /// Ensures: today when the target is not before now, else tomorrow; uses the zone rules, so a target in a spring-forward gap falls at the first valid moment after the gap,
    /// and a target in a fall-back repeat falls at its first occurrence that has not passed.
    /// </summary>
    public static TimeSpan UntilNext(TimeProvider clock, TimeOnly target)
    {
        TimeZoneInfo zone = clock.LocalTimeZone;
        DateTimeOffset now = clock.GetUtcNow();
        DateTime today = TimeZoneInfo.ConvertTime(now, zone).Date;
        for (int day = 0; day < 3; day++)
        {
            DateTime wall = today.AddDays(day) + target.ToTimeSpan();
            foreach (DateTimeOffset instant in Instants(zone, wall))
            {
                if (instant >= now)
                    return instant - now;
            }
        }

        return TimeSpan.Zero;
    }

    private static IEnumerable<DateTimeOffset> Instants(TimeZoneInfo zone, DateTime wall)
    {
        wall = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
        if (zone.IsAmbiguousTime(wall))
            return zone.GetAmbiguousTimeOffsets(wall).Select(offset => new DateTimeOffset(wall, offset)).OrderBy(instant => instant);

        // An invalid (gap) time takes the zone's standard offset, which lands after the gap.
        return [new DateTimeOffset(wall, zone.GetUtcOffset(wall))];
    }
}
