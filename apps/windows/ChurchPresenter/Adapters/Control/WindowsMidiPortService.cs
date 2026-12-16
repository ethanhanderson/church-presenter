using ChurchPresenter.Services.Automation;

using Microsoft.Extensions.Logging;

using MacroMidiMessageType = ChurchPresenter.Services.Automation.Macros.MidiMessageType;

namespace ChurchPresenter.Adapters.Control;

/// <summary>
/// The host <see cref="IMidiPortService"/>. At construction it starts one background task that gathers <see cref="MidiPlatformFacts"/>
/// (<see cref="MidiPlatformProbe"/>), picks a backend with <see cref="MidiBackendSelector"/> (Windows MIDI Services when available, else WinRT MIDI 1.0),
/// and starts it; a MIDI Services backend that fails to start falls back to WinRT MIDI 1.0 (C819). The UI thread never waits for the probe.
/// Ensures: <see cref="Devices"/> is empty until the backend is started; <see cref="MessageReceived"/> carries Note On, Control Change, and Program Change only,
/// channel 1 to 16, off the UI thread; <see cref="SendAsync"/> checks its arguments, then returns false (no throw) for an absent device.
/// </summary>
public sealed class WindowsMidiPortService : IMidiPortService, IDisposable
{
    private const int MaxChannel = 16;
    private const int MaxData = 127;

    private readonly ILogger<WindowsMidiPortService> _logger;
    private readonly Task<IMidiBackend?> _backend;
    private volatile IMidiBackend? _started;
    private int _disposed;

    /// <summary>Starts backend selection on the thread pool.</summary>
    public WindowsMidiPortService(ILogger<WindowsMidiPortService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _backend = Task.Run(SelectAndStartAsync);
    }

    /// <inheritdoc />
    public event EventHandler<MidiInputMessage>? MessageReceived;

    /// <inheritdoc />
    public event EventHandler<string>? DeviceRemoved;

    /// <inheritdoc />
    public event EventHandler<string>? DeviceAdded;

    /// <inheritdoc />
    public event EventHandler? DevicesChanged;

    /// <summary>The backend in use, or null while selection runs or when no backend started.</summary>
    public MidiBackendKind? ActiveBackend => _started?.Kind;

    /// <inheritdoc />
    public IReadOnlyList<(string DeviceId, string Name, bool IsInput)> Devices => _started?.Devices ?? Array.Empty<(string DeviceId, string Name, bool IsInput)>();

    /// <inheritdoc />
    public Task WhenReadyAsync(CancellationToken cancellationToken = default) => _backend.WaitAsync(cancellationToken);

    /// <inheritdoc />
    public async Task OpenInputsAsync(IReadOnlyList<string> deviceIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deviceIds);
        IMidiBackend? backend = await _backend.WaitAsync(cancellationToken).ConfigureAwait(false);
        if (backend is null)
        {
            _logger.LogWarning("No MIDI backend started; MIDI inputs stay closed.");
            return;
        }

        await backend.OpenInputsAsync(deviceIds, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> SendAsync(string deviceId, MacroMidiMessageType message, int channel, int data1, int data2, CancellationToken cancellationToken = default)
    {
        CheckArguments(channel, data1, data2);
        if (string.IsNullOrWhiteSpace(deviceId))
            return false;

        IMidiBackend? backend = await _backend.WaitAsync(cancellationToken).ConfigureAwait(false);
        return backend is not null && await backend.SendAsync(deviceId, message, channel, data1, data2, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        // Keep may store the backend after this read; it checks _disposed again, and the exchange lets only one of the two dispose it.
        Interlocked.Exchange(ref _started, null)?.Dispose();
    }

    private static void CheckArguments(int channel, int data1, int data2)
    {
        if (channel is < 1 or > MaxChannel)
            throw new ArgumentOutOfRangeException(nameof(channel), channel, "The MIDI channel must be 1 to 16.");

        if (data1 is < 0 or > MaxData)
            throw new ArgumentOutOfRangeException(nameof(data1), data1, "MIDI data must be 0 to 127.");

        if (data2 is < 0 or > MaxData)
            throw new ArgumentOutOfRangeException(nameof(data2), data2, "MIDI data must be 0 to 127.");
    }

    private async Task<IMidiBackend?> SelectAndStartAsync()
    {
        // This task never faults: any failure in the probe or the selection falls back to WinRT MIDI 1.0.
        IMidiBackend? backend = await TryStartAsync(ChooseBackend).ConfigureAwait(false);
        backend ??= await TryStartAsync(() => new WinRtMidi1Backend(_logger, Deliver, OnDeviceAdded, OnDeviceRemoved)).ConfigureAwait(false);

        return Keep(backend);
    }

    private IMidiBackend ChooseBackend()
    {
        MidiPlatformFacts facts = MidiPlatformProbe.Gather(_logger);
        MidiBackendKind kind = MidiBackendSelector.Select(facts);
        _logger.LogInformation("MIDI backend {Backend} chosen (build {Build}).", kind, facts.OsBuild);
        return kind == MidiBackendKind.MidiServices ? new MidiServicesBackend(_logger, Deliver, OnDeviceAdded, OnDeviceRemoved, OnDeviceRenamed) : new WinRtMidi1Backend(_logger, Deliver, OnDeviceAdded, OnDeviceRemoved);
    }

    private IMidiBackend? Keep(IMidiBackend? backend)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            backend?.Dispose();
            return null;
        }

        _started = backend;
        if (Volatile.Read(ref _disposed) != 0)
        {
            // Dispose ran between the check above and the store; it may have read null, so the backend is disposed here.
            Interlocked.Exchange(ref _started, null)?.Dispose();
            return null;
        }

        // The first enumeration ran before the backend was visible through Devices; report the list once it is.
        if (backend is not null)
            DevicesChanged?.Invoke(this, EventArgs.Empty);

        return backend;
    }

    private async Task<IMidiBackend?> TryStartAsync(Func<IMidiBackend> create)
    {
        IMidiBackend? backend = null;
        try
        {
            backend = create();
            await backend.StartAsync(CancellationToken.None).ConfigureAwait(false);
            return backend;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "MIDI backend {Backend} did not start.", backend?.Kind.ToString() ?? "selection");
            backend?.Dispose();
            return null;
        }
    }

    private void Deliver(MidiInputMessage message) => MessageReceived?.Invoke(this, message);

    private void OnDeviceRemoved(string deviceId)
    {
        DeviceRemoved?.Invoke(this, deviceId);
        DevicesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnDeviceRenamed()
    {
        if (_started is not null)
            DevicesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnDeviceAdded(string deviceId)
    {
        // Adds during the first enumeration come before the backend is kept; Keep reports that list once.
        if (_started is null)
            return;

        DeviceAdded?.Invoke(this, deviceId);
        DevicesChanged?.Invoke(this, EventArgs.Empty);
    }
}
