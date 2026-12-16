using System.Diagnostics;
using System.Threading.Channels;

using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

/// <summary>How a MIDI or DMX map reads a collection order (REQ-AUT-064).</summary>
public enum ControlIndexOrder
{
    /// <summary>Use the live order of the named collection (default).</summary>
    LiveOrder,

    /// <summary>Use the order captured when the map was edited.</summary>
    SnapshotAtEdit,
}

/// <summary>
/// MIDI note map, machine-local (REQ-AUT-031, DAT-AUT-002). Shape <c>{startNote, collectionId, mode, targets}</c>. Gap: C633.
/// </summary>
/// <param name="StartNote">First note.</param>
/// <param name="CollectionId">Local playlist, prop, or macro collection id.</param>
/// <param name="Order">Index order rule.</param>
/// <param name="SnapshotTargetIds">Target ids captured at edit, used only with <see cref="ControlIndexOrder.SnapshotAtEdit"/>.</param>
public sealed record MidiIndexMap(int StartNote, string CollectionId, ControlIndexOrder Order, IReadOnlyList<string> SnapshotTargetIds);

/// <summary>DMX / Art-Net map, machine-local (REQ-AUT-032). No sACN. Folders are not addressable. Gap: C633.</summary>
/// <param name="Universe">Universe.</param>
/// <param name="BaseAddress">Base channel, 1 to 499.</param>
/// <param name="CollectionId">Collection id. Items are sequential across the flattened list.</param>
public sealed record DmxChannelMap(int Universe, int BaseAddress, string CollectionId);

/// <summary>What a hardware input addresses.</summary>
public enum ControlTargetKind
{
    /// <summary>A macro: started with <c>IMacroAutomationService.Start</c> (trigger Midi, StreamDeck, or Dmx).</summary>
    Macro,

    /// <summary>A prop: toggled through Show Controls.</summary>
    Prop,

    /// <summary>A playlist row: taken through <c>IPlaylistItemActivationService</c>.</summary>
    PlaylistItem,
}

/// <summary>A resolved hardware target, by stable id (I119).</summary>
/// <param name="Kind">Target kind.</param>
/// <param name="TargetId">Macro, prop, or playlist row id.</param>
/// <param name="ContainerId">Playlist id for a playlist row; else null.</param>
public sealed record ControlInputTarget(ControlTargetKind Kind, string TargetId, string? ContainerId = null);

/// <summary>What kind of MIDI input message a binding listens to.</summary>
public enum MidiInputKind
{
    /// <summary>Note On. Velocity 0 is a note off and never fires.</summary>
    NoteOn,

    /// <summary>Control Change. Fires on a rising edge across <see cref="MidiInputRules.ControlChangeThreshold"/>.</summary>
    ControlChange,

    /// <summary>Program Change. The number is the program (0 to 127); every message fires (no edge state).</summary>
    ProgramChange,
}

/// <summary>Fixed MIDI input rules (C809).</summary>
public static class MidiInputRules
{
    /// <summary>A Control Change fires when its value goes from below this to this or above (a rising edge); a fall below re-arms it.</summary>
    public const int ControlChangeThreshold = 64;
}

/// <summary>
/// One MIDI message received on an open input. Channel is 1 to 16; number (note or controller) and value (velocity or controller value) are 0 to 127.
/// The host adapter delivers only Note On, Control Change, and Program Change; it drops every other message type.
/// </summary>
/// <param name="DeviceId">Machine-local input device id.</param>
/// <param name="Kind">Note On, Control Change, or Program Change.</param>
/// <param name="Channel">1 to 16.</param>
/// <param name="Number">Note, controller, or program number.</param>
/// <param name="Value">Velocity or controller value; 0 for Program Change.</param>
public sealed record MidiInputMessage(string DeviceId, MidiInputKind Kind, int Channel, int Number, int Value);

/// <summary>
/// A direct MIDI-to-macro binding, machine-local (in <see cref="ControlSettings"/>, I119: the target is a macro id, never an index).
/// </summary>
/// <param name="DeviceId">Input device id; null matches every open input.</param>
/// <param name="Channel">1 to 16; null matches every channel.</param>
/// <param name="Kind">Message kind.</param>
/// <param name="Number">Note, controller, or program number, 0 to 127.</param>
/// <param name="MacroId">The macro to start.</param>
/// <param name="DeviceName">
/// Optional display name of <paramref name="DeviceId"/> when the binding was made. When that id is absent and is also an input in
/// <see cref="ControlSettings.MidiInputDeviceIds"/>, <see cref="MidiDeviceMatcher"/> opens a present input with this name in its place (C819).
/// </param>
public sealed record MidiMacroBinding(string? DeviceId, int? Channel, MidiInputKind Kind, int Number, string MacroId, string? DeviceName = null);

/// <summary>
/// Turns hardware input into a target. Hardware adapters live at the host edge (<c>Adapters/Control/</c>), raise events on a port interface, and
/// <see cref="IControlInputService"/> calls this resolver and starts the target through Application services; adapters never touch WinUI controls
/// (REQ-AUT-033, See I118). A macro target is a macro id, not a copy of its actions; a collection with <c>HardwareEnabled</c> false resolves nothing.
/// The resolver is the only holder of edge state (last value per input). Not thread-safe: <see cref="IControlInputService"/> calls it from one consumer.
/// Gap: C633, C809.
/// </summary>
public interface IControlInputResolver
{
    /// <summary>
    /// Ensures: intensity 1 is the first member of the map's collection in <c>MacroCatalogOrder.MembersOf</c> order (live order)
    /// or of <see cref="MidiIndexMap.SnapshotTargetIds"/>; a note other than <see cref="MidiIndexMap.StartNote"/>, intensity 0,
    /// or an index past the end returns null and logs a diagnostic (no-op).
    /// </summary>
    ControlInputTarget? ResolveMidi(MidiIndexMap map, int note, int intensity);

    /// <summary>
    /// Resolves one MIDI message against the direct bindings first, then the index maps (I171).
    /// Ensures: Note On with velocity above 0 is an edge every time (each press fires); Note On with velocity 0 returns null.
    /// Ensures: Control Change returns a target only when its value goes from below <see cref="MidiInputRules.ControlChangeThreshold"/> to
    /// at or above it; the last value is kept per (device, channel, controller), starting at 0; any other change returns null.
    /// Ensures: Program Change is an edge every time (each message fires; no state); it matches a ProgramChange binding by program number and
    /// never an index map.
    /// Ensures: the first binding in list order whose device (or null), channel (or null), kind, and number match gives a Macro target with its
    /// <see cref="MidiMacroBinding.MacroId"/>; an id that is not in <c>IMacroLibraryService.Current</c> still resolves (the engine rejects it with UnknownMacroId).
    /// Ensures: with no binding, a Note On is offered to each index map in list order through <see cref="ResolveMidi"/>. Never throws for any message.
    /// Ensures: a message with a channel outside 1 to 16, or a number or value outside 0 to 127, returns null and leaves the edge state unchanged.
    /// Device ids compare case-insensitively.
    /// </summary>
    ControlInputTarget? ResolveMidiMessage(MidiInputMessage message, ControlSettings settings);

    /// <summary>
    /// Requires: <c>map.BaseAddress</c> is 1 to 499.
    /// Ensures: returns the target only on a rising edge, when the channel's value goes from 0 to non-zero; any other value change
    /// (non-zero to non-zero, or to 0) returns null. The resolver keeps the last value per (universe, channel), starting at 0.
    /// Out of range returns null. A macro target starts with trigger <c>MacroTriggerKind.Dmx</c>.
    /// </summary>
    ControlInputTarget? ResolveDmx(DmxChannelMap map, int channel, byte value);

    /// <summary>
    /// Reserved for a Stream Deck plugin (option b of C820). Under the recommended option a (no plugin; keys call the remote API), nothing calls it and
    /// a Stream Deck key runs as a Remote trigger. Ensures (option b): a key down returns its bound target; key up returns null; key state comes from
    /// read models, never UIA scraping.
    /// </summary>
    ControlInputTarget? ResolveStreamDeckKey(string actionId, bool keyDown);

    /// <summary>
    /// Forgets the MIDI edge state of one input device (every channel and controller), so its next Control Change starts again from 0 (I171).
    /// <see cref="IControlInputService"/> calls it when the device is removed and when it stops listening to the device. Never throws.
    /// </summary>
    void ResetDevice(string deviceId);
}

/// <summary>
/// The <see cref="IControlInputResolver"/> implementation. Reads collection membership and order from <see cref="IMacroLibraryService.Current"/>
/// on each call, so a library edit applies to the next message. Keeps the Control Change and DMX edge state in memory for the session.
/// In DI (host <c>ControlServiceRegistration</c>).
/// </summary>
public sealed class ControlInputResolver(IMacroLibraryService library) : IControlInputResolver
{
    private const int MaxDmxChannel = 512;
    private const int MaxDmxBaseAddress = 499;
    private const int MaxMidiData = 127;

    private readonly IMacroLibraryService _library = library ?? throw new ArgumentNullException(nameof(library));
    private readonly Dictionary<(string Device, int Channel, int Controller), int> _lastControlValue = [];
    private readonly Dictionary<(int Universe, int Channel), byte> _lastDmxValue = [];

    /// <inheritdoc />
    public ControlInputTarget? ResolveMidi(MidiIndexMap map, int note, int intensity)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (note != map.StartNote || intensity <= 0)
            return NoTarget($"note {note} intensity {intensity} does not address map {map.StartNote}/{map.CollectionId}");

        IReadOnlyList<string> members = MemberIds(map.CollectionId, map.Order, map.SnapshotTargetIds);
        int index = intensity - 1;
        return index < members.Count
            ? new ControlInputTarget(ControlTargetKind.Macro, members[index])
            : NoTarget($"intensity {intensity} is past the end of collection '{map.CollectionId}' ({members.Count} members)");
    }

    /// <inheritdoc />
    public ControlInputTarget? ResolveMidiMessage(MidiInputMessage message, ControlSettings settings)
    {
        try
        {
            return message is null || settings is null ? null : Resolve(message, settings);
        }
        catch (Exception exception)
        {
            // A bad map or binding must not stop MIDI input for the session (I171: never throws).
            Trace.TraceWarning($"MIDI message did not resolve: {exception.Message}");
            return null;
        }
    }

    /// <inheritdoc />
    public ControlInputTarget? ResolveDmx(DmxChannelMap map, int channel, byte value)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (map.BaseAddress is < 1 or > MaxDmxBaseAddress)
            throw new ArgumentOutOfRangeException(nameof(map), map.BaseAddress, "The DMX base address must be 1 to 499.");

        if (channel is < 1 or > MaxDmxChannel || !DmxRose(map.Universe, channel, value))
            return null;

        int index = channel - map.BaseAddress;
        IReadOnlyList<string> members = MemberIds(map.CollectionId, ControlIndexOrder.LiveOrder, []);
        return index >= 0 && index < members.Count ? new ControlInputTarget(ControlTargetKind.Macro, members[index]) : null;
    }

    /// <inheritdoc />
    public ControlInputTarget? ResolveStreamDeckKey(string actionId, bool keyDown) =>
        throw new NotSupportedException("Reserved for C820 option b. The owner chose option a (no Stream Deck plugin), so nothing calls this.");

    /// <inheritdoc />
    public void ResetDevice(string deviceId)
    {
        string device = DeviceKey(deviceId);
        foreach (var key in _lastControlValue.Keys.Where(key => key.Device == device).ToList())
            _lastControlValue.Remove(key);
    }

    private static string DeviceKey(string? deviceId) => (deviceId ?? string.Empty).ToUpperInvariant();

    private static bool InRange(MidiInputMessage message) =>
        message.Channel is >= 1 and <= 16
        && message.Number is >= 0 and <= MaxMidiData
        && message.Value is >= 0 and <= MaxMidiData;

    private ControlInputTarget? Resolve(MidiInputMessage message, ControlSettings settings)
    {
        // The edge state changes for every valid message, bound or not, so a later binding sees the true last value.
        if (!InRange(message) || !IsEdge(message))
            return null;

        MidiMacroBinding? binding = settings.MidiBindings.FirstOrDefault(candidate => candidate is not null && Matches(candidate, message));
        if (binding is not null)
            return new ControlInputTarget(ControlTargetKind.Macro, binding.MacroId);

        return message.Kind == MidiInputKind.NoteOn ? ResolveIndexMaps(settings.MidiIndexMaps, message) : null;
    }

    private bool IsEdge(MidiInputMessage message) => message.Kind switch
    {
        MidiInputKind.NoteOn => message.Value > 0,
        MidiInputKind.ControlChange => ControlChangeRose(message),
        MidiInputKind.ProgramChange => true,
        _ => false,
    };

    private bool ControlChangeRose(MidiInputMessage message)
    {
        var key = (DeviceKey(message.DeviceId), message.Channel, message.Number);
        int last = _lastControlValue.GetValueOrDefault(key);
        _lastControlValue[key] = message.Value;
        return last < MidiInputRules.ControlChangeThreshold && message.Value >= MidiInputRules.ControlChangeThreshold;
    }

    private bool DmxRose(int universe, int channel, byte value)
    {
        var key = (universe, channel);
        byte last = _lastDmxValue.GetValueOrDefault(key);
        _lastDmxValue[key] = value;
        return last == 0 && value != 0;
    }

    private static bool Matches(MidiMacroBinding binding, MidiInputMessage message) =>
        binding.Kind == message.Kind
        && binding.Number == message.Number
        && (binding.Channel is null || binding.Channel == message.Channel)
        && (binding.DeviceId is null || string.Equals(binding.DeviceId, message.DeviceId, StringComparison.OrdinalIgnoreCase));

    private ControlInputTarget? ResolveIndexMaps(IReadOnlyList<MidiIndexMap> maps, MidiInputMessage message)
    {
        foreach (MidiIndexMap map in maps)
        {
            ControlInputTarget? target = map is null ? null : ResolveMidi(map, message.Number, message.Value);
            if (target is not null)
                return target;
        }

        return null;
    }

    private IReadOnlyList<string> MemberIds(string collectionId, ControlIndexOrder order, IReadOnlyList<string>? snapshot)
    {
        if (string.IsNullOrWhiteSpace(collectionId))
            return [];

        MacroCatalog catalog = _library.Current;
        MacroCollection? collection = catalog.Collections.FirstOrDefault(c => string.Equals(c.Id, collectionId, StringComparison.OrdinalIgnoreCase));
        if (collection is { HardwareEnabled: false })
            return [];

        return order == ControlIndexOrder.SnapshotAtEdit
            ? snapshot ?? []
            : MacroCatalogOrder.MembersOf(catalog, collectionId).Select(macro => macro.Id).ToList();
    }

    private static ControlInputTarget? NoTarget(string reason)
    {
        Trace.TraceInformation($"Hardware input resolved nothing: {reason}.");
        return null;
    }
}

/// <summary>Which MIDI backend the host adapter uses (C819).</summary>
public enum MidiBackendKind
{
    /// <summary>WinRT MIDI 1.0 (<c>Windows.Devices.Midi</c>). Present on every supported Windows build; the fallback.</summary>
    WinRtMidi1,

    /// <summary>Windows MIDI Services (<c>Windows.Devices.Midi2</c>). Windows 11 25H2 (build 26200) or later, with the service running.</summary>
    MidiServices,
}

/// <summary>
/// What the host learned about the PC before it picks a MIDI backend (C819). The host probes these off the UI thread; the service check
/// (<c>MidiApi.EnsureServiceAvailable</c>) can take seconds, so it runs only when <see cref="MidiBackendSelector.ShouldProbeService"/> is true.
/// </summary>
/// <param name="OsBuild">Windows build number (from <c>RtlGetVersion</c>).</param>
/// <param name="MidiServicesBackendPresent">The host build has a MIDI Services backend (<c>MidiServicesBackend.IsBuilt</c>).</param>
/// <param name="MidiServicesTypesResolve">The <c>Windows.Devices.Midi2</c> classes activate (checked inside try/catch; false when Windows has no copy of the API).</param>
/// <param name="LegacyApiMode">The MIDI Services runtime runs in Legacy API mode.</param>
/// <param name="ServiceAvailable">The MIDI service reported that it is available.</param>
public sealed record MidiPlatformFacts(int OsBuild, bool MidiServicesBackendPresent, bool MidiServicesTypesResolve, bool LegacyApiMode, bool ServiceAvailable);

/// <summary>The MIDI API mode a PC is set to (<c>MidiApi.GetCurrentlySelectedApiMode</c>), without the WinRT type (C819).</summary>
public enum MidiServicesApiMode
{
    /// <summary>Full Windows MIDI Services mode.</summary>
    Full,

    /// <summary>Legacy API mode: Windows MIDI Services is not in use.</summary>
    Legacy,

    /// <summary>Hybrid legacy mode.</summary>
    HybridLegacy,
}

/// <summary>The pure MIDI backend choice (C819). The host adapter gathers <see cref="MidiPlatformFacts"/>; this decides.</summary>
public static class MidiBackendSelector
{
    /// <summary>The first Windows build with Windows MIDI Services (Windows 11 25H2).</summary>
    public const int MinimumMidiServicesBuild = 26200;

    /// <summary>
    /// Ensures: true only for <see cref="MidiServicesApiMode.Legacy"/>, the mode in which Windows MIDI Services is not in use. Hybrid mode leaves
    /// the choice to the service check (<c>MidiApi.EnsureServiceAvailable</c>).
    /// </summary>
    public static bool IsLegacyMode(MidiServicesApiMode mode) => mode == MidiServicesApiMode.Legacy;

    /// <summary>Ensures: true only when the slow service check can change the result (a backend exists and the build is new enough).</summary>
    public static bool ShouldProbeService(int osBuild, bool midiServicesBackendPresent) =>
        midiServicesBackendPresent && osBuild >= MinimumMidiServicesBuild;

    /// <summary>
    /// Ensures: <see cref="MidiBackendKind.MidiServices"/> only when the backend is present, the build is at least
    /// <see cref="MinimumMidiServicesBuild"/>, the types resolve, the runtime is not in Legacy API mode, and the service is available;
    /// else <see cref="MidiBackendKind.WinRtMidi1"/>. Never throws.
    /// </summary>
    public static MidiBackendKind Select(MidiPlatformFacts facts) =>
        facts is not null
        && ShouldProbeService(facts.OsBuild, facts.MidiServicesBackendPresent)
        && facts.MidiServicesTypesResolve
        && !facts.LegacyApiMode
        && facts.ServiceAvailable
            ? MidiBackendKind.MidiServices
            : MidiBackendKind.WinRtMidi1;
}

/// <summary>
/// The MIDI port boundary. Implemented by the host (<c>Adapters/Control/WindowsMidiPortService.cs</c>), which picks a backend once at start with
/// <see cref="MidiBackendSelector"/>: Windows MIDI Services when available, else WinRT MIDI 1.0 (C819). Application targets <c>net11.0</c> without a
/// Windows TFM and cannot see either API; Application code sees only this. The host registers one <c>WindowsMidiPortService</c>.
/// Ensures: <see cref="MessageReceived"/> and <see cref="DeviceRemoved"/> are raised on a background thread, never on the UI thread; handlers must not block.
/// </summary>
public interface IMidiPortService
{
    /// <summary>Raised for each Note On and Control Change received on an open input.</summary>
    event EventHandler<MidiInputMessage>? MessageReceived;

    /// <summary>Raised with the machine-local id when an input or output device is removed from the PC.</summary>
    event EventHandler<string>? DeviceRemoved;

    /// <summary>Raised with the machine-local id when an input or output device is added to the PC after the first enumeration.</summary>
    event EventHandler<string>? DeviceAdded;

    /// <summary>
    /// Raised after <see cref="Devices"/> changes: once when the backend first lists its devices, then after each add or remove (after
    /// <see cref="DeviceAdded"/> or <see cref="DeviceRemoved"/>) and after a device name changes. Off the UI thread.
    /// </summary>
    event EventHandler? DevicesChanged;

    /// <summary>
    /// Completes when the port has chosen and started its backend (or found none), so <see cref="Devices"/> holds the first listing. Never faults;
    /// a cancelled token cancels only the wait. The default (a port with no background start) is ready at once.
    /// </summary>
    Task WhenReadyAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>Input and output devices present now, by machine-local id. Empty until the backend is chosen (<see cref="WhenReadyAsync"/>).</summary>
    IReadOnlyList<(string DeviceId, string Name, bool IsInput)> Devices { get; }

    /// <summary>
    /// Opens exactly the inputs named (closes the others). Ensures: a missing device is skipped with a diagnostic; the port remembers the
    /// requested ids, so a requested input whose device is removed and comes back is reopened by the port itself, with no new call.
    /// </summary>
    Task OpenInputsAsync(IReadOnlyList<string> deviceIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends one message. Requires: channel 1 to 16, data 0 to 127 (else <see cref="ArgumentOutOfRangeException"/>).
    /// Ensures: false (no throw) when the device is absent or cannot open; opens the output on first use and keeps it open.
    /// </summary>
    Task<bool> SendAsync(string deviceId, MidiMessageType message, int channel, int data1, int data2, CancellationToken cancellationToken = default);
}

/// <summary>
/// The one consumer of hardware input (MIDI now; DMX later). Started at launch by the host (<c>ControlSurfaceLifetime</c>).
/// </summary>
public interface IControlInputService : IDisposable
{
    /// <summary>
    /// Starts listening. Ensures: loads <see cref="IControlSettingsStore"/>, opens <see cref="ControlSettings.MidiInputDeviceIds"/>, subscribes to
    /// <see cref="IMidiPortService.MessageReceived"/>, <see cref="IMidiPortService.DeviceRemoved"/>, and <see cref="IControlSettingsStore.Changed"/>.
    /// Each message is resolved on the port's thread with <see cref="IControlInputResolver.ResolveMidiMessage"/>, under one lock that serializes every
    /// resolver call; only a resolved target is queued, so a fader burst queues only its edges. One consumer starts a Macro target with
    /// <c>IMacroAutomationService.Start(new MacroRunRequest(macroId, MacroTriggerKind.Midi, "{kind}:{channel}:{number}"))</c> with execution-context flow
    /// suppressed (I161, I171); <c>Start</c> returns at once by its contract and must not block. Prop and playlist-row targets are logged as not supported yet.
    /// Ensures: input opens run one at a time and the latest settings win (an older pending change opens nothing); the edge state of a device is reset
    /// (<see cref="IControlInputResolver.ResetDevice"/>) when the port removes it or when the settings stop listening to it.
    /// A second call does nothing; a call after <see cref="IDisposable.Dispose"/> (or a Dispose during the load) subscribes to nothing;
    /// never throws for a missing device. Requires: called off the UI thread (it waits for the port's backend selection).
    /// Ensures: the inputs opened are <see cref="MidiDeviceMatcher.Match"/> of the settings and <see cref="IMidiPortService.Devices"/>, again after
    /// each <see cref="IMidiPortService.DevicesChanged"/>; a message from a present input opened by name in place of an absent stored id is resolved
    /// as that stored id (logged).
    /// </summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts MIDI learn for an editor. Ensures: from now until the session ends, no message starts a macro (the edge state still updates); the
    /// first learnable message (<see cref="MidiLearnSession.IsLearnable"/>, raw device id, with the device name from <see cref="IMidiPortService.Devices"/>)
    /// completes <see cref="MidiLearnSession.Result"/> and ends the session. Disposing the session ends it (the result is cancelled). A new call ends
    /// the previous session; <see cref="IDisposable.Dispose"/> of the service ends it too. Messages arrive only after <see cref="StartAsync"/> and
    /// only from open inputs. Never throws.
    /// </summary>
    MidiLearnSession BeginLearn();
}

/// <summary>The <see cref="IControlInputService"/> implementation. In DI (host <c>ControlServiceRegistration</c>).</summary>
public sealed class ControlInputService(
    IControlInputResolver resolver,
    IMidiPortService ports,
    IControlSettingsStore settings,
    IMacroAutomationService macros) : IControlInputService
{
    private readonly IControlInputResolver _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
    private readonly IMidiPortService _ports = ports ?? throw new ArgumentNullException(nameof(ports));
    private readonly IControlSettingsStore _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    private readonly IMacroAutomationService _macros = macros ?? throw new ArgumentNullException(nameof(macros));
    private readonly Channel<(MidiInputMessage Message, ControlInputTarget Target)> _fires =
        Channel.CreateUnbounded<(MidiInputMessage Message, ControlInputTarget Target)>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _openGate = new(1, 1);
    private readonly object _lifecycle = new();
    private readonly object _resolveGate = new();
    private HashSet<string> _listening = new(StringComparer.OrdinalIgnoreCase);
    private volatile IReadOnlyDictionary<string, string> _aliases = new Dictionary<string, string>();
    private volatile ControlSettings _current = ControlSettings.Default;
    private MidiLearnSession? _learn;
    private long _openSequence;
    private bool _started;
    private bool _subscribed;
    private bool _disposed;

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        lock (_lifecycle)
        {
            if (_disposed || _started)
                return;

            _started = true;
        }

        ControlSettings loaded;
        try
        {
            loaded = await LoadSettingsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // A cancelled start did nothing, so a later call may start.
            lock (_lifecycle)
                _started = false;

            throw;
        }

        if (TrySubscribe(loaded))
            await ReopenAsync(loaded).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public MidiLearnSession BeginLearn()
    {
        var session = new MidiLearnSession(EndLearn);
        MidiLearnSession? previous;
        bool disposed;
        lock (_lifecycle)
        {
            disposed = _disposed;
            previous = disposed ? null : Interlocked.Exchange(ref _learn, session);
        }

        previous?.Dispose();
        if (disposed)
            session.Dispose();

        return session;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lifecycle)
        {
            if (_disposed)
                return;

            _disposed = true;
            if (_subscribed)
            {
                _ports.MessageReceived -= OnMessageReceived;
                _ports.DeviceRemoved -= OnDeviceRemoved;
                _ports.DevicesChanged -= OnDevicesChanged;
                _settings.Changed -= OnSettingsChanged;
            }
        }

        Interlocked.Exchange(ref _learn, null)?.Dispose();
        _fires.Writer.TryComplete();
        _stop.Cancel();
        _stop.Dispose();
        _openGate.Dispose();
    }

    private bool TrySubscribe(ControlSettings loaded)
    {
        lock (_lifecycle)
        {
            // Dispose may have run while the settings loaded; then nothing subscribes.
            if (_disposed)
                return false;

            _current = loaded;
            CancellationToken token = _stop.Token;
            RunWithoutFlow(() => _ = Task.Run(() => ConsumeAsync(token), CancellationToken.None));
            _ports.MessageReceived += OnMessageReceived;
            _ports.DeviceRemoved += OnDeviceRemoved;
            _ports.DevicesChanged += OnDevicesChanged;
            _settings.Changed += OnSettingsChanged;
            _subscribed = true;
            return true;
        }
    }

    private async Task<ControlSettings> LoadSettingsAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _settings.LoadAsync(cancellationToken).ConfigureAwait(false) ?? ControlSettings.Default;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Trace.TraceWarning($"Control settings did not load; MIDI input uses the defaults: {exception.Message}");
            return ControlSettings.Default;
        }
    }

    private void EndLearn(MidiLearnSession session) => Interlocked.CompareExchange(ref _learn, null, session);

    private async Task ReopenAsync(ControlSettings settings)
    {
        long sequence = Interlocked.Increment(ref _openSequence);
        try
        {
            await _openGate.WaitAsync().ConfigureAwait(false);
            try
            {
                // Latest wins: a newer settings change replaces this one before it opens anything.
                if (sequence == Interlocked.Read(ref _openSequence))
                    await OpenAndResetClosedAsync(settings).ConfigureAwait(false);
            }
            finally
            {
                _openGate.Release();
            }
        }
        catch (Exception exception)
        {
            Trace.TraceWarning($"MIDI inputs did not open: {exception.Message}");
        }
    }

    private async Task OpenAndResetClosedAsync(ControlSettings settings)
    {
        MidiDeviceMatch match = MidiDeviceMatcher.Match(settings, _ports.Devices ?? []);
        var next = new HashSet<string>(match.OpenIds, StringComparer.OrdinalIgnoreCase);
        foreach (string closed in _listening.Where(id => !next.Contains(id)))
            ResetDevice(CanonicalId(closed));

        foreach (KeyValuePair<string, string> alias in match.Aliases)
            Trace.TraceInformation($"MIDI input '{alias.Value}' is absent; listening to '{alias.Key}' with the same name in its place (C819).");

        foreach (string stored in match.Ambiguous)
            Trace.TraceWarning($"MIDI input '{stored}' is absent and more than one present input has its name; the first by id was chosen (C819).");

        _aliases = match.Aliases;
        _listening = next;
        await _ports.OpenInputsAsync(match.OpenIds, CancellationToken.None).ConfigureAwait(false);
    }

    private string CanonicalId(string deviceId) => _aliases.TryGetValue(deviceId, out string? stored) ? stored : deviceId;

    private void ResetDevice(string deviceId)
    {
        try
        {
            lock (_resolveGate)
                _resolver.ResetDevice(deviceId);
        }
        catch (Exception exception)
        {
            Trace.TraceWarning($"MIDI edge state of '{deviceId}' did not reset: {exception.Message}");
        }
    }

    private void OnDeviceRemoved(object? sender, string deviceId)
    {
        if (!string.IsNullOrWhiteSpace(deviceId))
            ResetDevice(CanonicalId(deviceId));
    }

    private void OnDevicesChanged(object? sender, EventArgs e) => _ = ReopenAsync(_current);

    private void OnMessageReceived(object? sender, MidiInputMessage message)
    {
        if (message is null)
            return;

        // Resolve here, under the lock, so only edges are queued; the port's thread never waits for a macro start.
        MidiLearnSession? learn = Volatile.Read(ref _learn);
        string canonical = CanonicalId(message.DeviceId);
        ControlInputTarget? target = Resolve(canonical == message.DeviceId ? message : message with { DeviceId = canonical });
        if (learn is not null)
            Learn(learn, message);
        else if (target is not null)
            _fires.Writer.TryWrite((message, target));
    }

    private void Learn(MidiLearnSession learn, MidiInputMessage message)
    {
        // While learning, nothing starts; the edge state above still updated, so the next fader move after learn is judged correctly.
        if (!MidiLearnSession.IsLearnable(message))
            return;

        string? name = (_ports.Devices ?? [])
            .FirstOrDefault(device => device.IsInput && string.Equals(device.DeviceId, message.DeviceId, StringComparison.OrdinalIgnoreCase))
            .Name;
        learn.TryCapture(new MidiLearnResult(message, name));
    }

    private ControlInputTarget? Resolve(MidiInputMessage message)
    {
        try
        {
            lock (_resolveGate)
                return _resolver.ResolveMidiMessage(message, _current);
        }
        catch (Exception exception)
        {
            // One bad message must not stop MIDI input for the session.
            Trace.TraceWarning($"MIDI message was not resolved: {exception.Message}");
            return null;
        }
    }

    private void OnSettingsChanged(object? sender, ControlSettings changed)
    {
        if (changed is null)
            return;

        _current = changed;
        _ = ReopenAsync(changed);
    }

    private async Task ConsumeAsync(CancellationToken token)
    {
        try
        {
            await foreach ((MidiInputMessage message, ControlInputTarget target) in _fires.Reader.ReadAllAsync(token).ConfigureAwait(false))
                Start(message, target);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Dispose ends the consumer.
        }
    }

    private void Start(MidiInputMessage message, ControlInputTarget target)
    {
        try
        {
            if (target.Kind != ControlTargetKind.Macro)
            {
                Trace.TraceInformation($"MIDI target {target.Kind} '{target.TargetId}' is not supported yet.");
                return;
            }

            var request = new MacroRunRequest(target.TargetId, MacroTriggerKind.Midi, $"{message.Kind}:{message.Channel}:{message.Number}");
            RunWithoutFlow(() => _macros.Start(request));
        }
        catch (Exception exception)
        {
            // One failed start must not stop MIDI input for the session.
            Trace.TraceWarning($"MIDI macro start failed: {exception.Message}");
        }
    }

    private static void RunWithoutFlow(Action action)
    {
        // A MIDI run must not inherit the caller's ambient run chain (I161, I171).
        if (ExecutionContext.IsFlowSuppressed())
        {
            action();
            return;
        }

        using (ExecutionContext.SuppressFlow())
            action();
    }
}
