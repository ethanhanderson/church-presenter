using ChurchPresenter.Services.Automation;

using Microsoft.Extensions.Logging;

using Windows.Devices.Enumeration;
using Windows.Devices.Midi;
using Windows.Foundation;

using MacroMidiMessageType = ChurchPresenter.Services.Automation.Macros.MidiMessageType;

namespace ChurchPresenter.Adapters.Control;

/// <summary>
/// WinRT MIDI 1.0 backend (<c>Windows.Devices.Midi</c>, in the host's Windows TFM; no package). The fallback on every PC (C819).
/// Ensures: two device watchers (<c>MidiInPort.GetDeviceSelector()</c>, <c>MidiOutPort.GetDeviceSelector()</c>) keep <see cref="Devices"/> current;
/// a removed device closes its open port and is reported through the removal callback; a requested input whose device comes back is reopened;
/// WinRT channels 0 to 15 map to 1 to 16; only Note On and Control Change are delivered; nothing here throws for an absent device.
/// Ensures: after <see cref="Dispose"/>, no callback runs and no port stays open.
/// </summary>
internal sealed class WinRtMidi1Backend(ILogger logger, Action<MidiInputMessage> deliver, Action<string> added, Action<string> removed) : IMidiBackend
{
    private static readonly TimeSpan EnumerationTimeout = TimeSpan.FromSeconds(5);

    private readonly ILogger _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly Action<MidiInputMessage> _deliver = deliver ?? throw new ArgumentNullException(nameof(deliver));
    private readonly Action<string> _added = added ?? throw new ArgumentNullException(nameof(added));
    private readonly Action<string> _removed = removed ?? throw new ArgumentNullException(nameof(removed));
    private readonly object _gate = new();
    private readonly SemaphoreSlim _portLock = new(1, 1);
    private readonly TaskCompletionSource _inputsListed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _outputsListed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dictionary<string, (string Name, bool IsInput)> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MidiInPort> _inputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IMidiOutPort> _outputs = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _requested = new(StringComparer.OrdinalIgnoreCase);
    private DeviceWatcher? _inputWatcher;
    private DeviceWatcher? _outputWatcher;
    private bool _disposed;

    /// <inheritdoc />
    public MidiBackendKind Kind => MidiBackendKind.WinRtMidi1;

    /// <inheritdoc />
    public IReadOnlyList<(string DeviceId, string Name, bool IsInput)> Devices
    {
        get
        {
            lock (_gate)
                return _devices.Select(pair => (pair.Key, pair.Value.Name, pair.Value.IsInput)).ToList();
        }
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        DeviceWatcher inputs = DeviceInformation.CreateWatcher(MidiInPort.GetDeviceSelector());
        DeviceWatcher outputs = DeviceInformation.CreateWatcher(MidiOutPort.GetDeviceSelector());
        Subscribe(inputs, OnInputAdded, OnInputsListed);
        Subscribe(outputs, OnOutputAdded, OnOutputsListed);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            (_inputWatcher, _outputWatcher) = (inputs, outputs);
        }

        inputs.Start();
        outputs.Start();
        await WaitForListingAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task OpenInputsAsync(IReadOnlyList<string> deviceIds, CancellationToken cancellationToken)
    {
        await _portLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var requested = new HashSet<string>(deviceIds.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.OrdinalIgnoreCase);
            lock (_gate)
                _requested = requested;

            CloseInputsNotIn(requested);
            foreach (string id in requested)
                await OpenInputCoreAsync(id).ConfigureAwait(false);
        }
        finally
        {
            _portLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> SendAsync(string deviceId, MacroMidiMessageType message, int channel, int data1, int data2, CancellationToken cancellationToken)
    {
        IMidiOutPort? port = await GetOutputAsync(deviceId, cancellationToken).ConfigureAwait(false);
        if (port is null)
            return false;

        try
        {
            port.SendMessage(CreateMessage(message, (byte)(channel - 1), (byte)data1, (byte)data2));
            return true;
        }
        catch (Exception exception) when (exception is not ArgumentOutOfRangeException)
        {
            // A send on a port whose device went away fails; drop this port so the next send opens a new one.
            _logger.LogWarning(exception, "MIDI send to {DeviceId} failed.", deviceId);
            DropOutput(deviceId, port);
            return false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        DeviceWatcher? inputs;
        DeviceWatcher? outputs;
        List<MidiInPort> openInputs;
        List<IMidiOutPort> openOutputs;
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            (inputs, outputs) = (_inputWatcher, _outputWatcher);
            openInputs = [.. _inputs.Values];
            openOutputs = [.. _outputs.Values];
            _inputs.Clear();
            _outputs.Clear();
        }

        Unsubscribe(inputs, OnInputAdded, OnInputsListed);
        Unsubscribe(outputs, OnOutputAdded, OnOutputsListed);
        openInputs.ForEach(ClosePort);
        openOutputs.ForEach(port => port.Dispose());
        _inputsListed.TrySetResult();
        _outputsListed.TrySetResult();
        _portLock.Dispose();
    }

    private static IMidiMessage CreateMessage(MacroMidiMessageType message, byte channel, byte data1, byte data2) => message switch
    {
        MacroMidiMessageType.NoteOn => new MidiNoteOnMessage(channel, data1, data2),
        MacroMidiMessageType.NoteOff => new MidiNoteOffMessage(channel, data1, data2),
        MacroMidiMessageType.ControlChange => new MidiControlChangeMessage(channel, data1, data2),
        MacroMidiMessageType.ProgramChange => new MidiProgramChangeMessage(channel, data1),
        _ => throw new ArgumentOutOfRangeException(nameof(message), message, "Unknown MIDI message type."),
    };

    private static MidiInputMessage? Translate(string deviceId, IMidiMessage message) => message switch
    {
        MidiNoteOnMessage on => new MidiInputMessage(deviceId, MidiInputKind.NoteOn, on.Channel + 1, on.Note, on.Velocity),
        MidiControlChangeMessage change => new MidiInputMessage(deviceId, MidiInputKind.ControlChange, change.Channel + 1, change.Controller, change.ControlValue),
        MidiProgramChangeMessage program => new MidiInputMessage(deviceId, MidiInputKind.ProgramChange, program.Channel + 1, program.Program, 0),
        _ => null,
    };

    private void Subscribe(DeviceWatcher watcher, TypedEventHandler<DeviceWatcher, DeviceInformation> added, TypedEventHandler<DeviceWatcher, object> listed)
    {
        watcher.Added += added;
        watcher.Removed += OnWatcherRemoved;
        watcher.Updated += OnWatcherUpdated;
        watcher.EnumerationCompleted += listed;
        watcher.Stopped += listed;
    }

    private void Unsubscribe(DeviceWatcher? watcher, TypedEventHandler<DeviceWatcher, DeviceInformation> added, TypedEventHandler<DeviceWatcher, object> listed)
    {
        if (watcher is null)
            return;

        watcher.Added -= added;
        watcher.Removed -= OnWatcherRemoved;
        watcher.Updated -= OnWatcherUpdated;
        watcher.EnumerationCompleted -= listed;
        watcher.Stopped -= listed;
        if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            watcher.Stop();
    }

    private async Task WaitForListingAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task listed = Task.WhenAll(_inputsListed.Task, _outputsListed.Task);
        Task delay = Task.Delay(EnumerationTimeout, timeout.Token);
        Task first = await Task.WhenAny(listed, delay).ConfigureAwait(false);

        // Stop the timer when the listing finished first.
        await timeout.CancelAsync().ConfigureAwait(false);
        if (first != listed)
            _logger.LogWarning("MIDI device enumeration did not finish in {Timeout}; the list fills as devices report.", EnumerationTimeout);
    }

    private void OnInputsListed(DeviceWatcher sender, object args) => _inputsListed.TrySetResult();

    private void OnOutputsListed(DeviceWatcher sender, object args) => _outputsListed.TrySetResult();

    private void OnInputAdded(DeviceWatcher sender, DeviceInformation device) => OnAdded(device, isInput: true);

    private void OnOutputAdded(DeviceWatcher sender, DeviceInformation device) => OnAdded(device, isInput: false);

    private void OnWatcherRemoved(DeviceWatcher sender, DeviceInformationUpdate update) => OnRemoved(update.Id);

    private void OnWatcherUpdated(DeviceWatcher sender, DeviceInformationUpdate update)
    {
        // Subscribed because a DeviceWatcher raises Removed only when Added, Removed, and Updated all have handlers.
    }

    private void OnAdded(DeviceInformation device, bool isInput)
    {
        bool reopen;
        lock (_gate)
        {
            if (_disposed)
                return;

            _devices[device.Id] = (device.Name, isInput);
            reopen = isInput && _requested.Contains(device.Id) && !_inputs.ContainsKey(device.Id);
        }

        if (reopen)
            _ = ReopenInputAsync(device.Id);

        _added(device.Id);
    }

    private void OnRemoved(string deviceId)
    {
        MidiInPort? input;
        lock (_gate)
        {
            if (_disposed)
                return;

            _devices.Remove(deviceId);
            _inputs.Remove(deviceId, out input);
        }

        if (input is not null)
            ClosePort(input);

        DropOutput(deviceId, expected: null);
        _removed(deviceId);
    }

    private async Task ReopenInputAsync(string deviceId)
    {
        try
        {
            await _portLock.WaitAsync().ConfigureAwait(false);
            try
            {
                bool wanted;
                lock (_gate)
                    wanted = !_disposed && _requested.Contains(deviceId);

                if (wanted)
                    await OpenInputCoreAsync(deviceId).ConfigureAwait(false);
            }
            finally
            {
                _portLock.Release();
            }
        }
        catch (Exception exception)
        {
            // Includes a Dispose that raced the reopen.
            _logger.LogDebug(exception, "MIDI input {DeviceId} did not reopen.", deviceId);
        }
    }

    private async Task OpenInputCoreAsync(string deviceId)
    {
        lock (_gate)
        {
            if (_disposed || _inputs.ContainsKey(deviceId))
                return;

            if (!_devices.ContainsKey(deviceId))
            {
                _logger.LogInformation("MIDI input {DeviceId} is absent; skipped.", deviceId);
                return;
            }
        }

        MidiInPort? port = await TryOpenInputAsync(deviceId).ConfigureAwait(false);
        if (port is null)
        {
            _logger.LogInformation("MIDI input {DeviceId} did not open; skipped.", deviceId);
            return;
        }

        if (!TryKeepInput(deviceId, port))
            port.Dispose();
    }

    private bool TryKeepInput(string deviceId, MidiInPort port)
    {
        lock (_gate)
        {
            // The device may have gone, or Dispose may have run, while the port opened.
            if (_disposed || !_devices.ContainsKey(deviceId) || _inputs.ContainsKey(deviceId))
                return false;

            port.MessageReceived += OnMessageReceived;
            _inputs[deviceId] = port;
            return true;
        }
    }

    private static async Task<MidiInPort?> TryOpenInputAsync(string deviceId)
    {
        try
        {
            return await MidiInPort.FromIdAsync(deviceId).AsTask().ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<IMidiOutPort?> GetOutputAsync(string deviceId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_disposed || !IsPresentOutput(deviceId))
                return null;

            if (_outputs.TryGetValue(deviceId, out IMidiOutPort? open))
                return open;
        }

        IMidiOutPort? port = await TryOpenOutputAsync(deviceId, cancellationToken).ConfigureAwait(false);
        return port is null ? null : KeepOutput(deviceId, port);
    }

    private bool IsPresentOutput(string deviceId) =>
        _devices.TryGetValue(deviceId, out (string Name, bool IsInput) device) && !device.IsInput;

    private IMidiOutPort? KeepOutput(string deviceId, IMidiOutPort port)
    {
        lock (_gate)
        {
            if (_disposed || !IsPresentOutput(deviceId))
            {
                port.Dispose();
                return null;
            }

            if (_outputs.TryGetValue(deviceId, out IMidiOutPort? existing))
            {
                // Two first sends raced; keep one port.
                port.Dispose();
                return existing;
            }

            _outputs[deviceId] = port;
            return port;
        }
    }

    private static async Task<IMidiOutPort?> TryOpenOutputAsync(string deviceId, CancellationToken cancellationToken)
    {
        try
        {
            return await MidiOutPort.FromIdAsync(deviceId).AsTask(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Removes and disposes the stored output. With <paramref name="expected"/>, only when the stored port is that same instance.</summary>
    private void DropOutput(string deviceId, IMidiOutPort? expected)
    {
        IMidiOutPort? stored;
        lock (_gate)
        {
            if (!_outputs.TryGetValue(deviceId, out stored) || (expected is not null && !ReferenceEquals(stored, expected)))
                return;

            _outputs.Remove(deviceId);
        }

        stored.Dispose();
    }

    private void CloseInputsNotIn(HashSet<string> keep)
    {
        List<MidiInPort> closing = [];
        lock (_gate)
        {
            foreach (string id in _inputs.Keys.Where(id => !keep.Contains(id)).ToList())
            {
                closing.Add(_inputs[id]);
                _inputs.Remove(id);
            }
        }

        closing.ForEach(ClosePort);
    }

    private void ClosePort(MidiInPort port)
    {
        port.MessageReceived -= OnMessageReceived;
        port.Dispose();
    }

    private void OnMessageReceived(MidiInPort sender, MidiMessageReceivedEventArgs args)
    {
        try
        {
            lock (_gate)
            {
                if (_disposed)
                    return;
            }

            // WinRT raises this on a background thread, never the UI thread.
            MidiInputMessage? message = Translate(sender.DeviceId, args.Message);
            if (message is not null)
                _deliver(message);
        }
        catch (Exception exception)
        {
            // Reading a message from a disconnected port throws; the watcher's Removed event closes the port.
            _logger.LogDebug(exception, "A MIDI message could not be read.");
        }
    }
}
