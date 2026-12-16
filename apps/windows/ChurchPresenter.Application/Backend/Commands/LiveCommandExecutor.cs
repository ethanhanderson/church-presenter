using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;

namespace ChurchPresenter.Backend.Commands;

/// <summary>
/// Expands live commands into normalized action batches and applies them.
/// </summary>
public interface ILiveCommandExecutor
{
    /// <summary>Expands a command into deterministic actions.</summary>
    /// <remarks>
    /// Requires: <c>command.Kind</c> is a defined <see cref="LiveCommandKind"/>.
    /// Ensures: pure (no state change); one action; the batch and the action copy Id, CorrelationId, and Source.
    /// Throws: NotSupportedException for an undefined kind, before any change.
    /// </remarks>
    ActionBatch Expand(LiveCommand command);

    /// <summary>Expands multiple commands into one deterministic action batch.</summary>
    ActionBatch Expand(IEnumerable<LiveCommand> commands, LiveCommandSource? source = null, string? macroId = null);

    /// <summary>Expands a macro into one deterministic action batch.</summary>
    /// <remarks>
    /// Ensures: one batch with <c>MacroId = macro.Id</c>, actions in macro order; a supplied source replaces each action source.
    /// Ensures (target): every action shares one non-empty CorrelationId; a nested macro expands on the same
    /// executor; a cycle (A to B to A) is a validation error. Gap: C104.
    /// </remarks>
    ActionBatch ExpandMacro(LiveMacroDefinition macro, LiveCommandSource? source = null);

    /// <summary>Executes a command against the supplied live render state.</summary>
    ActionResult Execute(LiveRenderSessionState state, LiveCommand command);

    /// <summary>Executes a pre-expanded action batch against the supplied live render state.</summary>
    /// <remarks>
    /// Requires: <paramref name="state"/> is the current runtime state (the caller holds the runtime gate).
    /// Ensures: <c>Succeeded</c> is false when any diagnostic is raised; the input state is not mutated.
    /// Ensures (target): validation and authorization run here for every source and return a typed
    /// <see cref="LiveCommandErrorCode"/>. Gap: C103.
    /// </remarks>
    ActionResult Execute(LiveRenderSessionState state, ActionBatch batch);
}

/// <summary>
/// Foundation command executor shared by local UI, slide actions, macros, and future remotes.
/// </summary>
public sealed class LiveCommandExecutor(IBackendRenderEngine renderEngine) : ILiveCommandExecutor
{
    /// <inheritdoc />
    public ActionBatch Expand(LiveCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        LiveAction action = command.Kind switch
        {
            LiveCommandKind.SetLayerPayload => new LiveAction
            {
                Kind = LiveActionKind.SetLayerPayload,
                Target = command.Target,
                Payload = command.Payload,
                Transition = command.Transition,
            },
            LiveCommandKind.Clear => new LiveAction
            {
                Kind = LiveActionKind.ClearLayers,
                Target = command.Target,
                Clear = command.Clear,
            },
            LiveCommandKind.SetLook => new LiveAction
            {
                Kind = LiveActionKind.SetLook,
                Target = command.Target,
                Look = command.Look,
            },
            LiveCommandKind.SetStageLayout => new LiveAction
            {
                Kind = LiveActionKind.SetStageLayout,
                Target = command.Target,
                StageLayoutId = command.StageLayoutId,
                DeliveryMode = command.DeliveryMode,
            },
            LiveCommandKind.SetOverlayState => new LiveAction
            {
                Kind = LiveActionKind.SetOverlayState,
                Target = command.Target,
                Overlay = command.Overlay,
            },
            LiveCommandKind.SetTimerState => new LiveAction
            {
                Kind = LiveActionKind.SetTimerState,
                Target = command.Target,
                Timer = command.Timer,
            },
            LiveCommandKind.SetCaptureSessionState => new LiveAction
            {
                Kind = LiveActionKind.SetCaptureSessionState,
                Target = command.Target,
                CaptureSession = command.CaptureSession,
            },
            LiveCommandKind.NextBuild => new LiveAction
            {
                Kind = LiveActionKind.NextBuild,
                Target = command.Target,
                Delta = command.Delta,
            },
            _ => throw new NotSupportedException($"Unsupported live command kind '{command.Kind}'."),
        };

        return new ActionBatch
        {
            SourceCommandId = command.Id,
            CorrelationId = command.CorrelationId,
            Source = command.Source,
            Actions = [WithCommandMetadata(action, command)],
        };
    }

    /// <inheritdoc />
    public ActionBatch Expand(IEnumerable<LiveCommand> commands, LiveCommandSource? source = null, string? macroId = null)
    {
        ArgumentNullException.ThrowIfNull(commands);

        LiveCommand[] materializedCommands = commands.ToArray();
        if (materializedCommands.Length == 0)
        {
            return new ActionBatch
            {
                Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Automation },
                MacroId = macroId,
            };
        }

        List<LiveAction> actions = [];
        foreach (LiveCommand command in materializedCommands)
        {
            ActionBatch expanded = Expand(command);
            actions.AddRange(expanded.Actions.Select(action => action with { Source = source ?? action.Source }));
        }

        return new ActionBatch
        {
            SourceCommandId = materializedCommands.Length == 1 ? materializedCommands[0].Id : Guid.NewGuid(),
            CorrelationId = materializedCommands.Length == 1 ? materializedCommands[0].CorrelationId : null,
            Source = source ?? materializedCommands[0].Source,
            MacroId = macroId,
            Actions = actions,
        };
    }

    /// <inheritdoc />
    public ActionBatch ExpandMacro(LiveMacroDefinition macro, LiveCommandSource? source = null)
    {
        ArgumentNullException.ThrowIfNull(macro);

        return Expand(
            macro.Commands,
            source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Macro, Id = macro.Id },
            macro.Id);
    }

    /// <inheritdoc />
    public ActionResult Execute(LiveRenderSessionState state, LiveCommand command)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(command);

        return Execute(state, Expand(command));
    }

    /// <inheritdoc />
    public ActionResult Execute(LiveRenderSessionState state, ActionBatch batch)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(batch);

        RenderEngineResult result = renderEngine.Apply(state, batch);

        return new ActionResult
        {
            Succeeded = result.Diagnostics.Count == 0,
            Batch = batch,
            State = result.State,
            Diagnostics = result.Diagnostics,
        };
    }

    /// <summary>Creates a command that sets a layer payload.</summary>
    public static LiveCommand SetLayerPayload(
        LayerId layer,
        OutputLayerKind role,
        RenderPayloadDescriptor payload,
        LiveCommandSource? source = null,
        LayerTransitionState? transition = null)
    {
        ArgumentNullException.ThrowIfNull(payload);

        return new LiveCommand
        {
            Kind = LiveCommandKind.SetLayerPayload,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Target = LiveCommandTarget.ForLayer(layer, role),
            Payload = payload,
            Transition = transition,
        };
    }

    /// <summary>Creates a command that clears specific layers.</summary>
    public static LiveCommand ClearLayers(
        IEnumerable<LayerId> layers,
        LiveCommandSource? source = null)
    {
        ArgumentNullException.ThrowIfNull(layers);

        return new LiveCommand
        {
            Kind = LiveCommandKind.Clear,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Clear = new ClearCommand { Layers = layers.ToHashSet() },
        };
    }

    /// <summary>Creates a command that clears every layer a set of scopes reaches. The runtime resolves them against the stack (I158).</summary>
    public static LiveCommand ClearScopes(IEnumerable<ChurchPresenter.Models.Output.OutputClearScope> scopes, LiveCommandSource? source = null)
    {
        ArgumentNullException.ThrowIfNull(scopes);

        return new LiveCommand
        {
            Kind = LiveCommandKind.Clear,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Clear = new ClearCommand { Scopes = scopes.ToArray() },
        };
    }

    /// <summary>Creates a command that clears every layer of the stack except Mask. The runtime resolves the list under its gate (I158).</summary>
    public static LiveCommand ClearAll(LiveCommandSource? source = null)
    {
        return new LiveCommand
        {
            Kind = LiveCommandKind.Clear,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Clear = new ClearCommand { ClearAll = true },
        };
    }

    /// <summary>Creates a command that clears a configured clear group.</summary>
    public static LiveCommand ClearGroup(string clearGroupId, LiveCommandSource? source = null)
    {
        return new LiveCommand
        {
            Kind = LiveCommandKind.Clear,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Clear = new ClearCommand { ClearGroupId = clearGroupId },
        };
    }

    /// <summary>Creates a command that activates a Look.</summary>
    public static LiveCommand SetLook(LookPreset look, LiveCommandSource? source = null)
    {
        ArgumentNullException.ThrowIfNull(look);

        return new LiveCommand
        {
            Kind = LiveCommandKind.SetLook,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Look = look,
        };
    }

    /// <summary>Creates a command that assigns a stage layout to a stage screen.</summary>
    public static LiveCommand SetStageLayout(
        string screenId,
        string stageLayoutId,
        StageAudienceCommandMode deliveryMode = StageAudienceCommandMode.StageAndAudience,
        LiveCommandSource? source = null)
    {
        return new LiveCommand
        {
            Kind = LiveCommandKind.SetStageLayout,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Target = LiveCommandTarget.Screen(screenId),
            StageLayoutId = stageLayoutId,
            DeliveryMode = deliveryMode,
        };
    }

    /// <summary>Creates a command that updates generated overlay state.</summary>
    public static LiveCommand SetOverlay(
        OverlayContentState overlay,
        LiveCommandSource? source = null,
        LayerTransitionState? transition = null)
    {
        ArgumentNullException.ThrowIfNull(overlay);

        return new LiveCommand
        {
            Kind = LiveCommandKind.SetOverlayState,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Overlay = overlay,
            Transition = transition,
        };
    }

    /// <summary>Creates a command that updates timer state.</summary>
    public static LiveCommand SetTimer(
        TimerSnapshot timer,
        LiveCommandSource? source = null)
    {
        ArgumentNullException.ThrowIfNull(timer);

        return new LiveCommand
        {
            Kind = LiveCommandKind.SetTimerState,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Timer = timer,
        };
    }

    /// <summary>Creates a command that updates capture-session state.</summary>
    public static LiveCommand SetCaptureSession(
        CaptureSessionState captureSession,
        LiveCommandSource? source = null)
    {
        ArgumentNullException.ThrowIfNull(captureSession);

        return new LiveCommand
        {
            Kind = LiveCommandKind.SetCaptureSessionState,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            CaptureSession = captureSession,
        };
    }

    /// <summary>Creates a command that advances build index on a frozen slide payload.</summary>
    public static LiveCommand NextBuild(
        LayerId layer,
        OutputLayerKind role,
        int delta = 1,
        LiveCommandSource? source = null)
    {
        return new LiveCommand
        {
            Kind = LiveCommandKind.NextBuild,
            Source = source ?? new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Target = LiveCommandTarget.ForLayer(layer, role),
            Delta = delta,
        };
    }

    private static LiveAction WithCommandMetadata(LiveAction action, LiveCommand command)
    {
        return action with
        {
            SourceCommandId = command.Id,
            CorrelationId = command.CorrelationId,
            Source = command.Source,
        };
    }
}