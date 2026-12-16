using System.Globalization;

using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

/// <summary>The result of one edit: the new settings to save, or a plain message that says why the edit is refused.</summary>
/// <param name="Settings">The settings to save; null when the edit is refused.</param>
/// <param name="Error">Why the edit is refused; null when it is accepted.</param>
public sealed record ControlSettingsEdit(ControlSettings? Settings, string? Error)
{
    /// <summary>True when <see cref="Settings"/> holds a value to save.</summary>
    public bool IsValid => Settings is not null;

    internal static ControlSettingsEdit Accept(ControlSettings settings) => new(settings, null);

    internal static ControlSettingsEdit Refuse(string error) => new(null, error);
}

/// <summary>One MIDI device row on the Settings › Control page.</summary>
/// <param name="DeviceId">Machine-local device id.</param>
/// <param name="Name">The device name, or the id when the device is not present.</param>
/// <param name="IsInput">True for an input; false for an output.</param>
/// <param name="IsEnabled">True when the settings open this input. Always false for an output.</param>
/// <param name="IsPresent">False for a saved input whose device is not connected now.</param>
public sealed record MidiDeviceRow(string DeviceId, string Name, bool IsInput, bool IsEnabled, bool IsPresent);

/// <summary>One macro choice for a binding: a macro of the library, or a saved id that the library does not have.</summary>
/// <param name="MacroId">The macro id.</param>
/// <param name="Name">The macro name, or a "missing" label.</param>
/// <param name="IsMissing">True when the library has no macro with this id.</param>
public sealed record ControlMacroChoice(string MacroId, string Name, bool IsMissing)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>
/// The rules of the Settings › Control page (C822): every edit of <see cref="ControlSettings"/> goes through here and gives a new value to
/// save with <see cref="IControlSettingsStore.SaveAsync"/>. Edits start from the store's current value at save time, so a value the host wrote
/// (the API token) is never lost. Pure: no I/O, no UI types. Validation is <c>ControlSettingsRules</c>, the same rules the store checks.
/// </summary>
public static class ControlSettingsEditing
{
    /// <summary>The lowest port the store accepts.</summary>
    public const int MinPort = 1;

    /// <summary>The highest port the store accepts.</summary>
    public const int MaxPort = 65535;

    /// <summary>The text the page shows in place of a hidden token.</summary>
    public const string MaskedToken = "••••••••••••••••••••••••••••••••";

    /// <summary>The plain warning the page shows for <see cref="ApiBindMode.Lan"/>.</summary>
    public const string LanWarning =
        "Other devices on the network can reach the remote API. Every route needs the access token. The API uses plain HTTP, so the access token "
        + "travels unencrypted on the network. Use LAN only on a trusted network.";

    /// <summary>Ensures: null when the settings pass the store's rules; else the message of the first broken rule. Never names the token.</summary>
    public static string? Check(ControlSettings settings)
    {
        try
        {
            ControlSettingsRules.Validate(settings);
            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Ensures: the settings with the API on or off; every other value kept.</summary>
    public static ControlSettingsEdit SetApiEnabled(ControlSettings current, bool enabled) =>
        Accept(current with { RemoteApi = current.RemoteApi with { Enabled = enabled } });

    /// <summary>Ensures: the settings with the new bind mode; an unknown mode is refused.</summary>
    public static ControlSettingsEdit SetBindMode(ControlSettings current, ApiBindMode mode) =>
        Accept(current with { RemoteApi = current.RemoteApi with { BindMode = mode } });

    /// <summary>
    /// Ensures: the settings with the new HTTP port. Refused (with a message) when the text is not a whole number from <see cref="MinPort"/> to
    /// <see cref="MaxPort"/>, or when it equals the TCP port. Leading and trailing white space is ignored.
    /// </summary>
    public static ControlSettingsEdit SetHttpPort(ControlSettings current, string? text)
    {
        if (!int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port is < MinPort or > MaxPort)
            return ControlSettingsEdit.Refuse($"Type a port from {MinPort} to {MaxPort}.");

        if (port == current.RemoteApi.TcpPort)
            return ControlSettingsEdit.Refuse($"Port {port} is the TCP port. Type a different port.");

        return Accept(current with { RemoteApi = current.RemoteApi with { HttpPort = port } });
    }

    /// <summary>
    /// Ensures: the input is in <see cref="ControlSettings.MidiInputDeviceIds"/> once when enabled, and absent when not (case-insensitive).
    /// Its <see cref="ControlSettings.MidiInputDeviceNames"/> entry is <paramref name="deviceName"/> when enabled with a name that is not blank
    /// (so a backend change can reopen it by name, C819), and removed when disabled. Other names stay.
    /// </summary>
    public static ControlSettingsEdit SetInputEnabled(ControlSettings current, string deviceId, bool enabled, string? deviceName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        var ids = current.MidiInputDeviceIds.Where(id => !string.Equals(id, deviceId, StringComparison.OrdinalIgnoreCase)).ToList();
        var names = current.MidiInputDeviceNames
            .Where(pair => !string.Equals(pair.Key, deviceId, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        if (enabled)
            ids.Add(deviceId);

        if (enabled && !string.IsNullOrWhiteSpace(deviceName))
            names[deviceId] = deviceName;

        return Accept(current with { MidiInputDeviceIds = ids, MidiInputDeviceNames = names });
    }

    /// <summary>
    /// Ensures: the default MIDI output for a midiOut action without a device: <paramref name="deviceId"/> null is None (no id, no name);
    /// else the id with its name, or no name when <paramref name="deviceName"/> is blank.
    /// </summary>
    public static ControlSettingsEdit SetMidiOutDefault(ControlSettings current, string? deviceId, string? deviceName)
    {
        string? id = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId;
        string? name = id is null || string.IsNullOrWhiteSpace(deviceName) ? null : deviceName;
        return Accept(current with { MidiOutDefaultDeviceId = id, MidiOutDefaultDeviceName = name });
    }

    /// <summary>
    /// Ensures: the default output choices: None, then each present output by name, then the saved default when it is not present
    /// (labelled with its saved name and "not connected"), so opening the page never clears the choice.
    /// </summary>
    public static IReadOnlyList<MidiDeviceRow> OutputChoices(ControlSettings settings, IReadOnlyList<(string DeviceId, string Name, bool IsInput)> devices)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(devices);
        var outputs = devices.Where(d => !d.IsInput)
            .Select(d => new MidiDeviceRow(d.DeviceId, Label(d.Name, d.DeviceId), false, false, true))
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        string? saved = settings.MidiOutDefaultDeviceId;
        if (saved is not null && !outputs.Any(o => string.Equals(o.DeviceId, saved, StringComparison.OrdinalIgnoreCase)))
            outputs.Add(new MidiDeviceRow(saved, Label(settings.MidiOutDefaultDeviceName, saved) + " (not connected)", false, false, false));

        return [new MidiDeviceRow(string.Empty, "None", false, false, true), .. outputs];
    }

    /// <summary>
    /// Ensures: the binding with a new input: <paramref name="deviceId"/> null is any input (no name); else the id with its name, or no name
    /// when <paramref name="deviceName"/> is blank.
    /// </summary>
    public static MidiMacroBinding WithInput(MidiMacroBinding binding, string? deviceId, string? deviceName)
    {
        ArgumentNullException.ThrowIfNull(binding);
        string? name = deviceId is null || string.IsNullOrWhiteSpace(deviceName) ? null : deviceName;
        return binding with { DeviceId = deviceId, DeviceName = name };
    }

    /// <summary>Ensures: a new binding at the end: any device, channel 1, Note On, note 60 (middle C), to <paramref name="macroId"/>.</summary>
    public static ControlSettingsEdit AddBinding(ControlSettings current, string macroId) =>
        Accept(current with { MidiBindings = [.. current.MidiBindings, new MidiMacroBinding(null, 1, MidiInputKind.NoteOn, 60, macroId)] });

    /// <summary>Ensures: the binding at <paramref name="index"/> replaced; an index out of range or a broken rule is refused.</summary>
    public static ControlSettingsEdit ReplaceBinding(ControlSettings current, int index, MidiMacroBinding binding)
    {
        if (index < 0 || index >= current.MidiBindings.Count)
            return ControlSettingsEdit.Refuse("The binding is no longer in the list.");

        var list = current.MidiBindings.ToList();
        list[index] = binding;
        return Accept(current with { MidiBindings = list });
    }

    /// <summary>Ensures: the binding at <paramref name="index"/> removed; an index out of range is refused.</summary>
    public static ControlSettingsEdit RemoveBinding(ControlSettings current, int index)
    {
        if (index < 0 || index >= current.MidiBindings.Count)
            return ControlSettingsEdit.Refuse("The binding is no longer in the list.");

        var list = current.MidiBindings.ToList();
        list.RemoveAt(index);
        return Accept(current with { MidiBindings = list });
    }

    /// <summary>
    /// Ensures: the binding takes the learned message's device (with the device name, when the port listed one), channel, kind, and number;
    /// the macro stays. Requires: the result of a <see cref="MidiLearnSession"/> (so <see cref="MidiLearnSession.IsLearnable"/> held).
    /// </summary>
    public static MidiMacroBinding Learn(MidiMacroBinding binding, MidiLearnResult learned)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(learned);
        MidiInputMessage message = learned.Message;
        return WithInput(binding, message.DeviceId, learned.DeviceName) with { Channel = message.Channel, Kind = message.Kind, Number = message.Number };
    }

    /// <summary>Ensures: a new index map at the end: start note 36 (C2), live order, over <paramref name="collectionId"/>.</summary>
    public static ControlSettingsEdit AddIndexMap(ControlSettings current, string collectionId) =>
        Accept(current with { MidiIndexMaps = [.. current.MidiIndexMaps, new MidiIndexMap(36, collectionId, ControlIndexOrder.LiveOrder, [])] });

    /// <summary>
    /// Ensures: the map at <paramref name="index"/> replaced by <paramref name="map"/> with its targets made right for its order: with
    /// <see cref="ControlIndexOrder.SnapshotAtEdit"/>, the collection's members now (<see cref="MacroCatalogOrder.MembersOf"/>); with
    /// <see cref="ControlIndexOrder.LiveOrder"/>, none. An index out of range is refused.
    /// </summary>
    public static ControlSettingsEdit ReplaceIndexMap(ControlSettings current, int index, MidiIndexMap map, MacroCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(catalog);
        if (index < 0 || index >= current.MidiIndexMaps.Count)
            return ControlSettingsEdit.Refuse("The index map is no longer in the list.");

        var list = current.MidiIndexMaps.ToList();
        list[index] = map with { SnapshotTargetIds = SnapshotTargets(map, catalog) };
        return Accept(current with { MidiIndexMaps = list });
    }

    /// <summary>Ensures: the map at <paramref name="index"/> removed; an index out of range is refused.</summary>
    public static ControlSettingsEdit RemoveIndexMap(ControlSettings current, int index)
    {
        if (index < 0 || index >= current.MidiIndexMaps.Count)
            return ControlSettingsEdit.Refuse("The index map is no longer in the list.");

        var list = current.MidiIndexMaps.ToList();
        list.RemoveAt(index);
        return Accept(current with { MidiIndexMaps = list });
    }

    /// <summary>Ensures: the member ids in order for <see cref="ControlIndexOrder.SnapshotAtEdit"/>; empty for live order.</summary>
    public static IReadOnlyList<string> SnapshotTargets(MidiIndexMap map, MacroCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(catalog);
        return map.Order == ControlIndexOrder.SnapshotAtEdit
            ? MacroCatalogOrder.MembersOf(catalog, map.CollectionId).Select(macro => macro.Id).ToList()
            : [];
    }

    /// <summary>
    /// Ensures: the plain note on hardware for a map's collection: null when the collection is on for hardware; a message when its
    /// <see cref="MacroCollection.HardwareEnabled"/> is false or the library has no such collection.
    /// </summary>
    public static string? HardwareNote(MacroCatalog catalog, string collectionId)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        MacroCollection? collection = catalog.Collections.FirstOrDefault(c => string.Equals(c.Id, collectionId, StringComparison.OrdinalIgnoreCase));
        if (collection is null)
            return "The macro library has no such collection. This map starts nothing.";

        return collection.HardwareEnabled ? null : "This collection is off for hardware. Turn on \"Hardware\" to use this map.";
    }

    /// <summary>
    /// Ensures: the collection with <see cref="MacroCollection.HardwareEnabled"/> set, to save through <c>IMacroLibraryService.SaveCollectionAsync</c>;
    /// null when the library has no such collection or the value is already set.
    /// </summary>
    public static MacroCollection? WithHardwareEnabled(MacroCatalog catalog, string collectionId, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        MacroCollection? collection = catalog.Collections.FirstOrDefault(c => string.Equals(c.Id, collectionId, StringComparison.OrdinalIgnoreCase));
        return collection is null || collection.HardwareEnabled == enabled ? null : collection with { HardwareEnabled = enabled };
    }

    /// <summary>Ensures: true when the library has the collection and it is on for hardware; false otherwise.</summary>
    public static bool IsHardwareEnabled(MacroCatalog catalog, string collectionId)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Collections.Any(c => string.Equals(c.Id, collectionId, StringComparison.OrdinalIgnoreCase) && c.HardwareEnabled);
    }

    /// <summary>
    /// Ensures: the device rows: every present input (enabled when the settings name it), then every saved input that is not present
    /// (enabled, not present, named by <see cref="ControlSettings.MidiInputDeviceNames"/> when it has a name), then every present output
    /// (never enabled). Names sort case-insensitively in each group.
    /// </summary>
    public static IReadOnlyList<MidiDeviceRow> DeviceRows(ControlSettings settings, IReadOnlyList<(string DeviceId, string Name, bool IsInput)> devices)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(devices);
        var enabled = new HashSet<string>(settings.MidiInputDeviceIds, StringComparer.OrdinalIgnoreCase);
        var present = new HashSet<string>(devices.Select(d => d.DeviceId), StringComparer.OrdinalIgnoreCase);
        var inputs = devices.Where(d => d.IsInput)
            .Select(d => new MidiDeviceRow(d.DeviceId, Label(d.Name, d.DeviceId), true, enabled.Contains(d.DeviceId), true));
        var absent = settings.MidiInputDeviceIds.Where(id => !present.Contains(id)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(id => new MidiDeviceRow(id, Label(SavedName(settings, id), id), true, true, false));
        var outputs = devices.Where(d => !d.IsInput)
            .Select(d => new MidiDeviceRow(d.DeviceId, Label(d.Name, d.DeviceId), false, false, true));
        return [.. inputs.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase), .. absent, .. outputs.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Ensures: every macro of the library by name, then each id in <paramref name="savedIds"/> that the library does not have, as a
    /// missing choice, so a saved binding never loses its macro when the page opens.
    /// </summary>
    public static IReadOnlyList<ControlMacroChoice> MacroChoices(MacroCatalog catalog, IEnumerable<string> savedIds)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(savedIds);
        var known = MacroCatalogOrder.MembersOf(catalog, null).Select(m => new ControlMacroChoice(m.Id, Label(m.Name, m.Id), false)).ToList();
        var missing = savedIds.Where(id => !string.IsNullOrWhiteSpace(id) && !catalog.Macros.ContainsKey(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(id => new ControlMacroChoice(id, "Missing macro (" + id + ")", true));
        return [.. known, .. missing];
    }

    /// <summary>
    /// Ensures: one status line from the host's listener status. Read-failed: the file did not read. Off: "Off." Starting: "Starting…".
    /// Listening: "Listening on {address}." with the LAN scope. Failed: a plain sentence for <see cref="RemoteApiStatusSnapshot.PortInUse"/>
    /// (naming the configured port), else "Failed: {kind}." Never an exception message.
    /// </summary>
    public static string DescribeApi(ApiHostOptions options, bool readFailed, RemoteApiStatusSnapshot status)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(status);
        if (readFailed)
            return "Off. The settings file did not read.";

        return status.State switch
        {
            RemoteApiState.Starting => "Starting…",
            RemoteApiState.Listening => "Listening on " + (status.Address ?? ListenAddress(options)) + Scope(status.Address) + ".",
            RemoteApiState.Failed => DescribeFailure(options, status.FailureKind),
            _ => "Off.",
        };
    }

    private static string Scope(string? address) =>
        address is not null && address.StartsWith("0.0.0.0:", StringComparison.Ordinal) ? " (every network address)" : string.Empty;

    private static string DescribeFailure(ApiHostOptions options, string? kind) =>
        kind == RemoteApiStatusSnapshot.PortInUse
            ? "Failed: another program uses port " + options.HttpPort.ToString(CultureInfo.InvariantCulture) + ". Choose a different port."
            : "Failed: " + (kind ?? "unknown error") + ". The remote API is off.";

    /// <summary>Ensures: "127.0.0.1:{port} (this PC only)" for localhost; "port {port} on every network address" for LAN.</summary>
    public static string ListenAddress(ApiHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        string port = options.HttpPort.ToString(CultureInfo.InvariantCulture);
        return options.BindMode == ApiBindMode.Lan ? "port " + port + " on every network address" : "127.0.0.1:" + port + " (this PC only)";
    }

    /// <summary>Ensures: the token or <see cref="MaskedToken"/> when hidden; "Not created yet" for no token.</summary>
    public static string TokenText(string? token, bool revealed) =>
        string.IsNullOrEmpty(token) ? "Not created yet" : revealed ? token : MaskedToken;

    /// <summary>
    /// Ensures: the accessible name of the token text, so a screen reader never reads the mask characters: "Access token, hidden",
    /// "Access token, not created yet", or "Access token" when it is shown.
    /// </summary>
    public static string TokenAccessibleName(string? token, bool revealed) =>
        string.IsNullOrEmpty(token) ? "Access token, not created yet" : revealed ? "Access token" : "Access token, hidden";

    /// <summary>
    /// Ensures: the learned message applied to the binding that equals <paramref name="target"/> (the binding when Learn started), found by
    /// value, not by place, so an edit that moved or changed bindings never fills a different one. Refused when no binding equals it.
    /// </summary>
    public static ControlSettingsEdit ApplyLearned(ControlSettings current, MidiMacroBinding target, MidiLearnResult learned)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(learned);
        int index = IndexOfBinding(current, target);
        return index < 0
            ? ControlSettingsEdit.Refuse("The binding changed while Learn waited. Select Learn again.")
            : ReplaceBinding(current, index, Learn(current.MidiBindings[index], learned));
    }

    /// <summary>Ensures: the place of the first binding equal to <paramref name="binding"/>; -1 when none is.</summary>
    public static int IndexOfBinding(ControlSettings current, MidiMacroBinding binding)
    {
        ArgumentNullException.ThrowIfNull(current);
        for (int i = 0; i < current.MidiBindings.Count; i++)
        {
            if (Equals(current.MidiBindings[i], binding))
                return i;
        }

        return -1;
    }

    /// <summary>Ensures: the note name with octave and number, for example "C4 (60)" (middle C is C4). Out of range gives the number only.</summary>
    public static string NoteName(int number)
    {
        string text = number.ToString(CultureInfo.InvariantCulture);
        if (number is < 0 or > 127)
            return text;

        string[] names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
        return names[number % 12] + ((number / 12) - 1).ToString(CultureInfo.InvariantCulture) + " (" + text + ")";
    }

    private static ControlSettingsEdit Accept(ControlSettings next)
    {
        string? error = Check(next);
        return error is null ? ControlSettingsEdit.Accept(next) : ControlSettingsEdit.Refuse(error);
    }

    private static string Label(string? name, string id) => string.IsNullOrWhiteSpace(name) ? id : name;

    private static string? SavedName(ControlSettings settings, string id) =>
        settings.MidiInputDeviceNames.FirstOrDefault(pair => string.Equals(pair.Key, id, StringComparison.OrdinalIgnoreCase)).Value;
}
