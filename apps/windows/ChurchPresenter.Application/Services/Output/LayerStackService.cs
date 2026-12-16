using ChurchPresenter.Backend.Layers;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Output;

/// <summary>
/// Owns the current layer stack and keeps it in the <c>layerStack</c> section of Configurations/Output.json.
/// It reads and writes through <see cref="ISharedConfigService"/>, the one owner of Output.json.
/// </summary>
/// <remarks>
/// The host calls <see cref="ReloadAsync"/> once after <see cref="ISharedConfigService.LoadAsync"/>, because the
/// constructor reads only what is already loaded. When the stored section is invalid, or Output.json is not valid JSON,
/// <see cref="Current"/> is the default stack, <see cref="Diagnostic"/> says why (InvalidDocument), and
/// <see cref="ApplyEditAsync"/> refuses with InvalidDocument until the file is fixed and <see cref="ReloadAsync"/> accepts
/// it, or the operator calls <see cref="ResetToDefaultAsync"/>. This keeps an edit from overwriting a file the operator
/// can still repair. `CuePipelineRuntime` subscribes to <see cref="Changed"/> and turns
/// <see cref="LayerStackDiff.LayersToClear"/> into clear commands (I154).
/// </remarks>
public sealed class LayerStackService : ILayerStackService
{
    private readonly ISharedConfigService _sharedConfig;
    private readonly ILogger<LayerStackService> _logger;

    // I152: edits and reloads run one at a time, so each edit sees the stack the previous edit saved.
    private readonly SemaphoreSlim _gate = new(1, 1);

    // I154: events are queued while the gate is held (so the queue order is the edit order) and raised after it is released.
    private readonly Queue<Action> _events = new();
    private readonly object _eventLock = new();
    private bool _raising;

    private volatile LayerStackDefinition _current;
    private volatile string? _invalidStoredReason;
    private volatile string? _saveFailure;

    /// <summary>Creates the service. The stack starts from the loaded file, or the default stack.</summary>
    public LayerStackService(ISharedConfigService sharedConfig, ILogger<LayerStackService> logger)
    {
        _sharedConfig = sharedConfig ?? throw new ArgumentNullException(nameof(sharedConfig));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        StoredStack stored = ReadStored();
        _invalidStoredReason = stored.InvalidReason;
        _current = stored.Stack ?? LayerStackDefaults.CreateDefault();
    }

    /// <inheritdoc />
    public LayerStackDefinition Current => _current;

    /// <inheritdoc />
    public LayerStackDiagnostic? Diagnostic => BuildDiagnostic(_invalidStoredReason, _saveFailure);

    /// <inheritdoc />
    public event EventHandler<LayerStackChangedEventArgs>? Changed;

    /// <inheritdoc />
    public event EventHandler? DiagnosticChanged;

    /// <inheritdoc />
    public async Task<LayerStackResult> ApplyEditAsync(
        Func<LayerStackDefinition, LayerStackResult> edit,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(edit);

        LayerStackResult result;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            result = await ApplyLockedAsync(edit, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        // Handlers run after the gate is released, so a handler can call ApplyEditAsync (I154).
        RaiseQueued();
        return result;
    }

    /// <inheritdoc />
    public async Task<LayerStackResult> ResetToDefaultAsync(CancellationToken ct = default)
    {
        LayerStackResult result;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            LayerStackDefinition before = _current;
            LayerStackDefinition defaults = LayerStackDefaults.CreateDefault();
            LayerStackResult built = LayerStackDefinition.TryCreate(before.Version + 1, defaults.VisualBottomToTop, defaults.Audio);
            result = await CommitLockedAsync(before, built, clearInvalid: true, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        RaiseQueued();
        return result;
    }

    /// <inheritdoc />
    public async Task ReloadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _sharedConfig.LoadAsync(ct).ConfigureAwait(false);
            ReloadLocked();
        }
        finally
        {
            _gate.Release();
        }

        RaiseQueued();
    }

    // Caller holds the gate. Invalid file: keep Current, set the diagnostic. Valid file: replace Current when it differs.
    private void ReloadLocked()
    {
        StoredStack stored = ReadStored();
        SetState(stored.InvalidReason, saveFailure: null);
        if (stored.InvalidReason is not null)
            return;

        LayerStackDefinition next = stored.Stack ?? LayerStackDefaults.CreateDefault();
        LayerStackDefinition before = _current;
        if (SameStack(before, next))
            return;

        _current = next;
        EnqueueChanged(CreateArgs(before, next));
    }

    private Task<LayerStackResult> ApplyLockedAsync(Func<LayerStackDefinition, LayerStackResult> edit, CancellationToken ct)
    {
        if (_invalidStoredReason is { } reason)
        {
            return Task.FromResult(LayerStackResult.Fail(
                LayerStackErrorCode.InvalidDocument,
                null,
                "The stored layerStack is invalid and edits are refused until it is fixed and reloaded: " + reason));
        }

        LayerStackDefinition before = _current;
        return CommitLockedAsync(before, edit(before), clearInvalid: false, ct);
    }

    // Caller holds the gate. Saves a successful edit, then publishes it. A failed save changes nothing in memory.
    private async Task<LayerStackResult> CommitLockedAsync(
        LayerStackDefinition before,
        LayerStackResult result,
        bool clearInvalid,
        CancellationToken ct)
    {
        if (!result.IsSuccess)
            return result;

        LayerStackDefinition after = result.Stack!;
        ct.ThrowIfCancellationRequested();
        string? failure = await TrySaveAsync(before, after).ConfigureAwait(false);
        if (failure is not null)
        {
            SetState(_invalidStoredReason, failure);
            return LayerStackResult.Fail(LayerStackErrorCode.IoFailed, null, failure);
        }

        _current = after;
        SetState(clearInvalid ? null : _invalidStoredReason, saveFailure: null);
        EnqueueChanged(CreateArgs(before, after));
        return result;
    }

    private StoredStack ReadStored()
    {
        if (_sharedConfig.OutputLoadError is { } fileError)
        {
            string fileReason = "Output.json is not valid JSON or cannot be read: " + fileError;
            _logger.LogWarning("{Reason}", fileReason);
            return new StoredStack(null, fileReason);
        }

        LayerStackDocument? document = _sharedConfig.Output.LayerStack;
        if (document is null)
            return new StoredStack(null, null);

        LayerStackResult result = LayerStackDocument.ToDefinition(document);
        if (result.IsSuccess)
            return new StoredStack(result.Stack, null);

        string reason = $"{result.Error!.Code}: {result.Error.Message}";
        _logger.LogWarning("Output.json layerStack is not valid ({Reason}).", reason);
        return new StoredStack(null, reason);
    }

    // I152: once the write starts, it is not cancelled, so memory and disk cannot diverge on cancel.
    // The caller checks the token before this call. Returns null on success, else the failure text. A failed write rolls memory back.
    private async Task<string?> TrySaveAsync(LayerStackDefinition before, LayerStackDefinition after)
    {
        LayerStackDocument? previousDocument = _sharedConfig.Output.LayerStack;
        PrunePlan plan = PrunePlan.Empty;
        try
        {
            _sharedConfig.UpdateOutput(output =>
            {
                plan = PrunePlan.Build(output, RemovedIds(before, after)); // No mutation yet.
                output.LayerStack = LayerStackDocument.FromDefinition(after);
                plan.Apply();
            });

            ConfigSaveResult saved = await _sharedConfig.TrySaveAsync(CancellationToken.None).ConfigureAwait(false);
            if (saved.OutputFailed)
                return RollBack(previousDocument, plan, null);

            return null;
        }
        catch (Exception ex)
        {
            return RollBack(previousDocument, plan, ex);
        }
    }

    private string RollBack(LayerStackDocument? previousDocument, PrunePlan plan, Exception? ex)
    {
        _sharedConfig.UpdateOutput(output =>
        {
            output.LayerStack = previousDocument;
            plan.Undo();
        });

        _logger.LogWarning(ex, "Could not save the layer stack to Output.json.");
        return "Output.json could not be written. The layer settings were not changed.";
    }

    private static LayerStackDiagnostic? BuildDiagnostic(string? invalidReason, string? saveFailure) =>
        invalidReason is not null
            ? new LayerStackDiagnostic(LayerStackErrorCode.InvalidDocument, invalidReason)
            : saveFailure is not null ? new LayerStackDiagnostic(LayerStackErrorCode.IoFailed, saveFailure) : null;

    // Caller holds the gate. Queues DiagnosticChanged when the diagnostic differs from the one before.
    private void SetState(string? invalidReason, string? saveFailure)
    {
        LayerStackDiagnostic? before = Diagnostic;
        _invalidStoredReason = invalidReason;
        _saveFailure = saveFailure;
        if (before != Diagnostic)
            Enqueue(() => DiagnosticChanged?.Invoke(this, EventArgs.Empty));
    }

    private static List<LayerId> RemovedIds(LayerStackDefinition before, LayerStackDefinition after) =>
        before.VisualBottomToTop
            .Select(static layer => layer.Id)
            .Where(id => after.Find(id) is null)
            .ToList();

    private static bool SameStack(LayerStackDefinition left, LayerStackDefinition right) =>
        left.Version == right.Version
        && left.Audio == right.Audio
        && left.VisualBottomToTop.SequenceEqual(right.VisualBottomToTop)
        && left.DefaultTargets.Count == right.DefaultTargets.Count
        && left.DefaultTargets.All(pair => right.DefaultTargets.TryGetValue(pair.Key, out LayerId other) && other == pair.Value);

    private static LayerStackChangedEventArgs CreateArgs(LayerStackDefinition before, LayerStackDefinition after) =>
        new(before, after, LayerStackDiff.Compute(before, after));

    private void EnqueueChanged(LayerStackChangedEventArgs args) => Enqueue(() => RaiseChanged(args));

    private void Enqueue(Action raise)
    {
        lock (_eventLock)
            _events.Enqueue(raise);
    }

    // I154: one raiser at a time drains the queue in order. A handler that edits the stack queues its event behind the
    // current one, so no handler sees events out of edit order. A caller can return before its own event is raised when
    // another thread is draining; that thread raises it.
    private void RaiseQueued()
    {
        lock (_eventLock)
        {
            if (_raising)
                return;

            _raising = true;
        }

        while (TryDequeue(out Action? raise))
        {
            try
            {
                raise!();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "A LayerStackService event handler threw.");
            }
        }
    }

    private bool TryDequeue(out Action? raise)
    {
        lock (_eventLock)
        {
            if (_events.TryDequeue(out raise))
                return true;

            _raising = false;
            return false;
        }
    }

    // One failing handler must not skip the others, and must not fail an edit that is already saved.
    private void RaiseChanged(LayerStackChangedEventArgs args)
    {
        EventHandler<LayerStackChangedEventArgs>? handlers = Changed;
        if (handlers is null)
            return;

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((EventHandler<LayerStackChangedEventArgs>)handler)(this, args);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "A LayerStackService.Changed handler threw.");
            }
        }
    }

    private readonly record struct StoredStack(LayerStackDefinition? Stack, string? InvalidReason);

    // Removes routes and clear-group ids of removed layers in the same write (contract of Remove).
    // Build reads only. Apply swaps in new lists, so Undo restores the old lists exactly.
    private sealed class PrunePlan
    {
        private readonly List<(Action Apply, Action Undo)> _steps = [];

        public static PrunePlan Empty { get; } = new();

        public static PrunePlan Build(OutputConfig output, IReadOnlyCollection<LayerId> removed)
        {
            var plan = new PrunePlan();
            if (removed.Count == 0)
                return plan;

            foreach (OutputLookDefinition? look in output.Looks ?? [])
            {
                plan.AddLook(look, removed);
            }

            return plan;
        }

        public void Apply() => _steps.ForEach(static step => step.Apply());

        public void Undo()
        {
            for (int index = _steps.Count - 1; index >= 0; index--)
                _steps[index].Undo();
        }

        private void AddLook(OutputLookDefinition? look, IReadOnlyCollection<LayerId> removed)
        {
            foreach (OutputLookFeedRouting? routing in look?.Routes ?? [])
            {
                if (routing?.Layers is { } routes)
                {
                    List<OutputLayerRouteDefinition> kept = routes.Where(route => route is null || !IsRemoved(route.Layer, removed)).ToList();
                    _steps.Add((() => routing.Layers = kept, () => routing.Layers = routes));
                }
            }

            foreach (OutputLookClearGroupDefinition? group in look?.ClearGroups ?? [])
            {
                if (group?.Layers is { } ids)
                {
                    List<string> kept = ids.Where(text => !IsRemoved(text, removed)).ToList();
                    _steps.Add((() => group.Layers = kept, () => group.Layers = ids));
                }
            }
        }

        private static bool IsRemoved(string? text, IReadOnlyCollection<LayerId> removed) =>
            LayerId.TryNormalize(text, out LayerId id) && removed.Contains(id);
    }
}
