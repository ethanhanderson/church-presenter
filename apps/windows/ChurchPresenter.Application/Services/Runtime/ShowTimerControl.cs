using System.Globalization;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Models.Show;

namespace ChurchPresenter.Services.Runtime;

/// <summary>What a timer control request does.</summary>
public enum ShowTimerVerb
{
    /// <summary>Start (resume).</summary>
    Start,

    /// <summary>
    /// Stop (pause). Keeps the value of the last snapshot <see cref="IShowTimerControl"/> sent for the timer (while the stored timer is unchanged).
    /// With none (the timer never ran through the control), it shows the configured start value: running progress belongs to the timer runtime (C615).
    /// </summary>
    Stop,

    /// <summary>Reset to the start value without starting.</summary>
    Reset,

    /// <summary>Reset, then start, as one change.</summary>
    ResetAndStart,
}

/// <summary>
/// A one-run override of a timer's stored configuration. Null fields keep the stored value. The override lasts until the next Reset or
/// ResetAndStart without an override, or the next stored edit of the timer; it is never written to <c>Show.json</c> (I166, I167).
/// </summary>
/// <param name="Kind">Null, <c>countdown</c>, <c>countdownToTime</c>, or <c>elapsed</c>.</param>
/// <param name="DurationSeconds">Countdown length, 0 or more. Used by <c>countdown</c>.</param>
/// <param name="TargetTime">Local time of day for <c>countdownToTime</c>. Required with an explicit kind countdownToTime. Forbidden with an explicit kind that is not countdownToTime. With no kind it applies only when the stored kind is countdownToTime; with none, the stored target time is used.</param>
/// <param name="AllowOverrun">Whether the timer keeps counting past zero.</param>
public sealed record ShowTimerOverride(string? Kind = null, int? DurationSeconds = null, TimeOnly? TargetTime = null, bool? AllowOverrun = null);

/// <summary>One timer change with its source and correlation id (C807).</summary>
/// <param name="TimerId">Stored timer id.</param>
/// <param name="Verb">What to do.</param>
/// <param name="Source">Who asks (a macro source carries the macro id and the trigger actor, I162).</param>
/// <param name="CorrelationId">The run correlation id, or null.</param>
/// <param name="Override">Applied with Reset or ResetAndStart only; with Start or Stop it is InvalidOverride.</param>
public sealed record ShowTimerControlRequest(
    string TimerId,
    ShowTimerVerb Verb,
    LiveCommandSource Source,
    string? CorrelationId = null,
    ShowTimerOverride? Override = null);

/// <summary>Why a timer control request failed.</summary>
public enum ShowTimerControlError
{
    /// <summary>Done.</summary>
    None,

    /// <summary>No stored timer has the id.</summary>
    UnknownTimer,

    /// <summary>The override breaks a rule: an unknown kind, a negative duration, countdownToTime with no target time, or an override with Start or Stop.</summary>
    InvalidOverride,

    /// <summary>The timer snapshot dispatch failed; the receipt text is in the detail.</summary>
    DispatchFailed,
}

/// <summary>The result of a timer control request.</summary>
/// <param name="Error">None on success.</param>
/// <param name="Detail">Plain words, or null.</param>
public sealed record ShowTimerControlResult(ShowTimerControlError Error, string? Detail = null);

/// <summary>
/// The timer path for macros that need overrides and run correlation (C807). Decision: <see cref="IShowTimerService"/> does not
/// change; it keeps the stored definitions and the operator path. This port reads the stored timer from it, applies the override in memory, builds the
/// one timer snapshot command, and sends it through <see cref="ICueDispatcher"/> with the request source and correlation id. With
/// <see cref="IShowTimerService"/> it is one of the two Runtime services allowed to build a timer snapshot (I166). The macro timer handler uses it for an override;
/// a timer action without an override, and slide actions, still use <see cref="IShowTimerService"/>.
/// Gap: C807 (the snapshot has no allow-overrun field, so an override of <c>AllowOverrun</c> is checked and kept but not shown until C615).
/// </summary>
public interface IShowTimerControl
{
    /// <summary>
    /// Ensures: the override is checked first: an invalid override gives InvalidOverride and changes nothing, whatever the timer id; then an
    /// unknown timer id gives UnknownTimer and changes nothing. The first check covers an override with Start or Stop, an unknown kind, a negative duration,
    /// an explicit kind countdownToTime with no <see cref="ShowTimerOverride.TargetTime"/>, and a target time with an explicit kind other than countdownToTime.
    /// After the timer is found: a target time with no kind where the stored kind is not countdownToTime, and a stored countdownToTime timer with no usable target time, are InvalidOverride too.
    /// Ensures: the timer change reaches the pipeline as one timer snapshot command whose <c>Source</c> is <c>request.Source</c> and whose
    /// <c>CorrelationId</c> is <c>request.CorrelationId</c>; ResetAndStart is one change, not two. Reset gives status Stopped, ResetAndStart and Start give Running, Stop gives Paused.
    /// Ensures: an override with kind countdownToTime counts down to the next occurrence of the target time in local time: today when the time is not before now, else tomorrow;
    /// elapsed counts up from 0 (<c>Remaining</c> null); countdown shows the duration. The override is never written to configuration (I167).
    /// Ensures: a Start or Stop without an override reuses the override of the last Reset or ResetAndStart for that timer while the stored timer is unchanged; a Reset or ResetAndStart without an override ends it.
    /// Ensures: a Start after a Stop (the last snapshot is Paused, stored timer unchanged) resumes: a countdown ends at now plus the kept <c>Remaining</c>; an elapsed timer keeps <c>Elapsed</c> and counts from now. ResetAndStart restarts from the start value.
    /// Ensures: a failed or missing dispatch receipt gives DispatchFailed. Never throws for bad input; a cancelled token throws <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<ShowTimerControlResult> ApplyAsync(ShowTimerControlRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads the stored timer from <see cref="IShowTimerService"/> and sends one timer snapshot through <see cref="ICueDispatcher"/> (C807, I166).
/// Registered by the host (<c>MacroServiceRegistration</c>). The clock defaults to <see cref="TimeProvider.System"/>.
/// </summary>
public sealed class ShowTimerControl(IShowTimerService timers, ICueDispatcher dispatcher, TimeProvider? clock = null) : IShowTimerControl
{
    private const string CountdownToTime = ShowTimerOverrideRules.CountdownToTime;

    private readonly IShowTimerService _timers = timers ?? throw new ArgumentNullException(nameof(timers));
    private readonly ICueDispatcher _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Remembered> _remembered = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Fingerprint, TimerSnapshot Snapshot)> _lastShown = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task<ShowTimerControlResult> ApplyAsync(ShowTimerControlRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (CheckShape(request) is { } shapeProblem)
            return new ShowTimerControlResult(ShowTimerControlError.InvalidOverride, shapeProblem);

        IReadOnlyList<ShowTimerDefinition> stored = await _timers.GetTimersAsync(cancellationToken).ConfigureAwait(false);
        ShowTimerDefinition? definition = stored.FirstOrDefault(item => string.Equals(item.Id, request.TimerId, StringComparison.OrdinalIgnoreCase));
        if (definition is null)
            return new ShowTimerControlResult(ShowTimerControlError.UnknownTimer, $"timer '{request.TimerId}' does not exist");

        Effective? effective = Resolve(request, definition, out string? problem);
        if (effective is null)
            return new ShowTimerControlResult(ShowTimerControlError.InvalidOverride, problem);

        TimerSnapshot snapshot = SnapshotFor(request.Verb, definition, effective);
        LiveCommand command = LiveCommandExecutor.SetTimer(snapshot, request.Source) with { CorrelationId = request.CorrelationId };
        DispatchReceipt? receipt = await _dispatcher.DispatchAsync(command, cancellationToken).ConfigureAwait(false);
        if (receipt is not { Succeeded: true })
            return new ShowTimerControlResult(ShowTimerControlError.DispatchFailed, receipt?.Error ?? "dispatch returned no receipt");

        lock (_gate)
            _lastShown[definition.Id] = (Fingerprint(definition), snapshot);
        return new ShowTimerControlResult(ShowTimerControlError.None);
    }

    // Stop keeps the last shown value; every other verb (and a Stop with nothing shown) builds the value from the effective timer.
    private TimerSnapshot SnapshotFor(ShowTimerVerb verb, ShowTimerDefinition definition, Effective effective)
    {
        if (verb is ShowTimerVerb.Stop or ShowTimerVerb.Start && LastShown(definition) is { } last)
        {
            if (verb == ShowTimerVerb.Stop)
                return Pause(last, effective.AllowOverrun);

            // A Start after a Stop resumes from the value the Stop kept.
            if (last.Status == GeneratedTimerStatus.Paused)
                return Resume(last, effective.AllowOverrun);
        }

        return BuildSnapshot(definition, effective, StatusOf(verb));
    }

    private TimerSnapshot? LastShown(ShowTimerDefinition definition)
    {
        lock (_gate)
            return _lastShown.TryGetValue(definition.Id, out var last) && last.Fingerprint == Fingerprint(definition) ? last.Snapshot : null;
    }

    // A resume keeps the paused value: a countdown ends at now plus Remaining; an elapsed timer keeps Elapsed and counts from now.
    private TimerSnapshot Resume(TimerSnapshot paused, bool allowOverrun)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        bool elapsed = paused.Kind == GeneratedTimerKind.ElapsedTime;
        TimeSpan remaining = paused.Remaining ?? TimeSpan.Zero;
        return paused with
        {
            Status = GeneratedTimerStatus.Running,
            StartedAt = now,
            EndsAt = elapsed ? null : now + remaining,
            DisplayValue = TimerDisplayFormat.Format(elapsed ? paused.Elapsed : remaining, allowOverrun),
        };
    }

    private static string? CheckShape(ShowTimerControlRequest request)
    {
        if (request.Override is not { } over)
            return null;

        return request.Verb is ShowTimerVerb.Start or ShowTimerVerb.Stop
            ? "an override applies only with Reset or ResetAndStart"
            : CheckKindAndTarget(over);
    }

    private static string? CheckKindAndTarget(ShowTimerOverride over)
    {
        if (over.Kind is { } kind && !ShowTimerOverrideRules.IsKnownKind(kind))
            return $"unknown timer kind '{kind}'";

        if (over.DurationSeconds < 0)
            return "durationSeconds must not be negative";

        return ShowTimerOverrideRules.TargetProblem(over.Kind, over.TargetTime, strict: false);
    }

    // Reset and ResetAndStart set the timer up (with or without an override); Start and Stop reuse what the last setup left.
    private Effective? Resolve(ShowTimerControlRequest request, ShowTimerDefinition stored, out string? problem)
    {
        string fingerprint = Fingerprint(stored);
        bool setup = request.Verb is ShowTimerVerb.Reset or ShowTimerVerb.ResetAndStart;
        if (!setup && TryRecall(stored.Id, fingerprint, out Effective? recalled))
        {
            problem = null;
            return recalled;
        }

        Effective? effective = FromStored(request.Override, stored, out problem);
        if (effective is not null && setup)
            Remember(stored.Id, fingerprint, request.Override is null ? null : effective);

        return effective;
    }

    private static Effective? FromStored(ShowTimerOverride? over, ShowTimerDefinition stored, out string? problem)
    {
        string kind = over?.Kind ?? ShowControlsModelHelpers.ToTimerKindKey(ShowControlsModelHelpers.ParseTimerKind(stored.Kind));
        TimeOnly? target = over?.TargetTime ?? ParseStoredTarget(stored.TargetTime);
        problem = StoredProblem(over, kind, target);
        return problem is null
            ? new Effective(kind, Math.Max(0, over?.DurationSeconds ?? stored.DurationSeconds), kind == CountdownToTime ? target : null, over?.AllowOverrun ?? stored.AllowsOverrun)
            : null;
    }

    private static string? StoredProblem(ShowTimerOverride? over, string kind, TimeOnly? target)
    {
        if (over?.TargetTime is not null && kind != CountdownToTime)
            return $"a target time is only for countdownToTime, not '{kind}'";

        return kind == CountdownToTime && target is null ? "countdownToTime needs a target time" : null;
    }

    private static TimeOnly? ParseStoredTarget(string? text) =>
        TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out TimeOnly parsed) ? parsed : null;

    // A pause keeps the value shown at this moment and clears StartedAt and EndsAt. A snapshot that was not running keeps its value as it is.
    private TimerSnapshot Pause(TimerSnapshot last, bool allowOverrun)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        if (last.Status != GeneratedTimerStatus.Running)
            return last with { Status = GeneratedTimerStatus.Paused, StartedAt = null, EndsAt = null };

        bool elapsed = last.Kind == GeneratedTimerKind.ElapsedTime;
        TimeSpan elapsedNow = elapsed && last.StartedAt is { } started ? last.Elapsed + (now - started) : last.Elapsed;
        TimeSpan? remaining = !elapsed && last.EndsAt is { } ends ? TimeSpan.FromSeconds(Math.Ceiling((ends - now).TotalSeconds)) : last.Remaining;
        return last with
        {
            Status = GeneratedTimerStatus.Paused,
            Elapsed = elapsedNow,
            Remaining = remaining,
            DisplayValue = TimerDisplayFormat.Format(elapsed ? elapsedNow : remaining ?? TimeSpan.Zero, allowOverrun),
            StartedAt = null,
            EndsAt = null,
        };
    }

    private TimerSnapshot BuildSnapshot(ShowTimerDefinition stored, Effective effective, GeneratedTimerStatus status)
    {
        bool elapsed = effective.Kind == "elapsed";
        bool running = status == GeneratedTimerStatus.Running;
        DateTimeOffset now = _clock.GetUtcNow();
        TimeSpan remaining = effective.Kind == CountdownToTime
            ? ShowTimerOverrideRules.UntilNext(_clock, effective.TargetTime!.Value)
            : TimeSpan.FromSeconds(effective.DurationSeconds);
        return new TimerSnapshot
        {
            Id = stored.Id,
            Name = stored.Name,
            Kind = ShowControlsModelHelpers.ParseTimerKind(effective.Kind),
            Status = status,
            Elapsed = TimeSpan.Zero,
            Remaining = elapsed ? null : remaining,
            DisplayValue = TimerDisplayFormat.Format(elapsed ? TimeSpan.Zero : remaining, effective.AllowOverrun),
            IsOverrun = false,
            StartedAt = running ? now : null,
            EndsAt = running && !elapsed ? now + remaining : null,
        };
    }

    private static GeneratedTimerStatus StatusOf(ShowTimerVerb verb) => verb switch
    {
        ShowTimerVerb.Start or ShowTimerVerb.ResetAndStart => GeneratedTimerStatus.Running,
        ShowTimerVerb.Stop => GeneratedTimerStatus.Paused,
        _ => GeneratedTimerStatus.Stopped,
    };

    private static string Fingerprint(ShowTimerDefinition stored) =>
        string.Join('|', stored.Kind, stored.DurationSeconds, stored.TargetTime, stored.AllowsOverrun, stored.Name);

    private bool TryRecall(string timerId, string fingerprint, out Effective? effective)
    {
        lock (_gate)
        {
            if (_remembered.TryGetValue(timerId, out Remembered? known) && known.Fingerprint == fingerprint)
            {
                effective = known.Effective;
                return true;
            }
        }

        effective = null;
        return false;
    }

    private void Remember(string timerId, string fingerprint, Effective? effective)
    {
        lock (_gate)
        {
            if (effective is null)
                _remembered.Remove(timerId);
            else
                _remembered[timerId] = new Remembered(fingerprint, effective);
        }
    }

    private sealed record Effective(string Kind, int DurationSeconds, TimeOnly? TargetTime, bool AllowOverrun);

    private sealed record Remembered(string Fingerprint, Effective Effective);
}
