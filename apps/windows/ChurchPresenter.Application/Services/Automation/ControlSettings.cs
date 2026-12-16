using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.Services.Automation;

/// <summary>
/// Machine-local control settings: the remote API listener and MIDI input (I119, I120, C822). Stored as <c>MachineState/Control.json</c> under local
/// app data (schema <c>schemas/machinestate.control.schema.json</c>), never in <c>Configurations/</c>, a portable package, or <c>Show.json</c>.
/// Macros never write it; only the Settings page writes it, through <see cref="IControlSettingsStore.UpdateAsync"/>.
/// Ensures: <see cref="object.ToString"/> never prints the API token (<see cref="ApiHostOptions"/> prints it as <c>&lt;redacted&gt;</c>).
/// </summary>
public sealed record ControlSettings
{
    /// <summary>The stored shape version.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>Remote API listener options. Off and loopback by default (I120). Holds the API token (I170).</summary>
    public ApiHostOptions RemoteApi { get; init; } = new();

    /// <summary>MIDI input devices to open, by machine-local id.</summary>
    public IReadOnlyList<string> MidiInputDeviceIds { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Optional display name per input device id (key: an id in <see cref="MidiInputDeviceIds"/>; value: the device name when it was chosen).
    /// When a stored id is absent, <see cref="MidiDeviceMatcher"/> opens a present input with the same name instead (C819: device ids differ between
    /// MIDI backends). Optional: a file without it reads as empty.
    /// </summary>
    public IReadOnlyDictionary<string, string> MidiInputDeviceNames { get; init; } = new Dictionary<string, string>();

    /// <summary>Direct note or controller to macro bindings, in match order.</summary>
    public IReadOnlyList<MidiMacroBinding> MidiBindings { get; init; } = Array.Empty<MidiMacroBinding>();

    /// <summary>Note-index maps over a macro collection.</summary>
    public IReadOnlyList<MidiIndexMap> MidiIndexMaps { get; init; } = Array.Empty<MidiIndexMap>();

    /// <summary>
    /// The MIDI output a <c>midiOut</c> macro action uses when it names no device (<c>MidiOutAction.DeviceId</c> null). Null: no default, so such an
    /// action fails with <c>DeviceAbsent</c>. Optional in the file.
    /// </summary>
    public string? MidiOutDefaultDeviceId { get; init; }

    /// <summary>
    /// Display name of <see cref="MidiOutDefaultDeviceId"/> when it was chosen. When that id is absent, a present output with this name is used in its
    /// place (<see cref="MidiDeviceMatcher.MatchOutput"/>, C819). Optional.
    /// </summary>
    public string? MidiOutDefaultDeviceName { get; init; }

    /// <summary>The defaults: API off, localhost, ports 50001 and 50002, no token, no MIDI.</summary>
    public static ControlSettings Default { get; } = new();
}

/// <summary>
/// Reads and writes <see cref="ControlSettings"/>. The host Settings › Control page edits it, with the rules in
/// <see cref="ControlSettingsEditing"/>. See C822.
/// </summary>
public interface IControlSettingsStore
{
    /// <summary>The settings now. <see cref="ControlSettings.Default"/> before the first load.</summary>
    ControlSettings Current { get; }

    /// <summary>
    /// True after a load found the file but could not read it (see <see cref="LoadAsync"/>). While true, an editor shows the settings
    /// read-only and calls no save or token method. False by default, for a store that cannot fail to read.
    /// </summary>
    bool ReadFailed => false;

    /// <summary>
    /// Raised after a save (token creation and regeneration included), and after a load that reads a value different from <see cref="Current"/>
    /// or changes <see cref="ReadFailed"/> (a hand edit, or a file that failed before and now reads). Raised outside the store's lock.
    /// </summary>
    event EventHandler<ControlSettings>? Changed;

    /// <summary>
    /// Loads <c>MachineState/Control.json</c>. Ensures: a missing file gives <see cref="ControlSettings.Default"/> (normal: the first save or token
    /// creates the file). A file that exists and does not read (malformed, values that break <see cref="SaveAsync"/>'s rules, a <c>schemaVersion</c>
    /// that is missing or above <see cref="ControlSettings.CurrentSchemaVersion"/>, locked) gives <see cref="ControlSettings.Default"/>, a diagnostic
    /// with the exception type only, and a read-failed state: nothing writes the file until a later load reads it, so the operator's file is never
    /// lost, and <see cref="Current"/> has no token, so the remote API refuses every state change. A stored token that breaks the token rule
    /// (at least 32 characters, no white space or control character, not one character repeated) is dropped, so <see cref="GetOrCreateApiTokenAsync"/>
    /// replaces it. Never throws for file content. The JSON uses the schema's camelCase names and enum strings.
    /// </summary>
    Task<ControlSettings> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves atomically under <c>IContentDirectoryService.GetMachineStateDirectory</c>, never under the content root (I50).
    /// Requires: ports 1 to 65535 and different; MIDI channels 1 to 16; numbers 0 to 127; macro, collection, and device ids not blank;
    /// a token null or within the token rule (else <see cref="ArgumentException"/>, nothing written). Requires: the store is not read-failed
    /// (else <see cref="InvalidOperationException"/>, nothing written); loads first when nothing is loaded.
    /// Ensures: the next <see cref="LoadAsync"/> by a fresh instance returns an equal value; raises <see cref="Changed"/>.
    /// </summary>
    Task SaveAsync(ControlSettings settings, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies <paramref name="edit"/> to the stored value and saves the result, both inside the store's lock, so an edit made from an old
    /// <see cref="Current"/> never overwrites a token that <see cref="GetOrCreateApiTokenAsync"/> just created. Use this, not <see cref="SaveAsync"/>,
    /// for a page edit. Requires: the same rules as <see cref="SaveAsync"/> for the result; the store is not read-failed (else
    /// <see cref="InvalidOperationException"/>, nothing written, <paramref name="edit"/> not called). Ensures: returns the saved value; raises
    /// <see cref="Changed"/>. The default body (for test doubles) is not atomic; <see cref="ControlSettingsStore"/> is.
    /// </summary>
    async Task<ControlSettings> UpdateAsync(Func<ControlSettings, ControlSettings> edit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ControlSettings next = edit(Current);
        await SaveAsync(next, cancellationToken).ConfigureAwait(false);
        return next;
    }

    /// <summary>
    /// Returns the API token, creating it when <see cref="ApiHostOptions.RemoteApiToken"/> is null: 64 hex characters from a cryptographic random
    /// source, saved before it returns (I170). Ensures: loads the file first when nothing is loaded, so a fresh instance never overwrites a stored token;
    /// throws <see cref="InvalidOperationException"/> and writes nothing when the store is read-failed; concurrent callers get one token;
    /// never logged; the same value until <see cref="RegenerateApiTokenAsync"/>.
    /// </summary>
    Task<string> GetOrCreateApiTokenAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the token with a new random one and saves it. Old clients get 401 from then on. Loads first when nothing is loaded; throws
    /// <see cref="InvalidOperationException"/> and writes nothing when the store is read-failed.
    /// </summary>
    Task<string> RegenerateApiTokenAsync(CancellationToken cancellationToken = default);
}

/// <summary>The file-backed <see cref="IControlSettingsStore"/>. In DI (host <c>ControlServiceRegistration</c>).</summary>
/// <param name="directories">Gives the machine-state directory.</param>
/// <param name="logger">Diagnostics for a file that does not read; null means no log.</param>
public sealed class ControlSettingsStore(
    ChurchPresenter.Services.Content.IContentDirectoryService directories,
    ILogger<ControlSettingsStore>? logger = null) : IControlSettingsStore
{
    /// <summary>The file name under the machine-state directory.</summary>
    public const string FileName = "Control.json";

    private const int TokenLength = 64;

    private readonly ChurchPresenter.Services.Content.IContentDirectoryService _directories = directories;
    private readonly ILogger _logger = logger ?? (ILogger)NullLogger.Instance;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile ControlSettings _current = ControlSettings.Default;
    private volatile bool _readFailed;
    private bool _loaded;

    /// <inheritdoc />
    public ControlSettings Current => _current;

    /// <summary>
    /// True after a load found the file but could not read it (corrupt, newer schema version, broken rule, locked). While true the store writes
    /// nothing (save and token calls throw <see cref="InvalidOperationException"/>), so the operator's file is never lost, and
    /// <see cref="Current"/> has no token, so the remote API refuses every state change. A later load that reads the file clears it.
    /// </summary>
    public bool ReadFailed => _readFailed;

    /// <inheritdoc />
    public event EventHandler<ControlSettings>? Changed;

    private string FilePath => Path.Combine(_directories.GetMachineStateDirectory(), FileName);

    /// <inheritdoc />
    public async Task<ControlSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        ControlSettings loaded;
        bool changed;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            changed = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
            loaded = _current;
        }
        finally
        {
            _gate.Release();
        }

        if (changed)
            Changed?.Invoke(this, loaded);

        return loaded;
    }

    /// <inheritdoc />
    public async Task<ControlSettings> UpdateAsync(Func<ControlSettings, ControlSettings> edit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ControlSettings next;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureWritableAsync(cancellationToken).ConfigureAwait(false);
            next = edit(_current);
            ControlSettingsRules.Validate(next);
            await WriteCoreAsync(next, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, next);
        return next;
    }

    /// <inheritdoc />
    public async Task SaveAsync(ControlSettings settings, CancellationToken cancellationToken = default)
    {
        ControlSettingsRules.Validate(settings);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureWritableAsync(cancellationToken).ConfigureAwait(false);
            await WriteCoreAsync(settings, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, settings);
    }

    /// <inheritdoc />
    public Task<string> GetOrCreateApiTokenAsync(CancellationToken cancellationToken = default) =>
        SetTokenAsync(replace: false, cancellationToken);

    /// <inheritdoc />
    public Task<string> RegenerateApiTokenAsync(CancellationToken cancellationToken = default) =>
        SetTokenAsync(replace: true, cancellationToken);

    private async Task<string> SetTokenAsync(bool replace, CancellationToken cancellationToken)
    {
        ControlSettings? saved = null;
        string token;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            bool loadedNew = await EnsureWritableAsync(cancellationToken).ConfigureAwait(false);
            token = _current.RemoteApi.RemoteApiToken ?? string.Empty;
            if (loadedNew)
                saved = _current;

            if (replace || token.Length == 0)
            {
                token = RandomNumberGenerator.GetHexString(TokenLength, lowercase: true);
                saved = _current with { RemoteApi = _current.RemoteApi with { RemoteApiToken = token } };
                await WriteCoreAsync(saved, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }

        if (saved is not null)
            Changed?.Invoke(this, saved);

        return token;
    }

    /// <summary>
    /// Loads when nothing is loaded yet; then refuses to go on when the file did not read. Runs inside the gate.
    /// Ensures: true when that first load changed <see cref="Current"/>, so the caller raises <see cref="Changed"/> after the gate.
    /// </summary>
    private async Task<bool> EnsureWritableAsync(CancellationToken cancellationToken)
    {
        bool changed = !_loaded && await LoadCoreAsync(cancellationToken).ConfigureAwait(false);

        if (_readFailed)
            throw new InvalidOperationException("MachineState/Control.json exists but did not read; it is kept as it is and nothing is written.");

        return changed;
    }

    /// <summary>Reads the file into <see cref="Current"/>. Ensures: true when the value (compared as stored JSON) or <see cref="ReadFailed"/> changed. Runs inside the gate.</summary>
    private async Task<bool> LoadCoreAsync(CancellationToken cancellationToken)
    {
        (ControlSettings? settings, bool failed) = await ReadFileAsync(cancellationToken).ConfigureAwait(false);
        ControlSettings next = settings ?? ControlSettings.Default;
        bool changed = failed != _readFailed || !ControlSettingsJson.SameStored(_current, next);
        _readFailed = failed;
        _current = next;
        _loaded = true;
        return changed;
    }

    /// <summary>The stored settings, or null with <c>failed</c> false for a missing file, or null with <c>failed</c> true for a file that did not read.</summary>
    private async Task<(ControlSettings? Settings, bool Failed)> ReadFileAsync(CancellationToken cancellationToken)
    {
        string path = FilePath;
        if (!File.Exists(path))
            return (null, false);

        try
        {
            string json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            return (ControlSettingsJson.Read(json, _logger), false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            // Log the exception type only: a JSON message can quote file text, and the file holds the API token.
            _logger.LogWarning(
                "MachineState/Control.json did not read ({ErrorType}); the remote API stays off and the file is not written.", ex.GetType().Name);
            return (null, true);
        }
    }

    private async Task WriteCoreAsync(ControlSettings settings, CancellationToken cancellationToken)
    {
        string path = FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, ControlSettingsJson.Write(settings), cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, overwrite: true);
        _current = settings;
        _loaded = true;
    }
}

/// <summary>The stored shape of <c>MachineState/Control.json</c>: <see cref="ControlSettings"/> plus <c>schemaVersion</c>.</summary>
internal static class ControlSettingsJson
{
    // Source-generated metadata plus generic enum converters: no reflection, so a trimmed Release build reads and writes the file.
    private static readonly JsonSerializerOptions Options = new()
    {
        TypeInfoResolver = ControlSettingsJsonContext.Default,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters =
        {
            new JsonStringEnumConverter<ApiBindMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<MidiInputKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<ControlIndexOrder>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
        },
    };

    private static JsonTypeInfo<Stored> StoredInfo => (JsonTypeInfo<Stored>)Options.GetTypeInfo(typeof(Stored));

    /// <summary>The stored shape. Internal for the source generator.</summary>
    internal sealed record Stored(
        int SchemaVersion,
        ApiHostOptions? RemoteApi,
        IReadOnlyList<string>? MidiInputDeviceIds,
        IReadOnlyList<MidiMacroBinding>? MidiBindings,
        IReadOnlyList<MidiIndexMap>? MidiIndexMaps,
        IReadOnlyDictionary<string, string>? MidiInputDeviceNames = null,
        string? MidiOutDefaultDeviceId = null,
        string? MidiOutDefaultDeviceName = null);

    /// <summary>True when both values write the same JSON. The records hold lists, so record equality compares references.</summary>
    public static bool SameStored(ControlSettings left, ControlSettings right) =>
        ReferenceEquals(left, right) || string.Equals(Write(left), Write(right), StringComparison.Ordinal);

    /// <summary>
    /// Ensures: throws <see cref="JsonException"/> for a missing or newer schema version; <see cref="ArgumentException"/> for a broken rule.
    /// A stored token that breaks <see cref="ControlSettingsRules.IsStrongToken"/> is dropped (a warning, no value), so the next
    /// <see cref="IControlSettingsStore.GetOrCreateApiTokenAsync"/> replaces it.
    /// </summary>
    public static ControlSettings Read(string json, ILogger logger)
    {
        Stored stored = JsonSerializer.Deserialize(json, StoredInfo) ?? throw new JsonException("The file is empty.");
        if (stored.SchemaVersion is < 1 or > ControlSettings.CurrentSchemaVersion)
            throw new JsonException("The schema version is missing or newer than this app.");

        var settings = new ControlSettings
        {
            RemoteApi = WithStrongToken(stored.RemoteApi ?? new ApiHostOptions(), logger),
            MidiInputDeviceIds = stored.MidiInputDeviceIds ?? [],
            MidiInputDeviceNames = stored.MidiInputDeviceNames ?? new Dictionary<string, string>(),
            MidiOutDefaultDeviceId = stored.MidiOutDefaultDeviceId,
            MidiOutDefaultDeviceName = stored.MidiOutDefaultDeviceName,
            MidiBindings = stored.MidiBindings ?? [],
            MidiIndexMaps = (stored.MidiIndexMaps ?? []).Select(map => map with { SnapshotTargetIds = map.SnapshotTargetIds ?? [] }).ToList(),
        };
        ControlSettingsRules.Validate(settings);
        return settings;
    }

    private static ApiHostOptions WithStrongToken(ApiHostOptions api, ILogger logger)
    {
        if (api.RemoteApiToken is null || ControlSettingsRules.IsStrongToken(api.RemoteApiToken))
            return api;

        logger.LogWarning("The stored remote API token breaks the token rule; a new token replaces it at the next start.");
        return api with { RemoteApiToken = null };
    }

    /// <summary>The file text, with <c>schemaVersion</c> first.</summary>
    public static string Write(ControlSettings settings) =>
        JsonSerializer.Serialize(
            new Stored(
                ControlSettings.CurrentSchemaVersion,
                settings.RemoteApi,
                settings.MidiInputDeviceIds,
                settings.MidiBindings,
                settings.MidiIndexMaps,
                settings.MidiInputDeviceNames is { Count: > 0 } names ? names : null,
                settings.MidiOutDefaultDeviceId,
                settings.MidiOutDefaultDeviceName),
            StoredInfo);
}

/// <summary>Source-generated JSON metadata for <c>MachineState/Control.json</c>. Naming and enum rules come from <c>ControlSettingsJson.Options</c>.</summary>
[JsonSerializable(typeof(ControlSettingsJson.Stored))]
internal sealed partial class ControlSettingsJsonContext : JsonSerializerContext;

/// <summary>The rules the schema states and <see cref="IControlSettingsStore.SaveAsync"/> checks.</summary>
internal static class ControlSettingsRules
{
    private const int MinTokenLength = 32;

    /// <summary>Ensures: throws <see cref="ArgumentException"/> for the first broken rule; never names the token value.</summary>
    public static void Validate(ControlSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ValidateApi(settings.RemoteApi ?? throw new ArgumentException("The remote API options are missing.", nameof(settings)));
        ValidateDevices(settings);
        foreach (MidiMacroBinding binding in settings.MidiBindings ?? [])
            ValidateBinding(binding);

        foreach (MidiIndexMap map in settings.MidiIndexMaps ?? [])
            ValidateMap(map);
    }

    private static void ValidateDevices(ControlSettings settings)
    {
        foreach (string id in settings.MidiInputDeviceIds ?? [])
            RequireId(id, "A MIDI input device id");

        foreach (KeyValuePair<string, string> name in settings.MidiInputDeviceNames ?? new Dictionary<string, string>())
        {
            RequireId(name.Key, "A MIDI input device name key");
            RequireId(name.Value, "A MIDI input device name");
        }

        RequireOptionalId(settings.MidiOutDefaultDeviceId, "The default MIDI output device id");
        RequireOptionalId(settings.MidiOutDefaultDeviceName, "The default MIDI output device name");
    }

    private static void RequireOptionalId(string? id, string what)
    {
        if (id is not null)
            RequireId(id, what);
    }

    private static void ValidateApi(ApiHostOptions api)
    {
        Require(api.HttpPort is >= 1 and <= 65535, "The HTTP port must be 1 to 65535.");
        Require(api.TcpPort is >= 1 and <= 65535, "The TCP port must be 1 to 65535.");
        Require(api.HttpPort != api.TcpPort, "The HTTP and TCP ports must differ.");
        Require(Enum.IsDefined(api.BindMode), "The bind mode is unknown.");
        Require(api.RemoteApiToken is null || IsStrongToken(api.RemoteApiToken), "The API token breaks the token rule.");
    }

    /// <summary>
    /// The token rule (I170): at least 32 characters, no white space or control character, and not one character repeated. Never throws.
    /// </summary>
    public static bool IsStrongToken(string? token) =>
        token is { Length: >= MinTokenLength }
        && !token.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
        && token.Any(c => c != token[0]);

    private static void ValidateBinding(MidiMacroBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        Require(binding.Channel is null or (>= 1 and <= 16), "A MIDI channel must be 1 to 16.");
        Require(binding.Number is >= 0 and <= 127, "A MIDI number must be 0 to 127.");
        Require(Enum.IsDefined(binding.Kind), "A MIDI binding kind is unknown.");
        RequireId(binding.MacroId, "A MIDI binding macro id");
        if (binding.DeviceId is not null)
            RequireId(binding.DeviceId, "A MIDI binding device id");

        if (binding.DeviceName is not null)
            RequireId(binding.DeviceName, "A MIDI binding device name");
    }

    private static void ValidateMap(MidiIndexMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        Require(map.StartNote is >= 0 and <= 127, "A MIDI start note must be 0 to 127.");
        Require(Enum.IsDefined(map.Order), "A MIDI index order is unknown.");
        RequireId(map.CollectionId, "A MIDI index map collection id");
        foreach (string id in map.SnapshotTargetIds ?? [])
            RequireId(id, "A MIDI index map target id");
    }

    private static void RequireId(string? id, string what) =>
        Require(!string.IsNullOrWhiteSpace(id), what + " must not be blank.");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new ArgumentException(message);
    }
}
