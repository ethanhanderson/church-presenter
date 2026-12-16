using System.Threading.Channels;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Services.Pipeline;
using ChurchPresenter.Services.Runtime;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// Starts macros from startup and from <see cref="MacroEventTrigger"/> records. A long-lived service started by the host
/// after the shared configuration and the layer stack load.
/// Ensures: event triggers fire on state edges (a diff of two <see cref="MacroTriggerState"/> values), at most once per
/// <see cref="MacroEventTrigger.MinInterval"/> (clamped up to <see cref="MacroLimits.MinTriggerInterval"/>) (I168). The last-fire
/// time is kept per <see cref="MacroTriggerKey"/> (macro id, trigger index in <see cref="MacroDefinition.EventTriggers"/>) and survives library reloads.
/// </summary>
public interface IMacroTriggerService : IDisposable
{
    /// <summary>
    /// Starts listening.
    /// Phase 1 (built): FIRST awaits <c>IMacroLibraryService.LoadAsync</c>, then starts the RunOnStartup macros only.
    /// Ensures (Phase 3): BEFORE the startup macros, captures a baseline with <see cref="IMacroTriggerStateSource.Capture"/> (the
    /// baseline fires nothing) and subscribes to <see cref="IMacroTriggerStateSource.Changed"/>, so an event that a startup macro causes can fire a trigger.
    /// Ensures (Phase 3): each <see cref="IMacroTriggerStateSource.Changed"/> only enqueues; ONE consumer on the thread pool takes the queue in order,
    /// captures the new state, calls <see cref="Detect"/>(previous, new, <c>TimeProvider.GetUtcNow()</c>), and starts each fired macro with
    /// <c>IMacroAutomationService.Start(new MacroRunRequest(macroId, MacroTriggerKind.Event, "{triggerKind}:{triggerIndex}"))</c>. The consumer runs with
    /// execution-context flow suppressed, so <c>MacroRunContext.Ambient</c> is null for an event start: a macro that causes its own trigger is NOT rejected
    /// as MacroCycle (I126). The clamped <see cref="MacroEventTrigger.MinInterval"/>, the macro's <see cref="MacroRetriggerPolicy"/>, and
    /// <see cref="MacroLimits.MaxConcurrentRuns"/> bound it (I168; the loop guard). A Rejected or Ignored start is not an error of the service.
    /// Ensures: starts every <see cref="MacroDefinition.RunOnStartup"/> macro once with <c>IMacroAutomationService.Start</c>
    /// and trigger Startup, in catalog order (<c>MacroCatalogOrder.MembersOf(catalog, null)</c>), without awaiting their ends,
    /// then returns. A Rejected or failed startup macro does not stop the others.
    /// Ensures: honours <paramref name="cancellationToken"/> (a cancel before a Start leaves the remaining startup macros unstarted). A second call does nothing.
    /// Ensures (Phase 3): <see cref="IDisposable.Dispose"/> unsubscribes and ends the consumer; queued changes are dropped.
    /// </summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Compares the previous and the new state and returns the triggers that fire, for tests and for the consumer of events.
    /// Requires: one caller at a time (the service's single consumer, or a test); it changes the last-fire map.
    /// Ensures: deterministic for the same inputs and the same last-fire times; walks <c>MacroCatalogOrder.MembersOf(IMacroLibraryService.Current, null)</c>
    /// and each macro's <see cref="MacroDefinition.EventTriggers"/> in stored order; records the fire time of each trigger it returns in
    /// <see cref="MacroTriggerFireLog"/>; edge-triggered (a layer that stays empty fires LayerBecameEmpty once);
    /// a trigger that fired less than its clamped interval (<see cref="MacroTriggerFireLog.ClampInterval"/>) before <paramref name="now"/> is left out (I168).
    /// A returned trigger uses up its interval even when the engine then ignores or rejects the start.
    /// Ensures: <see cref="MacroEventTrigger.VariableChanged.When"/> is evaluated against <c>after.Variables</c> only (I165).
    /// Ensures: <see cref="MacroEventTrigger.AtTime"/> fires when an occurrence of its time on a listed day lies in (<c>before.LocalTime</c>, <c>after.LocalTime</c>]
    /// (across midnight too) and is at most <see cref="MacroLimits.AtTimeGrace"/> before <c>after.LocalTime</c> (no late fire after sleep or a long stall).
    /// Ensures: <see cref="MacroEventTrigger.TimerEnded"/> fires when a timer id enters <see cref="MacroTriggerState.ExpiredTimerIds"/> (once per end: a restart makes a new snapshot that leaves the set, so the next end is a new edge).
    /// Ensures: <see cref="MacroEventTrigger.PresentationWentLive"/> compares the live (presentation, slide) pair of a layer: taking the slide that is already live again is no edge and does not fire (intended).
    /// Ensures: a state with <see cref="MacroTriggerState.IsReadable"/> false (either side) fires nothing.
    /// Ensures: macros in <see cref="MacroCatalog.Unreadable"/> never fire. Never throws for any state pair.
    /// </summary>
    IReadOnlyList<(string MacroId, MacroEventTrigger Trigger)> Detect(MacroTriggerState before, MacroTriggerState after, DateTimeOffset now);
}

/// <summary>
/// The inputs event triggers compare. Built by <see cref="IMacroTriggerStateSource.Capture"/> from <c>ILiveSessionQueryService.Current</c> (slots,
/// active Look, timers; C815), <see cref="IMacroVariableStore.Snapshot"/>, and <c>TimeProvider.GetLocalNow()</c>.
/// </summary>
/// <param name="OccupiedLayerIds">Layers with a payload and no clear override.</param>
/// <param name="LiveContentByLayer">Per layer, the live presentation path and slide id.</param>
/// <param name="ActiveLookId">Active Look id.</param>
/// <param name="ExpiredTimerIds">Timers that <see cref="MacroTimerExpiry.IsExpired"/> says are expired (Completed or Overrun, or a running countdown at or past zero).</param>
/// <param name="Variables">Variable values.</param>
/// <param name="LocalTime">Local clock time (the "now" of <see cref="MacroEventTrigger.AtTime"/>).</param>
public sealed record MacroTriggerState(
    IReadOnlySet<string> OccupiedLayerIds,
    IReadOnlyDictionary<string, (string PresentationPath, string SlideId)> LiveContentByLayer,
    string ActiveLookId,
    IReadOnlySet<string> ExpiredTimerIds,
    IReadOnlyDictionary<string, MacroValue> Variables,
    DateTimeOffset LocalTime)
{
    /// <summary>
    /// False when <see cref="IMacroTriggerStateSource.Capture"/> could not read the sources. Such a state is never diffed: the service keeps its
    /// previous readable state, and <see cref="IMacroTriggerService.Detect"/> returns nothing for it, so a failed read makes no false edge.
    /// </summary>
    public bool IsReadable { get; init; } = true;
}

/// <summary>
/// Implements <see cref="IMacroTriggerService"/>. In DI; <see cref="StartAsync"/> starts the startup macros and, when a state source is given, watches events.
/// Event watching reads states only through <paramref name="stateSource"/> (optional and not registered until the host unit adds it, so DI keeps resolving
/// and Phase 1 behaviour stays). <paramref name="timers"/> and <paramref name="variables"/> are not read: timer and variable states come from the state
/// source (C815). They stay in the constructor so DI and the existing callers keep resolving; a later change removes them.
/// </summary>
// Constructor parameters kept for compatibility are not read; remove this pragma when they are removed.
#pragma warning disable CS9113
public sealed class MacroTriggerService(
    IMacroLibraryService library,
    IMacroAutomationService macros,
    ILiveSessionQueryService liveSession,
    IShowTimerService timers,
    IMacroVariableStore variables,
    TimeProvider time,
    IMacroTriggerStateSource? stateSource = null) : IMacroTriggerService
{
    private readonly MacroTriggerFireLog _log = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Channel<bool> _queue = Channel.CreateUnbounded<bool>(new UnboundedChannelOptions { SingleReader = true });
    private MacroTriggerState? _previous;
    private Task? _consumer;
    private long _prunedVersion = -1;
    private int _started;
    private int _disposed;

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
            return;

        MacroCatalog catalog;
        try
        {
            catalog = await library.LoadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // A failed load starts nothing, so a later call may try again.
            Volatile.Write(ref _started, 0);
            throw;
        }

        if (Volatile.Read(ref _disposed) == 1)
            return;

        BeginEventWatch();
        foreach (MacroDefinition macro in MacroCatalogOrder.MembersOf(catalog, null))
        {
            if (cancellationToken.IsCancellationRequested || Volatile.Read(ref _disposed) == 1)
                return;

            if (macro.RunOnStartup)
                StartRequest(new MacroRunRequest(macro.Id, MacroTriggerKind.Startup), cancellationToken);
        }
    }

    // Subscribes first, then captures the baseline: a change between the two only makes a later diff, never a lost one.
    // The baseline fires nothing. The consumer starts with execution-context flow suppressed, so no AsyncLocal run chain reaches it.
    // The suppression must begin and end on one thread, so this method has no await. A Dispose that wins any race leaves nothing subscribed.
    private void BeginEventWatch()
    {
        if (stateSource is null)
            return;

        stateSource.Changed += OnStateChanged;
        if (Volatile.Read(ref _disposed) == 1 || !TryCaptureBaseline() || !TryStartConsumer())
            stateSource.Changed -= OnStateChanged;
    }

    // An unreadable baseline is no baseline: the first readable state becomes it and fires nothing.
    private bool TryCaptureBaseline()
    {
        try
        {
            MacroTriggerState baseline = stateSource!.Capture();
            _previous = baseline.IsReadable ? baseline : null;
            return true;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"MacroTriggerService baseline failed: {exception}");
            return false;
        }
    }

    private bool TryStartConsumer()
    {
        CancellationToken token;
        try
        {
            token = _lifetime.Token;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        using (ExecutionContext.SuppressFlow())
            Volatile.Write(ref _consumer, Task.Run(() => ConsumeAsync(token), CancellationToken.None));

        return true;
    }

    private void OnStateChanged(object? sender, EventArgs e) => _queue.Writer.TryWrite(true);

    // Everything queued so far is one change: the consumer reads the state once after it drains the queue.
    private async Task ConsumeAsync(CancellationToken token)
    {
        ChannelReader<bool> reader = _queue.Reader;
        try
        {
            while (await reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                Drain(reader);
                if (token.IsCancellationRequested)
                    return;

                ProcessChange();
            }
        }
        catch (OperationCanceledException)
        {
            // Dispose ends the consumer; queued changes are dropped.
        }
    }

    private static void Drain(ChannelReader<bool> reader)
    {
        while (reader.TryRead(out _))
        {
        }
    }

    // An unreadable state is never diffed: the last readable state stays the previous one, so a failed read makes no false edge.
    private void ProcessChange()
    {
        try
        {
            MacroTriggerState next = stateSource!.Capture();
            if (!next.IsReadable)
                return;

            MacroTriggerState previous = _previous ?? next;
            _previous = next;
            foreach (FiredTrigger fired in DetectCore(previous, next, time.GetUtcNow()))
            {
                if (_lifetime.IsCancellationRequested)
                    return;

                StartRequest(new MacroRunRequest(fired.MacroId, MacroTriggerKind.Event, $"{KindName(fired.Trigger)}:{fired.Index}"), CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            // One bad change must not end the consumer.
            System.Diagnostics.Debug.WriteLine($"MacroTriggerService change failed: {exception}");
        }
    }

    // The discriminator of the JSON file: the record name in camelCase.
    private static string KindName(MacroEventTrigger trigger)
    {
        string name = trigger.GetType().Name;
        return string.Concat(char.ToLowerInvariant(name[0]).ToString(), name.AsSpan(1));
    }

    // One failing macro start must not stop the others, so every failure stays inside this method.
    private void StartRequest(MacroRunRequest request, CancellationToken cancellationToken)
    {
        try
        {
            MacroRunHandle handle = macros.Start(request, cancellationToken);
            _ = handle.Completion.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        catch (Exception)
        {
            // A macro that cannot start is not an error of the service.
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<(string MacroId, MacroEventTrigger Trigger)> Detect(MacroTriggerState before, MacroTriggerState after, DateTimeOffset now) =>
        DetectCore(before, after, now).Select(fired => (fired.MacroId, fired.Trigger)).ToList();

    private List<FiredTrigger> DetectCore(MacroTriggerState before, MacroTriggerState after, DateTimeOffset now)
    {
        var fired = new List<FiredTrigger>();
        if (!before.IsReadable || !after.IsReadable)
            return fired;

        try
        {
            MacroCatalog catalog = library.Current;
            PruneLog(catalog);
            foreach (MacroDefinition macro in MacroCatalogOrder.MembersOf(catalog, null))
                CollectFired(macro, before, after, now, fired);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"MacroTriggerService.Detect failed: {exception}");
        }

        return fired;
    }

    // The fire log survives a reload of a macro, but a macro that left the catalog takes its keys with it.
    private void PruneLog(MacroCatalog catalog)
    {
        if (catalog.Version == _prunedVersion)
            return;

        _log.Prune(id => catalog.Macros.ContainsKey(id));
        _prunedVersion = catalog.Version;
    }

    // The edge is checked before the fire log, so a level never uses up an interval. One broken macro does not hide the others.
    private void CollectFired(MacroDefinition macro, MacroTriggerState before, MacroTriggerState after, DateTimeOffset now, List<FiredTrigger> fired)
    {
        try
        {
            for (int index = 0; index < macro.EventTriggers.Count; index++)
            {
                MacroEventTrigger trigger = macro.EventTriggers[index];
                if (Fires(new MacroTriggerKey(macro.Id, index), trigger, before, after, now))
                    fired.Add(new FiredTrigger(macro.Id, index, trigger));
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"MacroTriggerService.Detect skipped macro {macro.Id}: {exception}");
        }
    }

    // An atTime occurrence (date and time) fires once even when the wall clock passes it twice (a fall-back hour).
    private bool Fires(MacroTriggerKey key, MacroEventTrigger trigger, MacroTriggerState before, MacroTriggerState after, DateTimeOffset now)
    {
        TimeSpan interval = MacroTriggerFireLog.ClampInterval(trigger.MinInterval);
        if (trigger is MacroEventTrigger.AtTime atTime)
        {
            DateTime? occurrence = MacroTriggerEdges.AtTimeOccurrence(atTime, before.LocalTime, after.LocalTime);
            return occurrence is { } at && _log.TryFireOccurrence(key, at, interval, now);
        }

        return MacroTriggerEdges.Occurred(trigger, before, after, WhenHolds) && _log.TryFire(key, interval, now);
    }

    // The ordinary condition evaluator over the new variables only: a variable-only condition reads nothing else (I165).
    private bool WhenHolds(MacroCondition when, MacroTriggerState after) =>
        new MacroConditionEvaluator(liveSession, NoReferences.Instance, new StateVariables(after.Variables), time).Evaluate(when);

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        stateSource?.Changed -= OnStateChanged;
        _lifetime.Cancel();
        _queue.Writer.TryComplete();
        WaitForConsumer();
        _lifetime.Dispose();
    }

    // A bounded wait: the consumer ends at its next cancel check, and a macro start that hangs must not hang Dispose.
    private void WaitForConsumer()
    {
        try
        {
            Volatile.Read(ref _consumer)?.Wait(TimeSpan.FromSeconds(1));
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"MacroTriggerService consumer ended with: {exception}");
        }
    }

    private readonly record struct FiredTrigger(string MacroId, int Index, MacroEventTrigger Trigger);

    /// <summary>Read-only variables over one trigger state.</summary>
    private sealed class StateVariables(IReadOnlyDictionary<string, MacroValue> values) : IMacroVariableStore
    {
        public event EventHandler<string>? Changed
        {
            add { }
            remove { }
        }

        public MacroValue Get(string name) => MacroTriggerEdges.Lookup(values, name);

        public IReadOnlyDictionary<string, MacroValue> Snapshot() => values;

        public void Apply(string name, MacroVariableOperation operation, MacroValue value) => throw new NotSupportedException();

        public string Expand(string template) => throw new NotSupportedException();
    }

    /// <summary>A reference catalog that knows nothing: a trigger condition holds variable leaves only, so it is never asked.</summary>
    private sealed class NoReferences : IMacroReferenceCatalog
    {
        public static readonly NoReferences Instance = new();

        public bool LayerExists(string layerId) => false;

        public bool LayerEnabled(string layerId) => false;

        public ChurchPresenter.Backend.Rendering.OutputLayerKind? LayerRole(string layerId) => null;

        public bool ClearGroupExists(string clearGroupId) => false;

        public bool LookExists(string lookId) => false;

        public bool StageScreenExists(string screenId) => false;

        public bool StageLayoutExists(string screenId, string layoutId) => false;

        public bool TimerExists(string timerId) => false;

        public bool MessageExists(string messageId) => false;

        public bool PropExists(string propId) => false;

        public bool AudioCueExists(string audioCueId) => false;

        public bool MediaItemExists(string mediaItemId) => false;

        public bool LiveInputExists(string inputId) => false;

        public bool PlaylistExists(string playlistId) => false;

        public bool PlaylistItemExists(string playlistId, string itemId) => false;
    }
}
#pragma warning restore CS9113

/// <summary>The edge rules of the event trigger kinds. Pure: a trigger and two states give true or false, and nothing else is read.</summary>
internal static class MacroTriggerEdges
{
    /// <summary>Whether <paramref name="trigger"/> has an edge between the two states. <paramref name="whenHolds"/> evaluates a <c>When</c> against the new state.</summary>
    public static bool Occurred(MacroEventTrigger trigger, MacroTriggerState before, MacroTriggerState after, Func<MacroCondition, MacroTriggerState, bool> whenHolds) => trigger switch
    {
        MacroEventTrigger.TimerEnded timer => Entered(after.ExpiredTimerIds, before.ExpiredTimerIds, timer.TimerId),
        MacroEventTrigger.LayerBecameEmpty layer => Entered(before.OccupiedLayerIds, after.OccupiedLayerIds, layer.LayerId, SameLayer),
        MacroEventTrigger.LayerBecameOccupied layer => Entered(after.OccupiedLayerIds, before.OccupiedLayerIds, layer.LayerId, SameLayer),
        MacroEventTrigger.PresentationWentLive live => WentLive(live, before, after),
        MacroEventTrigger.LookActivated look => !SameId(before.ActiveLookId, look.LookId) && SameId(after.ActiveLookId, look.LookId),
        MacroEventTrigger.VariableChanged variable => VariableChanged(variable, before, after, whenHolds),
        MacroEventTrigger.AtTime atTime => AtTimeOccurrence(atTime, before.LocalTime, after.LocalTime) is not null,
        _ => false,
    };

    /// <summary>Looks up a variable by name, case-insensitive; a missing name is <see cref="MacroValue.None"/>.</summary>
    public static MacroValue Lookup(IReadOnlyDictionary<string, MacroValue> values, string name)
    {
        if (values.TryGetValue(name, out MacroValue exact))
            return exact;

        foreach (KeyValuePair<string, MacroValue> entry in values)
        {
            if (SameId(entry.Key, name))
                return entry.Value;
        }

        return MacroValue.None;
    }

    private static bool SameId(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    // Built-in and legacy layer spellings meet at their canonical slug; any other text compares as it is.
    private static bool SameLayer(string left, string right) => SameId(CanonicalLayer(left), CanonicalLayer(right));

    private static string CanonicalLayer(string raw) => LayerId.TryNormalize(raw, out LayerId id) ? id.Value : raw;

    private static bool Contains(IReadOnlySet<string> set, string id, Func<string, string, bool> same) => set.Any(item => same(item, id));

    // True when the id is in the first set and not in the second: the edge of a set change.
    private static bool Entered(IReadOnlySet<string> now, IReadOnlySet<string> then, string id) => Entered(now, then, id, SameId);

    private static bool Entered(IReadOnlySet<string> now, IReadOnlySet<string> then, string id, Func<string, string, bool> same) =>
        Contains(now, id, same) && !Contains(then, id, same);

    private static bool WentLive(MacroEventTrigger.PresentationWentLive live, MacroTriggerState before, MacroTriggerState after) =>
        after.LiveContentByLayer.Any(entry => ShowsTarget(live, entry.Key, entry.Value) && !WasLive(before, entry.Key, entry.Value));

    private static bool ShowsTarget(MacroEventTrigger.PresentationWentLive live, string layerId, (string PresentationPath, string SlideId) content) =>
        (live.LayerId is null || SameLayer(live.LayerId, layerId))
        && SameId(NormalizePath(live.ContentRelativePath), NormalizePath(content.PresentationPath))
        && (live.SlideId is null || string.Equals(live.SlideId, content.SlideId, StringComparison.Ordinal));

    private static bool WasLive(MacroTriggerState before, string layerId, (string PresentationPath, string SlideId) content) =>
        before.LiveContentByLayer.Any(entry => SameLayer(entry.Key, layerId) && entry.Value.Equals(content));

    private static string NormalizePath(string path) => path.Replace('\\', '/').Trim('/');

    private static bool VariableChanged(MacroEventTrigger.VariableChanged trigger, MacroTriggerState before, MacroTriggerState after, Func<MacroCondition, MacroTriggerState, bool> whenHolds)
    {
        if (Lookup(before.Variables, trigger.Name).Equals(Lookup(after.Variables, trigger.Name)))
            return false;

        return trigger.When is null || whenHolds(trigger.When, after);
    }

    // Wall-clock arithmetic on the local time: an occurrence is today's or yesterday's date at the trigger time (the grace is far below a day).
    // Returns the occurrence (wall-clock date and time) that the clock crossed within the grace, or null. The service dedups by it (a fall-back hour).
    public static DateTime? AtTimeOccurrence(MacroEventTrigger.AtTime trigger, DateTimeOffset before, DateTimeOffset after)
    {
        for (int daysBack = 0; daysBack <= 1; daysBack++)
        {
            DateTime occurrence = after.DateTime.Date.AddDays(-daysBack).Add(trigger.Time.ToTimeSpan());
            if (CrossedInGrace(occurrence, before.DateTime, after.DateTime) && DayListed(trigger.Days, occurrence.DayOfWeek))
                return occurrence;
        }

        return null;
    }

    private static bool CrossedInGrace(DateTime occurrence, DateTime before, DateTime after) =>
        occurrence > before && occurrence <= after && after - occurrence <= MacroLimits.AtTimeGrace;

    private static bool DayListed(IReadOnlyList<DayOfWeek>? days, DayOfWeek day) =>
        days is null || days.Count == 0 || days.Contains(day);
}

/// <summary>The key of the last-fire map: a macro id (case-insensitive) and the index of the trigger in <see cref="MacroDefinition.EventTriggers"/>.</summary>
/// <param name="MacroId">Macro id.</param>
/// <param name="TriggerIndex">0-based index in <see cref="MacroDefinition.EventTriggers"/>.</param>
public readonly record struct MacroTriggerKey(string MacroId, int TriggerIndex)
{
    /// <summary>Ensures: equal for macro ids that differ only in case.</summary>
    public bool Equals(MacroTriggerKey other) =>
        TriggerIndex == other.TriggerIndex && string.Equals(MacroId, other.MacroId, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(MacroId), TriggerIndex);
}

/// <summary>
/// The last-fire map of event triggers (I168). One instance per <see cref="MacroTriggerService"/>; a library reload never clears it, so an edit of a
/// macro does not reset its interval. Not thread-safe: only the service's single consumer (or <see cref="IMacroTriggerService.Detect"/> in a test) uses it.
/// </summary>
public sealed class MacroTriggerFireLog
{
    private readonly Dictionary<MacroTriggerKey, DateTimeOffset> _lastFire = [];
    private readonly Dictionary<MacroTriggerKey, DateTime> _lastOccurrence = [];

    /// <summary>
    /// The interval that applies to a trigger. Ensures: <c>max(stored, MacroLimits.MinTriggerInterval)</c>; a negative or zero stored value gives
    /// <see cref="MacroLimits.MinTriggerInterval"/>. The stored value in the file is not changed (the validator warns).
    /// </summary>
    public static TimeSpan ClampInterval(TimeSpan stored) =>
        stored > MacroLimits.MinTriggerInterval ? stored : MacroLimits.MinTriggerInterval;

    /// <summary>
    /// Records a fire when allowed. Ensures: returns true and stores <paramref name="now"/> when the key never fired or fired at least
    /// <paramref name="interval"/> (already clamped) before <paramref name="now"/>; else returns false and changes nothing. After a backward clock
    /// jump (<paramref name="now"/> before the stored time) it returns false until <paramref name="now"/> passes the stored time plus the interval.
    /// </summary>
    public bool TryFire(MacroTriggerKey key, TimeSpan interval, DateTimeOffset now)
    {
        if (_lastFire.TryGetValue(key, out DateTimeOffset last) && now - last < interval)
            return false;

        _lastFire[key] = now;
        return true;
    }

    /// <summary>
    /// <see cref="TryFire"/> for an atTime trigger, which also keeps the last occurrence (wall-clock date and time) per key.
    /// Ensures: false when <paramref name="occurrence"/> is the one that fired last (the wall clock passes a time twice on a daylight-saving fall-back day);
    /// else the result of <see cref="TryFire"/>, and the occurrence is stored on true.
    /// </summary>
    public bool TryFireOccurrence(MacroTriggerKey key, DateTime occurrence, TimeSpan interval, DateTimeOffset now)
    {
        if (_lastOccurrence.TryGetValue(key, out DateTime last) && last == occurrence)
            return false;

        if (!TryFire(key, interval, now))
            return false;

        _lastOccurrence[key] = occurrence;
        return true;
    }

    /// <summary>Removes every key whose macro id fails <paramref name="exists"/> (the macro left the catalog). Other keys stay: a reload does not reset an interval.</summary>
    public void Prune(Func<string, bool> exists)
    {
        foreach (MacroTriggerKey key in _lastFire.Keys.Where(key => !exists(key.MacroId)).ToList())
        {
            _lastFire.Remove(key);
            _lastOccurrence.Remove(key);
        }
    }
}

/// <summary>
/// Builds <see cref="MacroTriggerState"/> values and says when they may have changed. The trigger service reads states only through it (C806).
/// </summary>
public interface IMacroTriggerStateSource : IDisposable
{
    /// <summary>
    /// Raised (on any thread) after <c>ILiveSessionQueryService.Changed</c>, <see cref="IMacroVariableStore.Changed"/>, and each clock tick of
    /// <see cref="MacroLimits.TriggerClockTick"/> (for <see cref="MacroEventTrigger.AtTime"/>). The handler must not block.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>
    /// Ensures: a consistent state of now. <see cref="MacroTriggerState.OccupiedLayerIds"/> = slots with a payload and no clear override;
    /// <see cref="MacroTriggerState.LiveContentByLayer"/> = slots whose <c>PresentationPath</c> and <c>SlideId</c> are both set;
    /// <see cref="MacroTriggerState.ExpiredTimerIds"/> = timers that <see cref="MacroTimerExpiry.IsExpired"/> says are expired in <c>LiveSessionQuerySnapshot.Timers</c> (status Completed or Overrun, or a running countdown past zero);
    /// <see cref="MacroTriggerState.Variables"/> = <see cref="IMacroVariableStore.Snapshot"/>; <see cref="MacroTriggerState.LocalTime"/> = <c>TimeProvider.GetLocalNow()</c>.
    /// Reads only; never throws: when a source cannot be read it returns a state with <see cref="MacroTriggerState.IsReadable"/> false.
    /// </summary>
    MacroTriggerState Capture();
}

/// <summary>
/// Implements <see cref="IMacroTriggerStateSource"/> over the live query service, the variable store, and a clock tick.
/// Ensures: the sources and the tick timer are used only while a handler is attached to <see cref="Changed"/> (the last handler removed, or
/// <see cref="Dispose"/>, releases them). The tick is a one-shot timer of <see cref="MacroLimits.TriggerClockTick"/> that arms the next one, so a
/// slow handler never overlaps itself; <see cref="Capture"/> moves the next tick up to the earliest end of a running countdown (<see cref="MacroTimerExpiry"/>), so a timer end is seen at its moment. Registered by the host (<c>MacroServiceRegistration</c>).
/// </summary>
public sealed class MacroTriggerStateSource(ILiveSessionQueryService liveSession, IMacroVariableStore variables, TimeProvider time) : IMacroTriggerStateSource
{
    // _wiring orders attach and detach (it is held while the sources are subscribed to); _gate guards only the handler list, the timer, and its generation.
    // The order is _wiring, then _gate; a source event reaches Raise, which takes _gate only, so no lock is held across a call into a source.
    private readonly Lock _wiring = new();
    private readonly Lock _gate = new();
    private EventHandler? _changed;
    private ITimer? _tick;
    private long _generation;
    private DateTimeOffset _tickDueAt;
    private bool _attached;
    private bool _disposed;

    /// <inheritdoc />
    public event EventHandler? Changed
    {
        add
        {
            lock (_wiring)
            {
                lock (_gate)
                    _changed += value;

                Attach();
            }
        }

        remove
        {
            lock (_wiring)
            {
                bool none;
                lock (_gate)
                {
                    _changed -= value;
                    none = _changed is null;
                }

                if (none)
                    Detach();
            }
        }
    }

    /// <inheritdoc />
    public MacroTriggerState Capture()
    {
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset local = time.GetLocalNow();
        try
        {
            LiveSessionQuerySnapshot snapshot = liveSession.Current;
            var state = new MacroTriggerState(
                OccupiedLayers(snapshot),
                LiveContent(snapshot),
                snapshot.ActiveLookId,
                ExpiredTimers(snapshot, now),
                variables.Snapshot(),
                local);
            NoteNextTimerEnd(snapshot, now);
            return state;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"MacroTriggerStateSource.Capture failed: {exception}");
            return Unreadable(local);
        }
    }

    // A read that fails is marked unreadable, so the service never diffs it (no false edge).
    private static MacroTriggerState Unreadable(DateTimeOffset local) => new(
        new HashSet<string>(),
        new Dictionary<string, (string PresentationPath, string SlideId)>(),
        string.Empty,
        new HashSet<string>(),
        new Dictionary<string, MacroValue>(),
        local)
    {
        IsReadable = false,
    };

    private static HashSet<string> OccupiedLayers(LiveSessionQuerySnapshot snapshot) =>
        snapshot.LayerSlots
            .Where(slot => !slot.Value.ClearOverride && !string.IsNullOrEmpty(slot.Value.PayloadId))
            .Select(slot => slot.Key.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, (string PresentationPath, string SlideId)> LiveContent(LiveSessionQuerySnapshot snapshot) =>
        snapshot.LayerSlots
            .Where(slot => !string.IsNullOrEmpty(slot.Value.PresentationPath) && !string.IsNullOrEmpty(slot.Value.SlideId))
            .ToDictionary(slot => slot.Key.Value, slot => (slot.Value.PresentationPath!, slot.Value.SlideId!), StringComparer.OrdinalIgnoreCase);

    // The shared rule (MacroTimerExpiry): the same reading as the TimerIs condition.
    private static HashSet<string> ExpiredTimers(LiveSessionQuerySnapshot snapshot, DateTimeOffset now) =>
        snapshot.Timers
            .Where(timer => MacroTimerExpiry.IsExpired(timer.Value, now))
            .Select(timer => timer.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    // The earliest end of a running countdown that is still ahead, so the tick can fall on that moment and not up to one tick late.
    private void NoteNextTimerEnd(LiveSessionQuerySnapshot snapshot, DateTimeOffset now)
    {
        DateTimeOffset? next = snapshot.Timers.Values
            .Select(MacroTimerExpiry.EndsAt)
            .Where(end => end > now)
            .Min();
        if (next is null)
            return;

        lock (_gate)
        {
            if (_tick is null || next >= _tickDueAt)
                return;

            _tick.Dispose();
            ArmTick(next.Value - now);
        }
    }

    // Caller holds _wiring.
    private void Attach()
    {
        if (_disposed || _attached)
            return;

        _attached = true;
        liveSession.Changed += OnLiveChanged;
        variables.Changed += OnVariableChanged;
        lock (_gate)
            ArmTick(MacroLimits.TriggerClockTick);
    }

    // Caller holds _wiring.
    private void Detach()
    {
        if (!_attached)
            return;

        _attached = false;
        liveSession.Changed -= OnLiveChanged;
        variables.Changed -= OnVariableChanged;
        ITimer? tick;
        lock (_gate)
        {
            _generation++;
            tick = _tick;
            _tick = null;
        }

        tick?.Dispose();
    }

    // Caller holds _gate. Each timer carries its generation, so a tick that was already running when its timer was replaced does nothing.
    private void ArmTick(TimeSpan due)
    {
        _generation++;
        _tickDueAt = time.GetUtcNow() + due;
        _tick = time.CreateTimer(OnTick, _generation, due, Timeout.InfiniteTimeSpan);
    }

    private void OnTick(object? state)
    {
        lock (_gate)
        {
            if (_tick is null || state is not long generation || generation != _generation)
                return;

            _tick.Dispose();
            ArmTick(MacroLimits.TriggerClockTick);
        }

        Raise();
    }

    private void OnLiveChanged(object? sender, LiveSessionQueryChangedEventArgs e) => Raise();

    private void OnVariableChanged(object? sender, string name) => Raise();

    private void Raise()
    {
        EventHandler? handler;
        lock (_gate)
            handler = _changed;

        handler?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_wiring)
        {
            _disposed = true;
            Detach();
        }
    }
}
