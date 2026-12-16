using ChurchPresenter.Services.Automation;

using Microsoft.Extensions.Logging;

using Windows.Devices.Midi2;
using Windows.Devices.Midi2.Enumeration;

using MacroMidiMessageType = ChurchPresenter.Services.Automation.Macros.MidiMessageType;

namespace ChurchPresenter.Adapters.Control;

/// <summary>
/// Windows MIDI Services backend (<c>Windows.Devices.Midi2</c>, NuGet <c>Windows.Devices.Midi2</c> 0.99.107-preview.15 for the projection only;
/// the app uses the copy of the API in Windows, C819). One <see cref="MidiSession"/> per backend; one <see cref="MidiEndpointConnection"/> per endpoint,
/// shared by input and output. A UMP endpoint is two-way, so <see cref="Devices"/> lists each endpoint once as an input and once as an output,
/// by its endpoint device id. Standard endpoints and the two diagnostic loopback endpoints are listed.
/// Ensures: the endpoint watcher keeps <see cref="Devices"/> current; a removed endpoint closes its connection and is reported through the removal
/// callback, an added one through the add callback, and a renamed one (its new name in <see cref="Devices"/>) through the rename callback; a requested
/// input whose endpoint comes back is reopened; a connection opened for output stays open until its endpoint is removed or the backend is disposed; MIDI 1.0 and MIDI 2.0 channel voice Note On, Control Change, and Program Change are delivered
/// (<see cref="MidiUniversalPacket.ToInputMessage"/>); sends are MIDI 1.0 channel voice packets on group 0. Never throws for an absent endpoint.
/// Ensures: <see cref="Dispose"/> waits up to <see cref="DrainTimeout"/> for deliveries already running (a delivery that disposes the backend
/// itself is not waited for); after it returns, no new callback starts and the session is closed.
/// </summary>
internal sealed class MidiServicesBackend(
    ILogger logger,
    Action<MidiInputMessage> deliver,
    Action<string> added,
    Action<string> removed,
    Action renamed) : IMidiBackend
{
    private const string SessionName = "Church Presenter";
    private const MidiEndpointDeviceInformationFilters EndpointFilter =
        MidiEndpointDeviceInformationFilters.AllStandardEndpoints | MidiEndpointDeviceInformationFilters.DiagnosticLoopback;

    private static readonly TimeSpan EnumerationTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(2);

    private readonly ILogger _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly Action<MidiInputMessage> _deliver = deliver ?? throw new ArgumentNullException(nameof(deliver));
    private readonly Action<string> _added = added ?? throw new ArgumentNullException(nameof(added));
    private readonly Action<string> _removed = removed ?? throw new ArgumentNullException(nameof(removed));
    private readonly Action _renamed = renamed ?? throw new ArgumentNullException(nameof(renamed));
    private readonly object _gate = new();
    private readonly SemaphoreSlim _portLock = new(1, 1);
    private readonly TaskCompletionSource _listed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dictionary<string, string> _endpoints = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Connection> _connections = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _requested = new(StringComparer.OrdinalIgnoreCase);
    private MidiSession? _session;
    private MidiEndpointDeviceWatcher? _watcher;
    private bool _disposed;
    private int _delivering;

    [ThreadStatic]
    private static bool _deliveringOnThisThread;

    /// <summary>True: this backend is built. <see cref="MidiPlatformFacts.MidiServicesBackendPresent"/> reads it.</summary>
    public static bool IsBuilt => true;

    /// <inheritdoc />
    public MidiBackendKind Kind => MidiBackendKind.MidiServices;

    /// <inheritdoc />
    public IReadOnlyList<(string DeviceId, string Name, bool IsInput)> Devices
    {
        get
        {
            lock (_gate)
                return _endpoints.SelectMany(pair => new[] { (pair.Key, pair.Value, true), (pair.Key, pair.Value, false) }).ToList();
        }
    }

    /// <summary>
    /// Checks whether Windows MIDI Services can be used on this PC. Requires: called off the UI thread (<c>EnsureServiceAvailable</c> can start
    /// the service and take seconds). Ensures: never throws; a class that does not activate (no copy of the API in Windows) reads as types not
    /// resolved; Legacy API mode skips the service check.
    /// </summary>
    public static (bool TypesResolve, bool LegacyApiMode, bool ServiceAvailable) ProbeRuntime(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        MidiServicesApiMode mode;
        try
        {
            mode = ToMode(MidiApi.GetCurrentlySelectedApiMode());
        }
        catch (Exception exception)
        {
            logger.LogInformation("Windows MIDI Services API is not available on this PC ({Message}); using WinRT MIDI 1.0.", exception.Message);
            return (false, false, false);
        }

        LogProvider(logger);
        bool legacy = MidiBackendSelector.IsLegacyMode(mode);
        return (true, legacy, !legacy && TryEnsureService(logger));
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        MidiSession session = MidiSession.Create(SessionName);
        MidiEndpointDeviceWatcher watcher = MidiEndpointDeviceWatcher.Create(EndpointFilter);
        watcher.Added += OnAdded;
        watcher.Removed += OnRemoved;
        watcher.Updated += OnUpdated;
        watcher.EnumerationCompleted += OnListed;
        watcher.Stopped += OnListed;
        lock (_gate)
        {
            if (_disposed)
            {
                StopWatcher(watcher);
                session.Dispose();
                throw new ObjectDisposedException(nameof(MidiServicesBackend));
            }

            (_session, _watcher) = (session, watcher);
        }

        watcher.Start();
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

            StopListeningExcept(requested);
            foreach (string id in requested)
                OpenConnection(id, asInput: true);
        }
        finally
        {
            _portLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> SendAsync(string deviceId, MacroMidiMessageType message, int channel, int data1, int data2, CancellationToken cancellationToken)
    {
        uint word = MidiUniversalPacket.FromOutputMessage(message, channel, data1, data2);
        await _portLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        Connection? connection;
        try
        {
            connection = OpenConnection(deviceId, asInput: false);
        }
        finally
        {
            _portLock.Release();
        }

        return connection is not null && Send(connection, word);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        MidiSession? session;
        MidiEndpointDeviceWatcher? watcher;
        List<Connection> open;
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            (session, watcher) = (_session, _watcher);
            open = [.. _connections.Values];
            _connections.Clear();
        }

        if (watcher is not null)
            StopWatcher(watcher);

        open.ForEach(connection => Disconnect(session, connection));
        WaitForDeliveries();
        session?.Dispose();
        _listed.TrySetResult();
        _portLock.Dispose();
    }

    private static MidiServicesApiMode ToMode(MidiApiMode mode) => mode switch
    {
        MidiApiMode.FullWindowsMidiServicesMode => MidiServicesApiMode.Full,
        MidiApiMode.HybridLegacyMode => MidiServicesApiMode.HybridLegacy,
        _ => MidiServicesApiMode.Legacy,
    };

    private static void LogProvider(ILogger logger)
    {
        try
        {
            logger.LogInformation("Windows MIDI Services API: system provided = {SystemProvided}.", MidiApi.IsSystemProvided());
        }
        catch (Exception exception)
        {
            // An older runtime has no IsSystemProvided; this is information only.
            logger.LogDebug(exception, "MidiApi.IsSystemProvided is not available.");
        }
    }

    private static bool TryEnsureService(ILogger logger)
    {
        try
        {
            return MidiApi.EnsureServiceAvailable();
        }
        catch (Exception exception)
        {
            logger.LogInformation("The MIDI service did not answer ({Message}); using WinRT MIDI 1.0.", exception.Message);
            return false;
        }
    }

    private async Task WaitForListingAsync(CancellationToken cancellationToken)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task delay = Task.Delay(EnumerationTimeout, timer.Token);
        Task first = await Task.WhenAny(_listed.Task, delay).ConfigureAwait(false);
        if (first == _listed.Task)
        {
            // Stop the timer.
            await timer.CancelAsync().ConfigureAwait(false);
            return;
        }

        // The caller's cancellation is not a timeout: it ends the start, with no warning.
        cancellationToken.ThrowIfCancellationRequested();
        _logger.LogWarning("MIDI endpoint enumeration did not finish in {Timeout}; the list fills as endpoints report.", EnumerationTimeout);
    }

    /// <summary>Requires: <c>_disposed</c> set. Waits for deliveries on other threads; a delivery on this thread (a handler that disposes) is skipped.</summary>
    private void WaitForDeliveries()
    {
        int own = _deliveringOnThisThread ? 1 : 0;
        if (!SpinWait.SpinUntil(() => Volatile.Read(ref _delivering) <= own, DrainTimeout))
            _logger.LogWarning("A MIDI delivery was still running {Timeout} after Dispose started.", DrainTimeout);
    }

    private void StopWatcher(MidiEndpointDeviceWatcher watcher)
    {
        watcher.Added -= OnAdded;
        watcher.Removed -= OnRemoved;
        watcher.Updated -= OnUpdated;
        watcher.EnumerationCompleted -= OnListed;
        watcher.Stopped -= OnListed;
        try
        {
            watcher.Stop();
        }
        catch (Exception exception)
        {
            // Stop on a watcher that never started, or already stopped, throws; nothing is left to clean up.
            _logger.LogDebug(exception, "The MIDI endpoint watcher did not stop.");
        }
    }

    private void OnListed(MidiEndpointDeviceWatcher sender, object args) => _listed.TrySetResult();

    private void OnUpdated(MidiEndpointDeviceWatcher sender, MidiEndpointDeviceInformationUpdatedEventArgs args)
    {
        if (!args.IsNameUpdated)
            return;

        (string Id, string Name)? device = TryReadDevice(args);
        lock (_gate)
        {
            if (_disposed || device is null || !_endpoints.ContainsKey(device.Value.Id))
                return;

            _endpoints[device.Value.Id] = device.Value.Name;
        }

        _renamed();
    }

    private (string Id, string Name)? TryReadDevice(MidiEndpointDeviceInformationUpdatedEventArgs args)
    {
        try
        {
            MidiEndpointDeviceInformation? device = args.UpdatedDevice;
            return device is null ? null : (device.EndpointDeviceId, device.Name);
        }
        catch (Exception exception)
        {
            // The endpoint went while the update was read; its removal follows.
            _logger.LogDebug(exception, "The new name of a MIDI endpoint could not be read.");
            return null;
        }
    }

    private void OnAdded(MidiEndpointDeviceWatcher sender, MidiEndpointDeviceInformationAddedEventArgs args)
    {
        string id = args.AddedDevice.EndpointDeviceId;
        bool reopen;
        lock (_gate)
        {
            if (_disposed)
                return;

            _endpoints[id] = args.AddedDevice.Name;
            reopen = _requested.Contains(id) && !_connections.ContainsKey(id);
        }

        if (reopen)
            _ = ReopenInputAsync(id);

        _added(id);
    }

    private void OnRemoved(MidiEndpointDeviceWatcher sender, MidiEndpointDeviceInformationRemovedEventArgs args)
    {
        string id = args.RemovedDevice.EndpointDeviceId;
        Connection? connection;
        MidiSession? session;
        lock (_gate)
        {
            if (_disposed)
                return;

            _endpoints.Remove(id);
            _connections.Remove(id, out connection);
            session = _session;
        }

        if (connection is not null)
            Disconnect(session, connection);

        _removed(id);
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
                    OpenConnection(deviceId, asInput: true);
            }
            finally
            {
                _portLock.Release();
            }
        }
        catch (Exception exception)
        {
            // Includes a Dispose that raced the reopen.
            _logger.LogDebug(exception, "MIDI endpoint {DeviceId} did not reopen.", deviceId);
        }
    }

    /// <summary>Requires: <c>_portLock</c> held. Returns the open connection of a present endpoint, opening it on first use; else null.</summary>
    private Connection? OpenConnection(string deviceId, bool asInput)
    {
        Connection? existing = MarkExisting(deviceId, asInput, out MidiSession? session);
        if (existing is not null || session is null)
            return existing;

        Connection? created = TryCreate(session, deviceId);
        if (created is null)
            return null;

        created.IsInput = asInput;
        return Keep(deviceId, created) ? created : null;
    }

    private Connection? MarkExisting(string deviceId, bool asInput, out MidiSession? session)
    {
        lock (_gate)
        {
            session = _disposed || !_endpoints.ContainsKey(deviceId) ? null : _session;
            if (session is null)
            {
                _logger.LogInformation("MIDI endpoint {DeviceId} is absent; skipped.", deviceId);
                return null;
            }

            if (!_connections.TryGetValue(deviceId, out Connection? existing))
                return null;

            existing.IsInput |= asInput;
            return existing;
        }
    }

    private Connection? TryCreate(MidiSession session, string deviceId)
    {
        try
        {
            MidiEndpointConnection endpoint = session.CreateEndpointConnection(deviceId);
            var connection = new Connection(endpoint, deviceId, this);
            endpoint.MessageReceived += connection.OnMessageReceived;
            if (endpoint.Open())
                return connection;

            endpoint.MessageReceived -= connection.OnMessageReceived;
            session.DisconnectEndpointConnection(endpoint.ConnectionId);
        }
        catch (Exception exception)
        {
            _logger.LogInformation(exception, "MIDI endpoint {DeviceId} did not open.", deviceId);
        }

        return null;
    }

    private bool Keep(string deviceId, Connection connection)
    {
        MidiSession? session;
        lock (_gate)
        {
            // The endpoint may have gone, or Dispose may have run, while the connection opened.
            if (!_disposed && _endpoints.ContainsKey(deviceId) && !_connections.ContainsKey(deviceId))
            {
                _connections[deviceId] = connection;
                return true;
            }

            session = _session;
        }

        Disconnect(session, connection);
        return false;
    }

    private void StopListeningExcept(HashSet<string> keep)
    {
        lock (_gate)
        {
            // The connection stays open for sends (a send between a close and a reopen would find the device absent); it only stops delivering.
            foreach (Connection connection in _connections.Values.Where(c => c.IsInput && !keep.Contains(c.DeviceId)))
                connection.IsInput = false;
        }
    }

    private bool Send(Connection connection, uint word)
    {
        try
        {
            MidiSendMessageResults result = connection.Endpoint.SendSingleMessageWords(MidiClock.TimestampConstantSendImmediately, word);
            return MidiEndpointConnection.SendMessageSucceeded(result);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "MIDI send to {DeviceId} failed.", connection.DeviceId);
            return false;
        }
    }

    private void Disconnect(MidiSession? session, Connection connection)
    {
        try
        {
            connection.Endpoint.MessageReceived -= connection.OnMessageReceived;
            session?.DisconnectEndpointConnection(connection.Endpoint.ConnectionId);
        }
        catch (Exception exception)
        {
            // The endpoint or the session is already gone.
            _logger.LogDebug(exception, "MIDI endpoint {DeviceId} did not disconnect cleanly.", connection.DeviceId);
        }
    }

    private void Receive(Connection connection, MidiMessageReceivedEventArgs args)
    {
        try
        {
            lock (_gate)
            {
                if (_disposed || !connection.IsInput)
                    return;

                Interlocked.Increment(ref _delivering);
            }

            _deliveringOnThisThread = true;
            Deliver(connection, args);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "A MIDI message from {DeviceId} could not be read.", connection.DeviceId);
        }
    }

    private void Deliver(Connection connection, MidiMessageReceivedEventArgs args)
    {
        try
        {
            // The service raises this on its own thread and waits for the handler, so the handler only translates and hands off.
            args.FillWords(out uint word0, out uint word1, out _, out _);
            MidiInputMessage? message = MidiUniversalPacket.ToInputMessage(connection.DeviceId, word0, word1);
            if (message is not null)
                _deliver(message);
        }
        finally
        {
            _deliveringOnThisThread = false;
            Interlocked.Decrement(ref _delivering);
        }
    }

    /// <summary>One open endpoint connection. <see cref="IsInput"/> is read and written under the backend gate.</summary>
    private sealed class Connection(MidiEndpointConnection endpoint, string deviceId, MidiServicesBackend owner)
    {
        public MidiEndpointConnection Endpoint { get; } = endpoint;

        public string DeviceId { get; } = deviceId;

        public bool IsInput { get; set; }

        public void OnMessageReceived(IMidiMessageReceivedEventSource sender, MidiMessageReceivedEventArgs args) => owner.Receive(this, args);
    }
}
