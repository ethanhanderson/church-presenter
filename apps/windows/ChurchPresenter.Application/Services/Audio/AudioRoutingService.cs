using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Settings;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Audio;

/// <summary><see cref="IAudioRoutingService"/> backed by <see cref="ISharedConfigService.Audio"/> (Configurations/Audio.json).</summary>
public sealed class AudioRoutingService : IAudioRoutingService
{
    private const string AudioFile = "Audio";

    private readonly ISharedConfigService _sharedConfig;
    private readonly ILogger<AudioRoutingService> _logger;

    // Loads and edits run one at a time, so each edit sees the routing the previous edit saved.
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Events are queued while the gate is held (queue order is edit order) and raised after it is released.
    private readonly Queue<Action> _events = new();
    private readonly object _eventLock = new();
    private bool _raising;

    // Mute is session state. It is never stored.
    private readonly object _muteLock = new();
    private HashSet<AudioOutputId> _muted = [];

    private volatile AudioRoutingDefinition _current = AudioRoutingDefinition.CreateDefault();
    private volatile string? _diagnostic;

    /// <summary>Requires: all arguments are not null. Ensures: <see cref="Current"/> is the default until <see cref="LoadAsync"/>.</summary>
    public AudioRoutingService(ISharedConfigService sharedConfig, ILogger<AudioRoutingService> logger)
    {
        _sharedConfig = sharedConfig ?? throw new ArgumentNullException(nameof(sharedConfig));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public AudioRoutingDefinition Current => _current;

    /// <inheritdoc />
    public string? Diagnostic => _diagnostic;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public async Task LoadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await LoadLockedAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        RaiseQueued();
    }

    /// <inheritdoc />
    public async Task<AudioRoutingResult> ApplyEditAsync(Func<AudioRoutingDefinition, AudioRoutingResult> edit, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(edit);

        AudioRoutingResult result;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            result = await ApplyLockedAsync(edit, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        // Handlers run after the gate is released, so a handler can call ApplyEditAsync.
        RaiseQueued();
        return result;
    }

    /// <inheritdoc />
    public bool IsMuted(AudioOutputId output)
    {
        lock (_muteLock)
            return _muted.Contains(output);
    }

    /// <inheritdoc />
    public void SetMuted(AudioOutputId output, bool muted)
    {
        bool changed;
        lock (_muteLock)
        {
            // An unknown output is ignored, so the set never holds an id that has no output.
            changed = _current.Find(output) is not null && (muted ? _muted.Add(output) : _muted.Remove(output));
        }

        if (!changed)
            return;

        Enqueue(RaiseChanged);
        RaiseQueued();
    }

    /// <inheritdoc />
    public ResolvedAudioRoute Resolve(LayerId layer)
    {
        HashSet<AudioOutputId> muted;
        lock (_muteLock)
            muted = [.. _muted];

        return AudioRouteResolver.Resolve(_current, muted, layer);
    }

    // Caller holds the gate.
    private async Task LoadLockedAsync()
    {
        AudioRoutingDocument stored = _sharedConfig.Audio;
        if (_sharedConfig.AudioLoadError is { } loadError)
        {
            // A broken file is kept for the operator to repair: no migration, no save, edits refused.
            _diagnostic = $"{AudioRoutingErrorCode.InvalidDocument}: {loadError}";
            _logger.LogWarning("Audio.json could not be read ({Reason}). The default routing is in use.", loadError);
            Publish(AudioRoutingDefinition.CreateDefault());
            return;
        }

        if (stored.Version == 0)
        {
            await MigrateLockedAsync().ConfigureAwait(false);
            return;
        }

        AudioRoutingResult result = AudioRoutingDocument.ToDefinition(stored);
        if (!result.IsSuccess)
        {
            // Keep the file: the operator can still repair it. Edits are refused while the diagnostic is set.
            _diagnostic = $"{result.Error!.Code}: {result.Error.Message}";
            _logger.LogWarning("Audio.json is not valid ({Reason}). The default routing is in use.", _diagnostic);
            Publish(AudioRoutingDefinition.CreateDefault());
            return;
        }

        _diagnostic = null;
        Publish(result.Routing!);
        if (_sharedConfig.Output.LayerStack?.LegacyAudioEnabled is not null)
            await SaveMigrationAsync(result.Routing!, restoreOnFailure: false).ConfigureAwait(false);
    }

    // No Audio.json was loaded: build the routing from the old layer-stack field and save once (I161).
    private async Task MigrateLockedAsync()
    {
        bool audioWasOff = _sharedConfig.Output.LayerStack?.LegacyAudioEnabled == false;
        AudioRoutingDefinition defaults = AudioRoutingDefinition.CreateDefault();
        AudioRoutingDefinition routing = audioWasOff
            ? AudioRoutingDefinition.TryCreate(defaults.Version, defaults.Outputs, null, defaults.LayerRoutes).Routing!
            : defaults;

        _diagnostic = null;
        Publish(routing);
        await SaveMigrationAsync(routing, restoreOnFailure: true).ConfigureAwait(false);
    }

    // Writes Audio.json and clears the old field in the same save. A failed Audio.json write puts the old state back,
    // so the next start tries the migration again.
    private async Task SaveMigrationAsync(AudioRoutingDefinition routing, bool restoreOnFailure)
    {
        // A save rewrites Output.json too. When Output.json did not load, that save would replace it with defaults (I152),
        // so the migration stays in memory and runs again at the next start.
        if (_sharedConfig.OutputLoadError is not null)
        {
            _logger.LogWarning("Output.json did not load, so the audio routing migration is not saved.");
            return;
        }

        AudioRoutingDocument previous = _sharedConfig.Audio;
        bool? legacy = _sharedConfig.Output.LayerStack?.LegacyAudioEnabled;
        try
        {
            _sharedConfig.UpdateAudio(AudioRoutingDocument.FromDefinition(routing));
            _sharedConfig.UpdateOutput(static output =>
            {
                if (output.LayerStack is not null)
                    output.LayerStack.LegacyAudioEnabled = null;
            });

            ConfigSaveResult saved = await _sharedConfig.TrySaveAsync(CancellationToken.None).ConfigureAwait(false);
            if (!saved.FailedFiles.Contains(AudioFile, StringComparer.Ordinal))
                return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not save the audio routing migration.");
        }

        _logger.LogWarning("Audio.json could not be written during migration.");
        if (!restoreOnFailure)
            return;

        _sharedConfig.UpdateAudio(previous);
        _sharedConfig.UpdateOutput(output =>
        {
            if (output.LayerStack is not null)
                output.LayerStack.LegacyAudioEnabled = legacy;
        });
    }

    private async Task<AudioRoutingResult> ApplyLockedAsync(Func<AudioRoutingDefinition, AudioRoutingResult> edit, CancellationToken ct)
    {
        if (_diagnostic is { } reason)
        {
            return AudioRoutingResult.Fail(
                AudioRoutingErrorCode.InvalidDocument,
                "The stored Audio.json is invalid and edits are refused until it is fixed and reloaded: " + reason);
        }

        AudioRoutingResult result = edit(_current);
        if (!result.IsSuccess)
            return result;

        ct.ThrowIfCancellationRequested();
        string? failure = await TrySaveAsync(result.Routing!).ConfigureAwait(false);
        if (failure is not null)
            return AudioRoutingResult.Fail(AudioRoutingErrorCode.IoFailed, failure);

        Publish(result.Routing!);
        return result;
    }

    // Once the write starts it is not cancelled, so memory and disk cannot diverge. Returns null on success, else the failure text.
    private async Task<string?> TrySaveAsync(AudioRoutingDefinition after)
    {
        AudioRoutingDocument previous = _sharedConfig.Audio;
        try
        {
            _sharedConfig.UpdateAudio(AudioRoutingDocument.FromDefinition(after));
            ConfigSaveResult saved = await _sharedConfig.TrySaveAsync(CancellationToken.None).ConfigureAwait(false);
            if (!saved.FailedFiles.Contains(AudioFile, StringComparer.Ordinal))
                return null;

            return RollBack(previous, null);
        }
        catch (Exception ex)
        {
            return RollBack(previous, ex);
        }
    }

    private string RollBack(AudioRoutingDocument previous, Exception? ex)
    {
        _sharedConfig.UpdateAudio(previous);
        _logger.LogWarning(ex, "Could not save the audio routing to Audio.json.");
        return "Audio.json could not be written. The audio routing was not changed.";
    }

    // Caller holds the gate. Replaces Current, drops mutes of removed outputs, and queues Changed when anything differs.
    private void Publish(AudioRoutingDefinition next)
    {
        bool changed;
        lock (_muteLock)
        {
            changed = !Same(_current, next);
            _current = next;
            changed |= _muted.RemoveWhere(id => next.Find(id) is null) > 0;
        }

        if (changed)
            Enqueue(RaiseChanged);
    }

    private static bool Same(AudioRoutingDefinition left, AudioRoutingDefinition right) =>
        left.Version == right.Version
        && left.AudioBin == right.AudioBin
        && left.Outputs.SequenceEqual(right.Outputs)
        && left.LayerRoutes.Count == right.LayerRoutes.Count
        && left.LayerRoutes.All(pair => right.LayerRoutes.TryGetValue(pair.Key, out AudioOutputId? other) && other == pair.Value);

    private void Enqueue(Action raise)
    {
        lock (_eventLock)
            _events.Enqueue(raise);
    }

    // One raiser at a time drains the queue in order, so no handler sees events out of edit order.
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
                _logger.LogError(ex, "An AudioRoutingService event handler threw.");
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
    private void RaiseChanged()
    {
        EventHandler? handlers = Changed;
        if (handlers is null)
            return;

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            try
            {
                ((EventHandler)handler)(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An AudioRoutingService.Changed handler threw.");
            }
        }
    }
}
