namespace ChurchPresenter.Services.Automation;

/// <summary>Which inputs to open, and which present inputs stand in for absent stored ids.</summary>
/// <param name="OpenIds">The ids to pass to <see cref="IMidiPortService.OpenInputsAsync"/>, in settings order, without repeats.</param>
/// <param name="Aliases">Present input id to the stored id it stands in for; messages from the key are resolved as the value.</param>
/// <param name="Ambiguous">Stored ids whose name matched more than one free present input (the caller logs a warning).</param>
public sealed record MidiDeviceMatch(IReadOnlyList<string> OpenIds, IReadOnlyDictionary<string, string> Aliases, IReadOnlyList<string> Ambiguous);

/// <summary>The output a <c>midiOut</c> action without a device uses.</summary>
/// <param name="DeviceId">The output id, or null when no default is set.</param>
/// <param name="Ambiguous">True when the name matched more than one present output (the caller logs a warning).</param>
public sealed record MidiOutputMatch(string? DeviceId, bool Ambiguous);

/// <summary>
/// Pure input matching for <see cref="ControlInputService"/> (C819: the WinRT MIDI 1.0 and MIDI Services backends give the same device different ids).
/// </summary>
public static class MidiDeviceMatcher
{
    /// <summary>
    /// Ensures: each stored input id (<see cref="ControlSettings.MidiInputDeviceIds"/>, blank and repeated ids dropped) that is a present input is
    /// opened as is. A stored id that is absent and has a name (<see cref="ControlSettings.MidiInputDeviceNames"/>, else the
    /// <see cref="MidiMacroBinding.DeviceName"/> of a binding with that id) is replaced by the first present input with that name (case-insensitive)
    /// that is not itself a stored id and does not already stand in for another; among several, the lowest id by ordinal order wins and the stored id
    /// is listed in <see cref="MidiDeviceMatch.Ambiguous"/>; the replacement is opened and recorded in <see cref="MidiDeviceMatch.Aliases"/>. Any other absent id is passed through, so the port reopens it when it comes back.
    /// Ids compare case-insensitively. Never throws for null lists.
    /// </summary>
    public static MidiDeviceMatch Match(ControlSettings settings, IReadOnlyList<(string DeviceId, string Name, bool IsInput)> devices)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var inputs = (devices ?? []).Where(device => device.IsInput && !string.IsNullOrWhiteSpace(device.DeviceId)).ToList();
        var stored = (settings.MidiInputDeviceIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var storedSet = new HashSet<string>(stored, StringComparer.OrdinalIgnoreCase);
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var open = new List<string>();
        var ambiguous = new List<string>();
        foreach (string id in stored)
        {
            List<string> candidates = IsPresent(inputs, id) ? [] : Candidates(inputs, NameOf(settings, id), storedSet, aliases);
            if (candidates.Count > 1)
                ambiguous.Add(id);

            string? substitute = candidates.FirstOrDefault();
            if (substitute is not null)
                aliases[substitute] = id;

            open.Add(substitute ?? id);
        }

        return new MidiDeviceMatch(open, aliases, ambiguous);
    }

    /// <summary>
    /// Ensures: the default output to send to: <see cref="ControlSettings.MidiOutDefaultDeviceId"/> when it is a present output (or when no name is
    /// stored, so the port reports it absent); else the present output named <see cref="ControlSettings.MidiOutDefaultDeviceName"/>
    /// (case-insensitive; among several, the lowest id by ordinal order, with <see cref="MidiOutputMatch.Ambiguous"/> true); else the stored id.
    /// A null id when no default is set. Never throws.
    /// </summary>
    public static MidiOutputMatch MatchOutput(ControlSettings settings, IReadOnlyList<(string DeviceId, string Name, bool IsInput)> devices)
    {
        string? id = settings?.MidiOutDefaultDeviceId;
        if (string.IsNullOrWhiteSpace(id))
            return new MidiOutputMatch(null, false);

        var outputs = (devices ?? []).Where(device => !device.IsInput && !string.IsNullOrWhiteSpace(device.DeviceId)).ToList();
        if (IsPresent(outputs, id))
            return new MidiOutputMatch(id, false);

        List<string> candidates = Candidates(outputs, settings!.MidiOutDefaultDeviceName, new HashSet<string>(), new Dictionary<string, string>());
        return new MidiOutputMatch(candidates.FirstOrDefault() ?? id, candidates.Count > 1);
    }

    private static bool IsPresent(List<(string DeviceId, string Name, bool IsInput)> inputs, string id) =>
        inputs.Exists(device => string.Equals(device.DeviceId, id, StringComparison.OrdinalIgnoreCase));

    private static string? NameOf(ControlSettings settings, string id)
    {
        if (settings.MidiInputDeviceNames is { } names && TryName(names, id, out string? name))
            return name;

        return (settings.MidiBindings ?? [])
            .FirstOrDefault(binding => binding is { DeviceName: not null } && string.Equals(binding.DeviceId, id, StringComparison.OrdinalIgnoreCase))
            ?.DeviceName;
    }

    private static bool TryName(IReadOnlyDictionary<string, string> names, string id, out string? name)
    {
        name = names.FirstOrDefault(pair => string.Equals(pair.Key, id, StringComparison.OrdinalIgnoreCase)).Value;
        return !string.IsNullOrWhiteSpace(name);
    }

    /// <summary>The free devices with this name, sorted by id (ordinal), so the choice does not depend on enumeration order.</summary>
    private static List<string> Candidates(
        List<(string DeviceId, string Name, bool IsInput)> devices,
        string? name,
        HashSet<string> stored,
        Dictionary<string, string> aliases)
    {
        if (string.IsNullOrWhiteSpace(name))
            return [];

        return devices
            .Where(device => string.Equals(device.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(device => device.DeviceId)
            .Where(id => !stored.Contains(id) && !aliases.ContainsKey(id))
            .Order(StringComparer.Ordinal)
            .ToList();
    }
}
