using System.Globalization;
using System.Text.Json.Nodes;

using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Models.Show;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Pipeline;
using ChurchPresenter.Services.Runtime;

namespace ChurchPresenter.Services.Automation;

/// <summary>
/// The macro read models of the remote API (I170, C634), built as <see cref="JsonNode"/> trees so the router writes them without reflection
/// (Release publishes trimmed). Routes: <see cref="RemoteApiRoutes.Macros"/>, <see cref="RemoteApiRoutes.MacroCollections"/>,
/// <see cref="RemoteApiRoutes.MacroRuns"/>, <see cref="RemoteApiRoutes.MacroRun"/>, <see cref="RemoteApiRoutes.MacroVariables"/>,
/// <see cref="RemoteApiRoutes.Timers"/>, and <see cref="RemoteApiRoutes.Timer"/>.
/// Ensures: reads only <see cref="IMacroLibraryService.Current"/>, <see cref="IMacroAutomationService.ActiveRuns"/>, <see cref="IRemoteMacroRunLog"/>,
/// <see cref="IMacroVariableStore.Snapshot"/>, <see cref="ILiveSessionQueryService.Current"/> timers, <see cref="IShowTimerService.GetTimersAsync"/>
/// (names, kinds, and the overrun flag of configured timers), and the clock; never changes state; null for any other route and for an unknown run id.
/// Ensures: an ended run's steps carry the error enum and a fixed text for it (<see cref="StepErrorText"/>), never
/// <see cref="MacroStepResult.Detail"/>: these routes need no token in Localhost mode, and a detail can hold exception text or file paths.
/// Gap: C634 (Look and stage read routes are not built).
/// </summary>
public sealed class RemoteQueryService(
    IMacroLibraryService library,
    IMacroAutomationService macros,
    IMacroVariableStore variables,
    IRemoteMacroRunLog runLog,
    ILiveSessionQueryService liveSession,
    IShowTimerService timers,
    TimeProvider clock) : IRemoteQueryService
{
    private const string TimersPrefix = RemoteApiRoutes.Timers + "/";
    private const string RunsPrefix = RemoteApiRoutes.MacroRuns + "/";

    private readonly IMacroLibraryService _library = library ?? throw new ArgumentNullException(nameof(library));
    private readonly IMacroAutomationService _macros = macros ?? throw new ArgumentNullException(nameof(macros));
    private readonly IMacroVariableStore _variables = variables ?? throw new ArgumentNullException(nameof(variables));
    private readonly IRemoteMacroRunLog _runLog = runLog ?? throw new ArgumentNullException(nameof(runLog));
    private readonly ILiveSessionQueryService _liveSession = liveSession ?? throw new ArgumentNullException(nameof(liveSession));
    private readonly IShowTimerService _timers = timers ?? throw new ArgumentNullException(nameof(timers));
    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    /// <inheritdoc />
    public Task<JsonNode?> QueryAsync(string route, CancellationToken cancellationToken = default) =>
        IsTimerRoute(route) ? TimersAsync(route, cancellationToken) : MacroQuery(route);

    // Exact: /v1/timers, or /v1/timers/{id} with one non-empty segment. /v1/timersX and /v1/timers/a/b are not timer routes.
    private static bool IsTimerRoute(string route) =>
        route == RemoteApiRoutes.Timers
        || (route.StartsWith(TimersPrefix, StringComparison.Ordinal) && route.Length > TimersPrefix.Length && route.IndexOf('/', TimersPrefix.Length) < 0);

    private async Task<JsonNode?> TimersAsync(string route, CancellationToken cancellationToken)
    {
        IReadOnlyList<ShowTimerDefinition> configured = await _timers.GetTimersAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<JsonObject> list = RemoteTimerReadModel.List(configured, _liveSession.Current.Timers, _clock.GetUtcNow());
        if (route == RemoteApiRoutes.Timers)
            return new JsonArray([.. list]);

        string id = route.StartsWith(TimersPrefix, StringComparison.Ordinal) ? route[TimersPrefix.Length..] : string.Empty;
        return list.FirstOrDefault(timer => string.Equals((string?)timer["id"], id, StringComparison.OrdinalIgnoreCase));
    }

    private Task<JsonNode?> MacroQuery(string route) =>
        Task.FromResult<JsonNode?>(route switch
        {
            RemoteApiRoutes.Macros => MacroList(_library.Current),
            RemoteApiRoutes.MacroCollections => CollectionList(_library.Current),
            RemoteApiRoutes.MacroRuns => ActiveRunList(),
            RemoteApiRoutes.MacroVariables => VariableMap(_variables.Snapshot()),
            _ => RunById(route),
        });

    private static JsonArray MacroList(MacroCatalog catalog)
    {
        var list = new JsonArray();
        foreach (MacroDefinition macro in MacroCatalogOrder.MembersOf(catalog, null))
        {
            list.Add((JsonNode)new JsonObject
            {
                ["id"] = macro.Id,
                ["name"] = macro.Name,
                ["color"] = macro.Color,
                ["icon"] = macro.Icon,
                ["collectionIds"] = Strings(macro.CollectionIds),
                ["actionCount"] = macro.Actions.Count,
            });
        }

        return list;
    }

    private static JsonArray CollectionList(MacroCatalog catalog)
    {
        var list = new JsonArray();
        foreach (MacroCollection collection in catalog.Collections)
        {
            list.Add((JsonNode)new JsonObject
            {
                ["id"] = collection.Id,
                ["name"] = collection.Name,
                ["macroIds"] = Strings(MacroCatalogOrder.MembersOf(catalog, collection.Id).Select(macro => macro.Id)),
            });
        }

        return list;
    }

    private JsonArray ActiveRunList()
    {
        var list = new JsonArray();
        foreach (MacroRunStatus run in _macros.ActiveRuns)
            list.Add((JsonNode)ActiveRun(run));

        return list;
    }

    private JsonObject? RunById(string route)
    {
        if (!route.StartsWith(RunsPrefix, StringComparison.Ordinal) || !Guid.TryParse(route.AsSpan(RunsPrefix.Length), out Guid runId))
            return null;

        MacroRunStatus? active = _macros.ActiveRuns.FirstOrDefault(run => run.RunId == runId);
        if (active is not null)
            return ActiveRun(active);

        return _runLog.TryGet(runId, out MacroRunResult? ended) && ended is not null ? EndedRun(ended) : null;
    }

    private static JsonObject ActiveRun(MacroRunStatus run) => new()
    {
        ["runId"] = run.RunId.ToString(),
        ["macroId"] = run.MacroId,
        ["state"] = "active",
        ["trigger"] = Camel(run.Trigger.ToString()),
        ["startedAt"] = run.StartedAt.ToString("O", CultureInfo.InvariantCulture),
        ["currentActionId"] = run.CurrentActionId,
        ["currentMacroId"] = run.CurrentMacroId,
        ["waitingUntil"] = run.WaitingUntil?.ToString("O", CultureInfo.InvariantCulture),
    };

    private static JsonObject EndedRun(MacroRunResult result)
    {
        var steps = new JsonArray();
        foreach (MacroStepResult step in result.Steps)
        {
            steps.Add((JsonNode)new JsonObject
            {
                ["actionId"] = step.ActionId,
                ["macroId"] = step.MacroId,
                ["outcome"] = Camel(step.Outcome.ToString()),
                ["error"] = Camel(step.Error.ToString()),
                ["message"] = StepErrorText(step.Error),
            });
        }

        return new JsonObject
        {
            ["runId"] = result.RunId.ToString(),
            ["macroId"] = result.MacroId,
            ["correlationId"] = result.CorrelationId,
            ["state"] = "ended",
            ["outcome"] = Camel(result.Outcome.ToString()),
            ["steps"] = steps,
        };
    }

    /// <summary>A fixed text for each step error. Ensures: never request, file, or exception data.</summary>
    internal static string StepErrorText(MacroStepError error) =>
        StepErrorTexts.TryGetValue(error, out string? text) ? text : "The step failed.";

    private static readonly Dictionary<MacroStepError, string> StepErrorTexts = new()
    {
        [MacroStepError.None] = "",
        [MacroStepError.UnknownReference] = "A referenced item was not found.",
        [MacroStepError.DisabledReference] = "A referenced item is disabled.",
        [MacroStepError.DeviceAbsent] = "The device is not connected.",
        [MacroStepError.DispatchFailed] = "The step could not be applied.",
        [MacroStepError.Cancelled] = "The run was cancelled.",
        [MacroStepError.InvalidParameter] = "A step setting is not valid.",
        [MacroStepError.CycleAtRuntime] = "A macro would run inside itself.",
        [MacroStepError.TimedOut] = "The step timed out.",
    };

    private static JsonObject VariableMap(IReadOnlyDictionary<string, MacroValue> snapshot)
    {
        var map = new JsonObject();
        foreach (KeyValuePair<string, MacroValue> variable in snapshot.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            map[variable.Key] = Scalar(variable.Value);

        return map;
    }

    private static JsonNode? Scalar(MacroValue value)
    {
        if (value.Text is not null)
            return JsonValue.Create(value.Text);

        if (value.Number is double number)
            return JsonValue.Create(number);

        return value.Flag is bool flag ? JsonValue.Create(flag) : null;
    }

    private static JsonArray Strings(IEnumerable<string> values) => new([.. values.Select(value => (JsonNode?)JsonValue.Create(value))]);

    private static string Camel(string name) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(name);
}

/// <summary>
/// Feeds <see cref="IRemoteMacroRunLog"/> from <see cref="IMacroAutomationService.RunStatusChanged"/> (C634), so a remote client can read the
/// outcome of a run that ended. Ensures: records each event that carries a result (every trigger, Rejected and Ignored runs included);
/// <see cref="Start"/> subscribes once; <see cref="Dispose"/> unsubscribes; a record failure never reaches the engine.
/// </summary>
public sealed class RemoteMacroRunLogFeed(IMacroAutomationService macros, IRemoteMacroRunLog runLog) : IDisposable
{
    private readonly IMacroAutomationService _macros = macros ?? throw new ArgumentNullException(nameof(macros));
    private readonly IRemoteMacroRunLog _runLog = runLog ?? throw new ArgumentNullException(nameof(runLog));
    private readonly Lock _gate = new();
    private bool _subscribed;
    private bool _disposed;

    /// <summary>Subscribes to the engine. A second call, or a call after <see cref="Dispose"/>, does nothing.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_subscribed || _disposed)
                return;

            _macros.RunStatusChanged += OnRunStatusChanged;
            _subscribed = true;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_subscribed)
                _macros.RunStatusChanged -= OnRunStatusChanged;

            _subscribed = false;
            _disposed = true;
        }
    }

    private void OnRunStatusChanged(object? sender, MacroRunStatusChangedEventArgs e)
    {
        try
        {
            if (e.Result is not null)
                _runLog.Record(e.Result);
        }
        catch (Exception ex)
        {
            // The engine raises this event; a log failure must never reach a run. Type only: a message could hold run data.
            System.Diagnostics.Debug.WriteLine("Remote run log record failed: " + ex.GetType().Name);
        }
    }
}

/// <summary>
/// The timer read model of the remote API (<see cref="RemoteApiRoutes.Timers"/>), as <see cref="JsonNode"/> trees (trim safe).
/// Ensures: one object per configured timer in stored order, then one per live timer with no configuration; a configured timer with no live entry
/// reads as stopped with its configured length; a live timer with no configuration reports <c>allowOverrun</c> as its <see cref="TimerSnapshot.IsOverrun"/>; <c>allowOverrun</c> is the stored flag, so a per-start override of it is not shown (Gap: C807, the snapshot has no allow-overrun field); <c>remaining</c> is whole seconds (rounded up; 0 past the end unless <c>allowOverrun</c>, then negative) for a timer that counts down; <c>state</c> is the status at now: a running countdown past <c>endsAt</c> is <c>completed</c>, or <c>overrun</c> with <c>allowOverrun</c>
/// and null for an elapsed timer; <c>endsAt</c> is <see cref="TimerSnapshot.EndsAt"/> in ISO 8601 UTC with milliseconds and <c>Z</c> (only while a countdown runs) or null;
/// <c>shown</c> is <see cref="TimerDisplayFormat.Format(TimerSnapshot, bool, DateTimeOffset)"/>. Never <see cref="TimerSnapshot.ActiveColor"/> or other style data.
/// </summary>
internal static class RemoteTimerReadModel
{
    /// <summary>The timers at <paramref name="now"/>.</summary>
    public static IReadOnlyList<JsonObject> List(
        IReadOnlyList<ShowTimerDefinition> configured, IReadOnlyDictionary<string, TimerSnapshot> live, DateTimeOffset now)
    {
        var list = new List<JsonObject>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ShowTimerDefinition definition in configured)
        {
            if (string.IsNullOrWhiteSpace(definition.Id) || !seen.Add(definition.Id))
                continue;

            TimerSnapshot timer = Find(live, definition.Id) ?? Stopped(definition);
            list.Add(Timer(timer with { Name = definition.Name }, definition.AllowsOverrun, now));
        }

        foreach (TimerSnapshot timer in live.Values.Where(timer => seen.Add(timer.Id)).OrderBy(timer => timer.Id, StringComparer.OrdinalIgnoreCase))
            list.Add(Timer(timer, timer.IsOverrun, now));

        return list;
    }

    /// <summary>One timer. Internal for tests.</summary>
    internal static JsonObject Timer(TimerSnapshot timer, bool allowOverrun, DateTimeOffset now) => new()
    {
        ["id"] = timer.Id,
        ["name"] = timer.Name,
        ["kind"] = Camel(timer.Kind.ToString()),
        ["state"] = Camel(TimerDisplayFormat.StatusAt(timer, allowOverrun, now).ToString()),
        ["remaining"] = Remaining(timer, allowOverrun, now),
        ["endsAt"] = timer.EndsAt?.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
        ["allowOverrun"] = allowOverrun,
        ["shown"] = TimerDisplayFormat.Format(timer, allowOverrun, now),
    };

    private static TimerSnapshot? Find(IReadOnlyDictionary<string, TimerSnapshot> live, string id) =>
        live.TryGetValue(id, out TimerSnapshot? timer)
            ? timer
            : live.Values.FirstOrDefault(entry => string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));

    private static TimerSnapshot Stopped(ShowTimerDefinition definition)
    {
        GeneratedTimerKind kind = ShowControlsModelHelpers.ParseTimerKind(definition.Kind);
        return new TimerSnapshot
        {
            Id = definition.Id,
            Name = definition.Name,
            Kind = kind,
            Status = GeneratedTimerStatus.Stopped,
            Remaining = kind == GeneratedTimerKind.ElapsedTime ? null : TimeSpan.FromSeconds(Math.Max(0, definition.DurationSeconds)),
        };
    }

    private static JsonNode? Remaining(TimerSnapshot timer, bool allowOverrun, DateTimeOffset now) =>
        TimerDisplayFormat.RemainingSecondsAt(timer, allowOverrun, now) is { } seconds ? JsonValue.Create(seconds) : null;

    private static string Camel(string name) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(name);
}
