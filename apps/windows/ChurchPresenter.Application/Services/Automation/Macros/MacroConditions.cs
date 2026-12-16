using System.Text.Json.Serialization;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// A condition over live state, timers, variables, and the clock. Closed hierarchy; JSON discriminator <c>kind</c>
/// (read and written by <see cref="MacroConditionJsonConverter"/>). Evaluated by <see cref="IMacroConditionEvaluator"/> at step
/// time, and by <c>IMacroTriggerService.Detect</c> for <see cref="MacroEventTrigger.VariableChanged.When"/> (variables only).
/// </summary>
[JsonConverter(typeof(MacroConditionJsonConverter))]
public abstract record MacroCondition
{
    /// <summary>True when the layer has a payload and no clear override (<paramref name="LayerId"/>: built-in slug or <c>custom-*</c>).</summary>
    public sealed record LayerOccupied(string LayerId) : MacroCondition;

    /// <summary>True when the live payload on <paramref name="LayerId"/> (null: built-in slide layer) comes from the presentation at <paramref name="ContentRelativePath"/>; with <paramref name="SlideId"/>, from that slide.</summary>
    public sealed record LayerShows(string? LayerId, string ContentRelativePath, string? SlideId = null) : MacroCondition;

    /// <summary>True when the active audience Look id equals <paramref name="LookId"/>.</summary>
    public sealed record LookActive(string LookId) : MacroCondition;

    /// <summary>True when the timer is in <paramref name="State"/>.</summary>
    public sealed record TimerIs(string TimerId, MacroTimerState State) : MacroCondition;

    /// <summary>
    /// Compares a session variable (left) with <paramref name="Value"/> (right). A missing variable compares as <see cref="MacroValue.None"/>.
    /// Equal and NotEqual (NotEqual is the negation of Equal): numbers compare as numbers, texts case-insensitively (ordinal), flags as flags; Number against Text
    /// compares both as text (the number in invariant culture, round-trip format). Ordering operators: see <see cref="MacroCompareOperator"/>.
    /// Flag against another kind: false, except Equal and NotEqual against the text "true" or "false" (case-insensitive).
    /// None is equal only to None; ordering operators with a None side are false.
    /// </summary>
    public sealed record VariableCompare(string Name, MacroCompareOperator Operator, MacroValue Value) : MacroCondition;

    /// <summary>
    /// True when local time is in [<paramref name="From"/>, <paramref name="To"/>) on one of <paramref name="Days"/> (null or empty: every day).
    /// From equal to To means the whole day. From after To wraps past midnight, and the range counts for the day it STARTS on
    /// (Sunday 22:00 to 02:00 is true at Monday 01:00 when Days holds Sunday).
    /// </summary>
    public sealed record TimeOfDay(TimeOnly From, TimeOnly To, IReadOnlyList<DayOfWeek>? Days = null) : MacroCondition;

    /// <summary>True when every child is true (empty: true).</summary>
    public sealed record All(IReadOnlyList<MacroCondition> Conditions) : MacroCondition;

    /// <summary>True when any child is true (empty: false).</summary>
    public sealed record Any(IReadOnlyList<MacroCondition> Conditions) : MacroCondition;

    /// <summary>Negation.</summary>
    public sealed record Not(MacroCondition Condition) : MacroCondition;
}

/// <summary>Timer states a condition can test.</summary>
public enum MacroTimerState
{
    /// <summary>Counting.</summary>
    Running,

    /// <summary>Not counting and not past its end.</summary>
    Stopped,

    /// <summary>A countdown at or past zero.</summary>
    Expired,
}

/// <summary>Comparison operators. Ordering operators compare numbers only; with a non-number side (text, flag, or None) they are false.</summary>
public enum MacroCompareOperator
{
    /// <summary>Equal (strings case-insensitive).</summary>
    Equal,

    /// <summary>Not equal.</summary>
    NotEqual,

    /// <summary>Less than.</summary>
    LessThan,

    /// <summary>Less than or equal.</summary>
    LessOrEqual,

    /// <summary>Greater than.</summary>
    GreaterThan,

    /// <summary>Greater than or equal.</summary>
    GreaterOrEqual,
}

/// <summary>
/// A variable value: none, a string, a number, or a boolean. JSON: <c>null</c>, string, number, or boolean.
/// Requires: at most one of <see cref="Text"/>, <see cref="Number"/>, and <see cref="Flag"/> is set (the <c>Of</c> factories and the converter make sure of it).
/// </summary>
[JsonConverter(typeof(MacroValueJsonConverter))]
public readonly record struct MacroValue
{
    /// <summary>No value.</summary>
    public static MacroValue None => default;

    /// <summary>The string value, or null.</summary>
    public string? Text { get; init; }

    /// <summary>The number value, or null.</summary>
    public double? Number { get; init; }

    /// <summary>The boolean value, or null.</summary>
    public bool? Flag { get; init; }

    /// <summary>Creates a string value.</summary>
    public static MacroValue Of(string text) => new() { Text = text };

    /// <summary>Creates a number value.</summary>
    public static MacroValue Of(double number) => new() { Number = number };

    /// <summary>Creates a boolean value.</summary>
    public static MacroValue Of(bool flag) => new() { Flag = flag };
}

/// <summary>Reads and writes <see cref="MacroValue"/> as a plain JSON scalar.</summary>
public sealed class MacroValueJsonConverter : JsonConverter<MacroValue>
{
    /// <inheritdoc />
    public override MacroValue Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options) =>
        MacroJson.ReadValue(System.Text.Json.JsonElement.ParseValue(ref reader));

    /// <inheritdoc />
    public override void Write(System.Text.Json.Utf8JsonWriter writer, MacroValue value, System.Text.Json.JsonSerializerOptions options) =>
        MacroJson.WriteValue(writer, value);
}

/// <summary>
/// Evaluates conditions.
/// Ensures: reads only <c>ILiveSessionQueryService.Current</c> (layer slots, active Look, timer states), <see cref="IMacroReferenceCatalog"/>
/// (whether a layer, Look, or timer exists), <see cref="IMacroVariableStore"/>, and the injected clock; never view-model state; never a
/// configuration writer; never changes anything (See I165). Never throws.
/// Ensures: <see cref="MacroCondition.LayerOccupied"/> reads <c>LiveSessionQuerySnapshot.LayerSlots</c> (a payload and no clear override);
/// <see cref="MacroCondition.LayerShows"/> reads <c>LiveLayerSlotQuery.PresentationPath</c> and <c>SlideId</c>; <see cref="MacroCondition.LookActive"/>
/// reads <c>ActiveLookId</c>; <see cref="MacroCondition.TimerIs"/> reads <c>LiveSessionQuerySnapshot.Timers</c> (a configured timer with no entry is Stopped);
/// <see cref="MacroCondition.TimeOfDay"/> reads the clock in its local time zone; <see cref="MacroCondition.VariableCompare"/> reads the store.
/// Gap: C815 (the query snapshot fills <c>Timers</c>, <c>PresentationPath</c>, and <c>SlideId</c> in another change).
/// </summary>
public interface IMacroConditionEvaluator
{
    /// <summary>
    /// Evaluates <paramref name="condition"/> against the current state.
    /// Ensures: when any leaf anywhere in <paramref name="condition"/> names an unknown layer, Look, or timer, the WHOLE condition
    /// is false, whatever All, Any, and Not around it say (a Not over an unknown reference is false too). A missing variable is
    /// not an unknown reference; it is <see cref="MacroValue.None"/>.
    /// </summary>
    bool Evaluate(MacroCondition condition);

    /// <summary>
    /// Completes when <paramref name="condition"/> is true, or with false at <paramref name="timeout"/>.
    /// Ensures: checks at once; then re-checks on each <c>ILiveSessionQueryService.Changed</c> and <see cref="IMacroVariableStore.Changed"/>
    /// event, and every <see cref="MacroLimits.ConditionPollInterval"/> on a timer from the injected <see cref="TimeProvider"/> (timer expiry
    /// and time of day raise no event). The timeout runs on the same <see cref="TimeProvider"/>; at the timeout the condition is checked once more,
    /// and its result is the result of the task. Every subscription and timer is
    /// released when the task ends.
    /// Ensures: holds no lock or pipeline gate while it waits; <paramref name="cancellationToken"/> ends it with
    /// <c>OperationCanceledException</c> (the wait-until handler turns that into a Cancelled step; the engine never throws it).
    /// </summary>
    Task<bool> WaitUntilAsync(MacroCondition condition, TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>Reads and writes <see cref="MacroCondition"/> by its <c>kind</c> discriminator (camelCase of the record name). An unknown kind throws <c>JsonException</c>.</summary>
public sealed class MacroConditionJsonConverter : JsonConverter<MacroCondition>
{
    /// <inheritdoc />
    public override MacroCondition? Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options) =>
        MacroConditionJson.Read(System.Text.Json.JsonElement.ParseValue(ref reader));

    /// <inheritdoc />
    public override void Write(System.Text.Json.Utf8JsonWriter writer, MacroCondition value, System.Text.Json.JsonSerializerOptions options) =>
        MacroConditionJson.Write(writer, value);
}

/// <summary>
/// <see cref="IMacroConditionEvaluator"/> over the live query snapshot, the reference catalog, the variable store, and the clock.
/// Ensures: <see cref="Evaluate"/> never throws; an unexpected failure reads as false.
/// </summary>
public sealed class MacroConditionEvaluator(
    ILiveSessionQueryService liveSession,
    IMacroReferenceCatalog references,
    IMacroVariableStore variables,
    TimeProvider time) : IMacroConditionEvaluator
{
    /// <inheritdoc />
    public bool Evaluate(MacroCondition condition)
    {
        try
        {
            LiveSessionQuerySnapshot snapshot = liveSession.Current;
            return !HasUnknownReference(condition) && EvaluateNode(condition, snapshot);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"MacroConditionEvaluator.Evaluate failed: {exception}");
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> WaitUntilAsync(MacroCondition condition, TimeSpan timeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TimeSpan limit = timeout > MacroLimits.MaxWait ? MacroLimits.MaxWait : timeout;
        if (limit <= TimeSpan.Zero)
            return Evaluate(condition);

        TaskCompletionSource<bool> signal = NewSignal();
        void OnChanged() => Volatile.Read(ref signal).TrySetResult(true);
        void OnLive(object? sender, LiveSessionQueryChangedEventArgs e) => OnChanged();
        void OnVariable(object? sender, string name) => OnChanged();

        using var timeoutSource = new CancellationTokenSource(limit, time);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        try
        {
            liveSession.Changed += OnLive;
            variables.Changed += OnVariable;
            while (true)
            {
                // The signal is renewed before each check, so a change during the check is never missed.
                TaskCompletionSource<bool> current = NewSignal();
                Volatile.Write(ref signal, current);
                if (Evaluate(condition))
                    return true;

                await WaitForChangeAsync(current.Task, linked.Token).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (timeoutSource.IsCancellationRequested)
                    return Evaluate(condition);
            }
        }
        finally
        {
            liveSession.Changed -= OnLive;
            variables.Changed -= OnVariable;
        }
    }

    private static TaskCompletionSource<bool> NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task WaitForChangeAsync(Task changed, CancellationToken token)
    {
        using CancellationTokenSource tick = CancellationTokenSource.CreateLinkedTokenSource(token);
        Task poll = Task.Delay(MacroLimits.ConditionPollInterval, time, tick.Token);
        try
        {
            await Task.WhenAny(changed, poll).ConfigureAwait(false);
        }
        finally
        {
            await tick.CancelAsync().ConfigureAwait(false);
        }
    }

    private bool HasUnknownReference(MacroCondition condition) => condition switch
    {
        MacroCondition.All all => all.Conditions.Any(HasUnknownReference),
        MacroCondition.Any any => any.Conditions.Any(HasUnknownReference),
        MacroCondition.Not not => HasUnknownReference(not.Condition),
        _ => HasUnknownLeaf(condition),
    };

    private bool HasUnknownLeaf(MacroCondition condition) => condition switch
    {
        MacroCondition.LayerOccupied occupied => !references.LayerExists(occupied.LayerId),
        MacroCondition.LayerShows shows => shows.LayerId is not null && !references.LayerExists(shows.LayerId),
        MacroCondition.LookActive look => !references.LookExists(look.LookId),
        MacroCondition.TimerIs timer => !references.TimerExists(timer.TimerId),
        _ => false,
    };

    private bool EvaluateNode(MacroCondition condition, LiveSessionQuerySnapshot snapshot) => condition switch
    {
        MacroCondition.All all => all.Conditions.All(child => EvaluateNode(child, snapshot)),
        MacroCondition.Any any => any.Conditions.Any(child => EvaluateNode(child, snapshot)),
        MacroCondition.Not not => !EvaluateNode(not.Condition, snapshot),
        _ => EvaluateLeaf(condition, snapshot),
    };

    private bool EvaluateLeaf(MacroCondition condition, LiveSessionQuerySnapshot snapshot) => condition switch
    {
        MacroCondition.LayerOccupied occupied => LayerOccupied(occupied.LayerId, snapshot),
        MacroCondition.LayerShows shows => LayerShows(shows, snapshot),
        MacroCondition.LookActive look => string.Equals(snapshot.ActiveLookId, look.LookId, StringComparison.OrdinalIgnoreCase),
        MacroCondition.TimerIs timer => TimerState(timer.TimerId, snapshot) == timer.State,
        MacroCondition.TimeOfDay window => InWindow(window),
        MacroCondition.VariableCompare compare => Compare(variables.Get(compare.Name), compare.Operator, compare.Value),
        _ => false,
    };

    private static LiveLayerSlotQuery? Slot(string layerId, LiveSessionQuerySnapshot snapshot) =>
        LayerId.TryNormalize(layerId, out LayerId id) && snapshot.LayerSlots.TryGetValue(id, out LiveLayerSlotQuery? slot) ? slot : null;

    private static bool LayerOccupied(string layerId, LiveSessionQuerySnapshot snapshot) =>
        Slot(layerId, snapshot) is { ClearOverride: false, PayloadId: { Length: > 0 } };

    private static bool LayerShows(MacroCondition.LayerShows shows, LiveSessionQuerySnapshot snapshot)
    {
        string layerId = shows.LayerId ?? BuiltInLayerIds.For(OutputLayerKind.Slide).Value;
        if (Slot(layerId, snapshot) is not { ClearOverride: false, PresentationPath: { } path } slot)
            return false;

        return string.Equals(NormalizePath(path), NormalizePath(shows.ContentRelativePath), StringComparison.OrdinalIgnoreCase)
            && (shows.SlideId is null || string.Equals(slot.SlideId, shows.SlideId, StringComparison.Ordinal));
    }

    private static string NormalizePath(string path) => path.Replace('\\', '/').Trim('/');

    // Expired is the shared rule (MacroTimerExpiry): a running countdown past zero is expired although its status still says Running.
    private MacroTimerState TimerState(string timerId, LiveSessionQuerySnapshot snapshot)
    {
        if (!snapshot.Timers.TryGetValue(timerId, out TimerSnapshot? timer))
            return MacroTimerState.Stopped;

        if (MacroTimerExpiry.IsExpired(timer, time.GetUtcNow()))
            return MacroTimerState.Expired;

        return timer.Status == GeneratedTimerStatus.Running ? MacroTimerState.Running : MacroTimerState.Stopped;
    }

    private bool InWindow(MacroCondition.TimeOfDay window)
    {
        DateTimeOffset local = TimeZoneInfo.ConvertTime(time.GetUtcNow(), time.LocalTimeZone);
        var now = TimeOnly.FromTimeSpan(local.TimeOfDay);
        DayOfWeek today = local.DayOfWeek;
        if (window.From == window.To)
            return DayAllowed(window, today);

        if (window.From < window.To)
            return now >= window.From && now < window.To && DayAllowed(window, today);

        if (now >= window.From)
            return DayAllowed(window, today);

        // Past midnight: the range counts for the day it started on.
        return now < window.To && DayAllowed(window, (DayOfWeek)(((int)today + 6) % 7));
    }

    private static bool DayAllowed(MacroCondition.TimeOfDay window, DayOfWeek day) =>
        window.Days is null or { Count: 0 } || window.Days.Contains(day);

    private static bool Compare(MacroValue left, MacroCompareOperator op, MacroValue right) => op switch
    {
        MacroCompareOperator.Equal => AreEqual(left, right),
        MacroCompareOperator.NotEqual => !AreEqual(left, right),
        _ => Ordered(left, op, right),
    };

    private static bool Ordered(MacroValue left, MacroCompareOperator op, MacroValue right)
    {
        if (left.Number is not { } a || right.Number is not { } b)
            return false;

        return op switch
        {
            MacroCompareOperator.LessThan => a < b,
            MacroCompareOperator.LessOrEqual => a <= b,
            MacroCompareOperator.GreaterThan => a > b,
            MacroCompareOperator.GreaterOrEqual => a >= b,
            _ => false,
        };
    }

    private static bool IsNone(MacroValue value) => value.Text is null && value.Number is null && value.Flag is null;

    private static bool AreEqual(MacroValue left, MacroValue right)
    {
        if (IsNone(left) || IsNone(right))
            return IsNone(left) && IsNone(right);

        if (left.Flag is not null || right.Flag is not null)
            return FlagEquals(left, right);

        if (left.Number is { } a && right.Number is { } b)
            return a == b;

        return string.Equals(AsText(left), AsText(right), StringComparison.OrdinalIgnoreCase);
    }

    private static bool FlagEquals(MacroValue left, MacroValue right)
    {
        (bool flag, MacroValue other) = left.Flag is { } leftFlag ? (leftFlag, right) : (right.Flag!.Value, left);
        if (other.Flag is { } otherFlag)
            return flag == otherFlag;

        return other.Text is { } text && string.Equals(text, flag ? "true" : "false", StringComparison.OrdinalIgnoreCase);
    }

    private static string AsText(MacroValue value) =>
        value.Text ?? value.Number!.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Session variables for macros. In memory only; empty at startup; names are case-insensitive.
/// Ensures: <see cref="Changed"/> is raised once for each change that alters a value, after the change.
/// </summary>
public interface IMacroVariableStore
{
    /// <summary>Raised after a value changes, with the variable name.</summary>
    event EventHandler<string>? Changed;

    /// <summary>The current value, or <see cref="MacroValue.None"/>.</summary>
    MacroValue Get(string name);

    /// <summary>All variables, for the editor and the remote API.</summary>
    IReadOnlyDictionary<string, MacroValue> Snapshot();

    /// <summary>Applies <paramref name="operation"/> (rules on <see cref="MacroVariableOperation"/>). Requires: <paramref name="name"/> is not white space.</summary>
    void Apply(string name, MacroVariableOperation operation, MacroValue value);

    /// <summary>
    /// Replaces each <c>{name}</c> in <paramref name="template"/> with the variable text (a number in invariant culture, a flag as
    /// <c>true</c>/<c>false</c>). An unknown name stays as the literal <c>{name}</c>. <c>{{</c> and <c>}}</c> give literal braces.
    /// No nested expansion: a value that holds <c>{x}</c> is not expanded again.
    /// Phase 2: the <c>message</c> (token values) and <c>stageMessage</c> (text) handlers call it when the step runs.
    /// </summary>
    string Expand(string template);
}

/// <summary>
/// Thread-safe in-memory <see cref="IMacroVariableStore"/>.
/// Ensures: the store never holds <see cref="MacroValue.None"/>; <c>Set</c> with None removes the variable. An operation that leaves
/// the value as it was (same value set again, clearing a missing variable) changes nothing and raises no event. <c>Add</c> on a
/// missing or non-number variable starts from 0 and always stores a number. <c>Toggle</c> on a missing or non-flag variable stores true.
/// <see cref="Changed"/> is raised on the calling thread, outside the lock, with the name as passed to <see cref="Apply"/>.
/// </summary>
public sealed class MacroVariableStore : IMacroVariableStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, MacroValue> _values = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public event EventHandler<string>? Changed;

    /// <inheritdoc />
    public MacroValue Get(string name)
    {
        lock (_gate)
        {
            return _values.TryGetValue(name, out MacroValue value) ? value : MacroValue.None;
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, MacroValue> Snapshot()
    {
        lock (_gate)
        {
            return new Dictionary<string, MacroValue>(_values, StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <inheritdoc />
    public void Apply(string name, MacroVariableOperation operation, MacroValue value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        bool changed;
        lock (_gate)
        {
            changed = ApplyLocked(name, operation, value);
        }

        if (changed)
        {
            Changed?.Invoke(this, name);
        }
    }

    /// <inheritdoc />
    public string Expand(string template)
    {
        var text = new System.Text.StringBuilder(template.Length);
        int index = 0;
        while (index < template.Length)
        {
            index = AppendNext(template, index, text);
        }

        return text.ToString();
    }

    private bool ApplyLocked(string name, MacroVariableOperation operation, MacroValue value)
    {
        _values.TryGetValue(name, out MacroValue current);
        MacroValue next = operation switch
        {
            MacroVariableOperation.Set => value,
            MacroVariableOperation.Add => MacroValue.Of((current.Number ?? 0) + (value.Number ?? 0)),
            MacroVariableOperation.Toggle => MacroValue.Of(!(current.Flag ?? false)),
            MacroVariableOperation.Clear => MacroValue.None,
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
        };
        if (next.Equals(current))
        {
            return false;
        }

        if (next.Equals(MacroValue.None))
        {
            _values.Remove(name);
        }
        else
        {
            _values[name] = next;
        }

        return true;
    }

    private int AppendNext(string template, int index, System.Text.StringBuilder text)
    {
        char c = template[index];
        if ((c == '{' || c == '}') && index + 1 < template.Length && template[index + 1] == c)
        {
            text.Append(c);
            return index + 2;
        }

        if (c == '{')
        {
            return AppendToken(template, index, text);
        }

        text.Append(c);
        return index + 1;
    }

    private int AppendToken(string template, int open, System.Text.StringBuilder text)
    {
        int close = template.IndexOf('}', open + 1);
        string name = close < 0 ? string.Empty : template.Substring(open + 1, close - open - 1);
        if (name.Length == 0 || name.Contains('{'))
        {
            text.Append('{');
            return open + 1;
        }

        MacroValue value = Get(name);
        if (value.Equals(MacroValue.None))
        {
            text.Append(template, open, close - open + 1);
        }
        else
        {
            text.Append(Format(value));
        }

        return close + 1;
    }

    private static string Format(MacroValue value) =>
        value.Text
        ?? value.Number?.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
        ?? (value.Flag == true ? "true" : "false");
}
