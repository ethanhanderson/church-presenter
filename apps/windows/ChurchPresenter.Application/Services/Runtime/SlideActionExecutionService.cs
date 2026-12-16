using System.Text.Json;

using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Automation.Macros;

using Microsoft.Extensions.Logging;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.Services.Runtime;

/// <summary>
/// Executes serialized slide actions when a slide is activated.
/// </summary>
public interface ISlideActionExecutionService
{
    /// <summary>
    /// Executes runtime behaviors associated with a slide activation (legacy callers: the host take copies and the playlist cue rows).
    /// Ensures: activates the slide's go-to-next timer first (I166), then does what
    /// <see cref="ExecuteForSlide(PresentationSlide?, LiveCommandSource, string?)"/> does with a <c>SlideAction</c> source whose id is
    /// the slide id and no correlation id; the started runs and dispatches are not returned or awaited.
    /// </summary>
    void ExecuteForSlide(PresentationSlide? slide);

    /// <summary>
    /// Executes the slide actions for a take that has a caller source and correlation id (the take port, <c>IPresentationTakeService</c>).
    /// Ensures: does what <see cref="ExecuteForSlide(PresentationSlide?)"/> does, but every <see cref="ICueDispatcher"/> dispatch it makes carries
    /// <paramref name="source"/> and <paramref name="correlationId"/> (null: none), so a slide taken by a macro step dispatches with the run's ids (I162).
    /// Ensures: returns the handles of the macro runs that a stored-macro slide action started (<c>IMacroAutomationService.Start</c>, trigger
    /// SlideAction, trigger detail the slide id), in action order, including a refused run (its handle is already complete), so the caller can await every run;
    /// an inline command copy (legacy, C804) starts no run and adds no handle. Starts them in the caller's async flow, so the ambient run chain (<c>MacroRunContext.Ambient</c>) reaches them (I126).
    /// Ensures: never awaits the runs itself; a null slide or a slide with no actions returns an empty list.
    /// Ensures: never activates the slide's go-to-next timer; the take port starts it after the take (I166).
    /// </summary>
    IReadOnlyList<MacroRunHandle> ExecuteForSlide(PresentationSlide? slide, LiveCommandSource source, string? correlationId);

    /// <summary>
    /// Same as <see cref="ExecuteForSlide(PresentationSlide?, LiveCommandSource, string?)"/>, and also returns the dispatch tasks it started
    /// (each command dispatch and each legacy inline macro batch, in action order), so a take inside a macro run can await them and report a failed receipt.
    /// Ensures: never awaits them itself. The default (for a double that dispatches nothing) returns no dispatch tasks.
    /// </summary>
    SlideActionExecution ExecuteForSlideWithDispatches(PresentationSlide? slide, LiveCommandSource source, string? correlationId) =>
        new(ExecuteForSlide(slide, source, correlationId), []);

    /// <summary>Collects companion live commands that should travel with a slide take.</summary>
    IReadOnlyList<LiveCommand> ExpandCommandsForSlide(PresentationSlide? slide);

    /// <summary>Runs macro-style slide actions after the primary take-live command.</summary>
    void ExecuteMacroActionsForSlide(PresentationSlide? slide);
}

/// <summary>What a slide-action pass started.</summary>
/// <param name="Runs">The macro runs started by stored-macro actions, in action order.</param>
/// <param name="Dispatches">The dispatch tasks started (command dispatches and legacy inline macro batches), in action order.</param>
public sealed record SlideActionExecution(IReadOnlyList<MacroRunHandle> Runs, IReadOnlyList<Task<DispatchReceipt>> Dispatches);

/// <inheritdoc />
public sealed class SlideActionExecutionService(
    ICueDispatcher cueDispatcher,
    IMacroLibraryService macroLibrary,
    IMacroAutomationService macroAutomation,
    IShowTimerService timers,
    ILogger<SlideActionExecutionService> logger) : ISlideActionExecutionService
{
    private static readonly JsonSerializerOptions MacroCommandJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    // Slide action types (normalized) that build one live command each. A lookup table keeps the dispatch path short (I132).
    private static readonly Dictionary<string, Func<SlideActionDefinition, LiveCommandSource, LiveCommand>> CommandBuilders =
        new(StringComparer.Ordinal)
        {
            ["clearpresentation"] = static (_, source) => ClearRoleCommand(OutputClearScope.Presentation, source),
            ["clearmedia"] = static (_, source) => ClearRoleCommand(OutputClearScope.PresentationMedia, source),
            ["blackouton"] = static (action, source) => CreateMaskCommand(action, isVisible: true, source),
            ["blackoutoff"] = static (action, source) => CreateMaskCommand(action, isVisible: false, source),
            ["clearall"] = static (_, source) => LiveCommandExecutor.ClearAll(source),
            ["clearmessages"] = static (_, source) => LiveCommandExecutor.ClearLayers([BuiltInLayerIds.For(BackendOutputLayerKind.Messages)], source),
            ["clearprops"] = static (_, source) => LiveCommandExecutor.ClearLayers([BuiltInLayerIds.For(BackendOutputLayerKind.Props)], source),
            ["clearannouncements"] = static (_, source) => LiveCommandExecutor.ClearLayers([BuiltInLayerIds.For(BackendOutputLayerKind.Announcements)], source),
            ["message"] = Overlay(OverlayContentKind.Message, isVisible: true),
            ["setmessage"] = Overlay(OverlayContentKind.Message, isVisible: true),
            ["showmessage"] = Overlay(OverlayContentKind.Message, isVisible: true),
            ["hidemessage"] = Overlay(OverlayContentKind.Message, isVisible: false),
            ["dismissmessage"] = Overlay(OverlayContentKind.Message, isVisible: false),
            ["prop"] = Overlay(OverlayContentKind.Prop, isVisible: true),
            ["setprop"] = Overlay(OverlayContentKind.Prop, isVisible: true),
            ["showprop"] = Overlay(OverlayContentKind.Prop, isVisible: true),
            ["hideprop"] = Overlay(OverlayContentKind.Prop, isVisible: false),
            ["dismissprop"] = Overlay(OverlayContentKind.Prop, isVisible: false),
            ["announcement"] = Overlay(OverlayContentKind.Announcement, isVisible: true),
            ["setannouncement"] = Overlay(OverlayContentKind.Announcement, isVisible: true),
            ["showannouncement"] = Overlay(OverlayContentKind.Announcement, isVisible: true),
            ["hideannouncement"] = Overlay(OverlayContentKind.Announcement, isVisible: false),
            ["dismissannouncement"] = Overlay(OverlayContentKind.Announcement, isVisible: false),
            ["stagemessage"] = Overlay(OverlayContentKind.StageMessage, isVisible: true),
            ["setstagemessage"] = Overlay(OverlayContentKind.StageMessage, isVisible: true),
            ["showstagemessage"] = Overlay(OverlayContentKind.StageMessage, isVisible: true),
            ["clearstagemessage"] = Overlay(OverlayContentKind.StageMessage, isVisible: false),
            ["hidestagemessage"] = Overlay(OverlayContentKind.StageMessage, isVisible: false),
        };

    // Slide action types (normalized) with an effect outside the command batch. Pending commands dispatch before each one, so actions keep their order.
    private static readonly Dictionary<string, SlideActionEffect> EffectKinds = new(StringComparer.Ordinal)
    {
        ["timer"] = SlideActionEffect.StartTimer,
        ["starttimer"] = SlideActionEffect.StartTimer,
        ["gotonexttimer"] = SlideActionEffect.StartTimer,
        ["cleartimer"] = SlideActionEffect.StopTimer,
        ["stoptimer"] = SlideActionEffect.StopTimer,
        ["macro"] = SlideActionEffect.Macro,
        ["triggermacro"] = SlideActionEffect.Macro,
    };

    private readonly ICueDispatcher _cueDispatcher = cueDispatcher ?? throw new ArgumentNullException(nameof(cueDispatcher));
    private readonly IMacroLibraryService _macroLibrary = macroLibrary ?? throw new ArgumentNullException(nameof(macroLibrary));
    private readonly IMacroAutomationService _macroAutomation = macroAutomation ?? throw new ArgumentNullException(nameof(macroAutomation));
    private readonly IShowTimerService _timers = timers ?? throw new ArgumentNullException(nameof(timers));
    private readonly ILogger<SlideActionExecutionService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private enum SlideActionEffect
    {
        StartTimer,
        StopTimer,
        Macro,
    }

    // A role-wide clear names its scope. The runtime resolves the layers from the current stack under its gate (I158, C743): the built-in layer and every custom layer of that role.
    private static LiveCommand ClearRoleCommand(OutputClearScope scope, LiveCommandSource source) =>
        LiveCommandExecutor.ClearScopes([scope], source);

    private static Func<SlideActionDefinition, LiveCommandSource, LiveCommand> Overlay(OverlayContentKind kind, bool isVisible) =>
        (action, source) => CreateOverlayCommand(action, kind, isVisible, source);

    /// <inheritdoc />
    public void ExecuteForSlide(PresentationSlide? slide)
    {
        if (slide == null)
            return;

        // Legacy callers have no take port that starts the go-to-next timer, so this member starts it (I166).
        if (!string.IsNullOrWhiteSpace(slide.GoToNextTimerId))
            _timers.ActivateTimer(slide.GoToNextTimerId);

        _ = ExecuteForSlideWithDispatches(slide, new LiveCommandSource { Kind = LiveCommandSourceKind.SlideAction, Id = slide.Id }, null);
    }

    /// <inheritdoc />
    public IReadOnlyList<MacroRunHandle> ExecuteForSlide(PresentationSlide? slide, LiveCommandSource source, string? correlationId) =>
        ExecuteForSlideWithDispatches(slide, source, correlationId).Runs;

    /// <inheritdoc />
    public SlideActionExecution ExecuteForSlideWithDispatches(PresentationSlide? slide, LiveCommandSource source, string? correlationId)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (slide == null)
            return new SlideActionExecution([], []);

        var run = new SlideActionRun(slide.Id, source, correlationId);
        foreach (SlideActionDefinition action in slide.Actions)
            ExecuteAction(action, run);

        FlushPendingCommands(run);
        return new SlideActionExecution(run.Handles, run.Dispatches);
    }

    /// <inheritdoc />
    public IReadOnlyList<LiveCommand> ExpandCommandsForSlide(PresentationSlide? slide) =>
        Array.Empty<LiveCommand>();

    /// <inheritdoc />
    public void ExecuteMacroActionsForSlide(PresentationSlide? slide) =>
        ExecuteForSlide(slide);

    // Commands build up until an action with an effect outside the pipeline batch (a timer or a macro).
    private void ExecuteAction(SlideActionDefinition action, SlideActionRun run)
    {
        string actionType = NormalizeActionType(action.Type);
        if (CommandBuilders.TryGetValue(actionType, out Func<SlideActionDefinition, LiveCommandSource, LiveCommand>? build))
        {
            run.Pending.Add(build(action, run.Source) with { CorrelationId = run.CorrelationId });
            return;
        }

        if (!EffectKinds.TryGetValue(actionType, out SlideActionEffect effect))
        {
            _logger.LogDebug("Ignoring unsupported slide action type {ActionType}.", action.Type);
            return;
        }

        FlushPendingCommands(run);
        ExecuteEffect(action, effect, run);
    }

    private void ExecuteEffect(SlideActionDefinition action, SlideActionEffect effect, SlideActionRun run)
    {
        switch (effect)
        {
            case SlideActionEffect.StartTimer:
                if (!string.IsNullOrWhiteSpace(action.Value))
                    _timers.ActivateTimer(action.Value);
                break;
            case SlideActionEffect.StopTimer:
                _timers.ActivateTimer(null);
                break;
            default:
                ExecuteMacroAction(action, run);
                break;
        }
    }

    private void FlushPendingCommands(SlideActionRun run)
    {
        if (run.Pending.Count == 0)
            return;

        foreach (LiveCommand command in run.Pending)
            run.Dispatches.Add(_cueDispatcher.DispatchAsync(command));

        run.Pending.Clear();
    }

    // A stored macro id runs through the engine (I161, C804). A slide action with no stored macro of that id keeps the legacy inline "commands" copy.
    // The run starts in the caller's async flow, so the ambient run chain reaches it (I126). The trigger detail stays the slide id.
    private bool TryStartStoredMacro(SlideActionDefinition action, SlideActionRun run)
    {
        string? macroId = action.Value?.Trim();
        if (string.IsNullOrWhiteSpace(macroId) || !_macroLibrary.Current.Macros.ContainsKey(macroId))
            return false;

        try
        {
            MacroRunHandle handle = _macroAutomation.Start(new MacroRunRequest(macroId, MacroTriggerKind.SlideAction, run.SlideId));
            // Observe a faulted run so it never surfaces as an unobserved task exception.
            _ = handle.Completion.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            run.Handles.Add(handle);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Macro {MacroId} could not start from slide action {ActionId}.", macroId, action.Id);
        }

        return true;
    }

    private void ExecuteMacroAction(SlideActionDefinition action, SlideActionRun run)
    {
        if (TryStartStoredMacro(action, run))
            return;

        if (!TryReadMacroCommands(action, out IReadOnlyList<LiveCommand> commands))
        {
            _logger.LogDebug("Ignoring macro slide action {ActionId} because it does not contain commands.", action.Id);
            return;
        }

        string macroId = !string.IsNullOrWhiteSpace(action.Value)
            ? action.Value.Trim()
            : ResolveActionId(action, "macro");
        // Each command keeps the caller source and correlation id so the pipeline attributes it correctly (I11, I13, I162).
        commands = [.. commands.Select(command => command with { Source = run.Source, CorrelationId = run.CorrelationId })];
        run.Dispatches.Add(_cueDispatcher.ExecuteMacroAsync(
            new LiveMacroDefinition
            {
                Id = macroId,
                Name = action.Label ?? macroId,
                Commands = commands,
            },
            run.Source));
    }

    private static bool TryReadMacroCommands(
        SlideActionDefinition action,
        out IReadOnlyList<LiveCommand> commands)
    {
        commands = Array.Empty<LiveCommand>();
        if (action.ExtensionData == null)
            return false;

        if (!action.ExtensionData.TryGetValue("commands", out JsonElement commandsElement)
            || commandsElement.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        commands = commandsElement.Deserialize<List<LiveCommand>>(MacroCommandJsonOptions) ?? [];
        return commands.Count > 0;
    }

    private static LiveCommand CreateMaskCommand(
        SlideActionDefinition action,
        bool isVisible,
        LiveCommandSource source)
    {
        return CreateOverlayCommand(action, OverlayContentKind.Mask, isVisible, source);
    }

    private static LiveCommand CreateOverlayCommand(
        SlideActionDefinition action,
        OverlayContentKind kind,
        bool isVisible,
        LiveCommandSource source)
    {
        string fallbackPrefix = kind.ToString().ToLowerInvariant();
        string id = ResolveActionId(action, fallbackPrefix);
        string name = string.IsNullOrWhiteSpace(action.Label)
            ? ToDisplayName(kind)
            : action.Label;
        string? text = isVisible
            ? FirstNonWhiteSpace(action.Value, action.Label, name)
            : null;

        return LiveCommandExecutor.SetOverlay(
            new OverlayContentState
            {
                Id = id,
                Name = name,
                Kind = kind,
                IsVisible = isVisible,
                Text = text,
            },
            source);
    }

    private static string ResolveActionId(SlideActionDefinition action, string fallbackPrefix)
    {
        return FirstNonWhiteSpace(action.Id, action.Value, action.Label)
            ?? $"{fallbackPrefix}-{Guid.NewGuid():N}";
    }

    private static string ToDisplayName(OverlayContentKind kind)
    {
        return kind switch
        {
            OverlayContentKind.StageMessage => "Stage Message",
            _ => kind.ToString(),
        };
    }

    private static string NormalizeActionType(string? actionType)
    {
        return string.IsNullOrWhiteSpace(actionType)
            ? string.Empty
            : actionType.Replace("-", string.Empty, StringComparison.Ordinal)
                .Replace("_", string.Empty, StringComparison.Ordinal)
                .Trim()
                .ToLowerInvariant();
    }

    private static string? FirstNonWhiteSpace(params string?[] values)
    {
        return values.FirstOrDefault(static value => !string.IsNullOrWhiteSpace(value));
    }

    /// <summary>The state of one slide-action pass: the caller ids, the commands not yet dispatched, and the runs started.</summary>
    private sealed class SlideActionRun(string slideId, LiveCommandSource source, string? correlationId)
    {
        public string SlideId { get; } = slideId;

        public LiveCommandSource Source { get; } = source;

        public string? CorrelationId { get; } = correlationId;

        public List<LiveCommand> Pending { get; } = [];

        public List<MacroRunHandle> Handles { get; } = [];

        public List<Task<DispatchReceipt>> Dispatches { get; } = [];
    }
}
