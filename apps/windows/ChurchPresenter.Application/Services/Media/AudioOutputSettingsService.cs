using ChurchPresenter.Backend.Audio;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.Services.Media;

/// <summary>
/// The chosen devices. <see cref="OutputDevices"/> maps an audio output id to a Windows render device id; a missing key or
/// a null value means the Windows default device.
/// </summary>
public sealed record AudioOutputSelection(IReadOnlyDictionary<AudioOutputId, string?> OutputDevices, string? InspectorDeviceId)
{
    /// <summary>The selection before anything is loaded: every output and the inspector on the Windows default.</summary>
    public static AudioOutputSelection Empty { get; } = new(new Dictionary<AudioOutputId, string?>(), null);

    /// <summary>Ensures: the device id of <paramref name="output"/>, or null (Windows default) when it has none.</summary>
    public string? DeviceFor(AudioOutputId output) => OutputDevices.TryGetValue(output, out string? id) ? id : null;
}

/// <summary>
/// Machine-local device choice for each audio output and for the operator inspector (I144, I161). The portable routing
/// (outputs, volumes, routes) is <c>IAudioRoutingService</c>; this service holds only device ids.
/// </summary>
public interface IAudioOutputSettingsService
{
    /// <summary>Ensures: the last loaded or saved selection; never null; <see cref="AudioOutputSelection.Empty"/> before <see cref="LoadAsync"/>.</summary>
    AudioOutputSelection Current { get; }

    /// <summary>Ensures: raised after a successful save of a changed selection, never before; not raised by <see cref="LoadAsync"/>.</summary>
    event EventHandler? Changed;

    /// <summary>
    /// Requires: <paramref name="ct"/> is the caller's cancellation token.
    /// Ensures: <see cref="Current"/> matches MachineState/DeviceBindings.json; a missing file gives the Windows default for all.
    /// Ensures: an old <c>mainAudioOutputDeviceId</c> moves once into <c>audioOutputDevices["main"]</c> (unless that key is set),
    /// the old field is cleared, and the file is saved (one-time migration). Keys that are not valid output ids are ignored.
    /// </summary>
    Task LoadAsync(CancellationToken ct);

    /// <summary>
    /// Requires: <paramref name="deviceId"/> is a Windows render device id, or null for the Windows default.
    /// Ensures: stores the id for <paramref name="output"/> in DeviceBindings only (I144); a device that is no longer present is
    /// kept, not cleared. A null id removes the key. Raises <see cref="Changed"/> after the save succeeds. A Look change never calls this (I101).
    /// </summary>
    Task SetOutputDeviceAsync(AudioOutputId output, string? deviceId, CancellationToken ct);

    /// <summary>
    /// Requires: <paramref name="deviceId"/> is a Windows render device id, or null for the Windows default.
    /// Ensures: as <see cref="SetOutputDeviceAsync"/>, for the inspector device. Gap: C728 (applied only where an inspector player exists).
    /// </summary>
    Task SetInspectorDeviceAsync(string? deviceId, CancellationToken ct);
}

/// <summary><see cref="IAudioOutputSettingsService"/> backed by <see cref="IMachineStateService"/> (DeviceBindings.json only).</summary>
public sealed class AudioOutputSettingsService : IAudioOutputSettingsService
{
    private readonly IMachineStateService _machineState;

    // One writer at a time: each save writes the whole machine state, so overlapping saves could interleave.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile AudioOutputSelection _current = AudioOutputSelection.Empty;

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
            if (_machineState.DeviceBindings.LegacyMainAudioOutputDeviceId is not null)
            {
                MigrateLegacyMain();
                await _machineState.SaveAsync(ct).ConfigureAwait(false);
            }

            _current = ReadSelection(_machineState.DeviceBindings);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public Task SetOutputDeviceAsync(AudioOutputId output, string? deviceId, CancellationToken ct) =>
        SetAsync(
            selection => selection with { OutputDevices = WithDevice(selection.OutputDevices, output, deviceId) },
            bindings => SetDeviceKey(bindings, output, deviceId),
            ct);

    /// <inheritdoc />
    public Task SetInspectorDeviceAsync(string? deviceId, CancellationToken ct) =>
        SetAsync(
            selection => selection with { InspectorDeviceId = deviceId },
            bindings => bindings.InspectorAudioOutputDeviceId = deviceId,
            ct);

    // The old Main field moves once into audioOutputDevices["main"], unless that key is already set. It is never written again.
    private void MigrateLegacyMain() =>
        _machineState.UpdateDeviceBindings(bindings =>
        {
            string main = AudioOutputId.MainValue;
            bool hasMain = bindings.AudioOutputDevices.TryGetValue(main, out string? existing) && existing is not null;
            if (!hasMain && !string.IsNullOrEmpty(bindings.LegacyMainAudioOutputDeviceId))
                bindings.AudioOutputDevices[main] = bindings.LegacyMainAudioOutputDeviceId;

            bindings.LegacyMainAudioOutputDeviceId = null;
        });

    // Keys that are not valid output ids, and null values, are ignored.
    private static AudioOutputSelection ReadSelection(DeviceBindingsState bindings)
    {
        var devices = new Dictionary<AudioOutputId, string?>();
        foreach ((string key, string? value) in bindings.AudioOutputDevices)
        {
            if (value is not null && AudioOutputId.TryNormalize(key, out AudioOutputId id))
                devices[id] = value;
        }

        return new AudioOutputSelection(devices, bindings.InspectorAudioOutputDeviceId);
    }

    private static Dictionary<AudioOutputId, string?> WithDevice(IReadOnlyDictionary<AudioOutputId, string?> devices, AudioOutputId output, string? deviceId)
    {
        var next = new Dictionary<AudioOutputId, string?>(devices);
        if (deviceId is null)
            next.Remove(output);
        else
            next[output] = deviceId;

        return next;
    }

    // A null id removes the key, which means the Windows default. Other keys in the file stay as they are.
    private static void SetDeviceKey(DeviceBindingsState bindings, AudioOutputId output, string? deviceId)
    {
        if (deviceId is null)
            bindings.AudioOutputDevices.Remove(output.Value);
        else
            bindings.AudioOutputDevices[output.Value] = deviceId;
    }

    // Both setters share this path so the ids are written to DeviceBindings only and Changed fires after the save.
    private async Task SetAsync(Func<AudioOutputSelection, AudioOutputSelection> change, Action<DeviceBindingsState> write, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Apply the change to the latest selection inside the gate: a queued call must not undo a newer change.
            AudioOutputSelection next = change(_current);
            if (SameSelection(next, _current))
                return;

            _machineState.UpdateDeviceBindings(write);
            await _machineState.SaveAsync(ct).ConfigureAwait(false);
            _current = next;
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static bool SameSelection(AudioOutputSelection left, AudioOutputSelection right) =>
        left.InspectorDeviceId == right.InspectorDeviceId
        && left.OutputDevices.Count == right.OutputDevices.Count
        && left.OutputDevices.All(pair => right.OutputDevices.TryGetValue(pair.Key, out string? other) && other == pair.Value);
}
