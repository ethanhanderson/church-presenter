using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.Services.Media;

/// <summary>The chosen output devices. A null id means the Windows default device.</summary>
public sealed record AudioOutputSelection(string? MainDeviceId, string? InspectorDeviceId);

/// <summary>
/// Machine-local audio output choice for the Main output and the operator inspector (I144).
///
/// </summary>
public interface IAudioOutputSettingsService
{
    /// <summary>Ensures: the last loaded or saved selection; never null; both ids are null before <see cref="LoadAsync"/>.</summary>
    AudioOutputSelection Current { get; }

    /// <summary>Ensures: raised after a successful save of a changed selection, never before; not raised by <see cref="LoadAsync"/>.</summary>
    event EventHandler? Changed;

    /// <summary>
    /// Requires: <paramref name="ct"/> is the caller's cancellation token.
    /// Ensures: <see cref="Current"/> matches MachineState/DeviceBindings.json; a missing file gives the Windows default for both.
    /// </summary>
    Task LoadAsync(CancellationToken ct);

    /// <summary>
    /// Requires: <paramref name="deviceId"/> is a Windows render device id, or null for the Windows default.
    /// Ensures: stores the id in DeviceBindings only (I144); a device that is no longer present is kept, not cleared.
    /// Ensures: raises <see cref="Changed"/> after the save succeeds. A Look change never calls this (I101).
    /// </summary>
    Task SetMainDeviceAsync(string? deviceId, CancellationToken ct);

    /// <summary>
    /// Requires: <paramref name="deviceId"/> is a Windows render device id, or null for the Windows default.
    /// Ensures: as <see cref="SetMainDeviceAsync"/>, for the inspector device. Gap: C728 (applied only where an inspector player exists).
    /// </summary>
    Task SetInspectorDeviceAsync(string? deviceId, CancellationToken ct);
}

/// <summary><see cref="IAudioOutputSettingsService"/> backed by <see cref="IMachineStateService"/> (DeviceBindings.json only).</summary>
public sealed class AudioOutputSettingsService : IAudioOutputSettingsService
{
    private readonly IMachineStateService _machineState;
    // One writer at a time: each save writes the whole machine state, so overlapping saves could interleave.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private AudioOutputSelection _current = new(null, null);

    /// <summary>Requires: <paramref name="machineState"/> is not null.</summary>
    public AudioOutputSettingsService(IMachineStateService machineState)
    {
        _machineState = machineState ?? throw new ArgumentNullException(nameof(machineState));
    }

    /// <inheritdoc />
    public AudioOutputSelection Current => _current;

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public async Task LoadAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _machineState.LoadAsync(ct).ConfigureAwait(false);
            _current = new AudioOutputSelection(
                _machineState.DeviceBindings.MainAudioOutputDeviceId,
                _machineState.DeviceBindings.InspectorAudioOutputDeviceId);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public Task SetMainDeviceAsync(string? deviceId, CancellationToken ct) =>
        SetAsync(c => c with { MainDeviceId = deviceId }, ct);

    /// <inheritdoc />
    public Task SetInspectorDeviceAsync(string? deviceId, CancellationToken ct) =>
        SetAsync(c => c with { InspectorDeviceId = deviceId }, ct);

    // Both setters share this path so the ids are written to DeviceBindings only and Changed fires after the save.
    private async Task SetAsync(Func<AudioOutputSelection, AudioOutputSelection> change, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Apply the change to the latest selection inside the gate: a queued call must not undo a newer change to the other id.
            AudioOutputSelection next = change(_current);
            if (next == _current)
                return;

            _machineState.UpdateDeviceBindings(b =>
            {
                b.MainAudioOutputDeviceId = next.MainDeviceId;
                b.InspectorAudioOutputDeviceId = next.InspectorDeviceId;
            });
            await _machineState.SaveAsync(ct).ConfigureAwait(false);
            _current = next;
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
