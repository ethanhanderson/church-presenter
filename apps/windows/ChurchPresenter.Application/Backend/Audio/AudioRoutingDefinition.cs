using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;

using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.Backend.Audio;

/// <summary>One audio output: a named destination with an output volume. The device is machine-local (I144).</summary>
public sealed record AudioOutputDefinition
{
    /// <summary>Stable id.</summary>
    public required AudioOutputId Id { get; init; }

    /// <summary>Operator name, trimmed, 1 to <see cref="AudioRoutingDefinition.MaxNameLength"/> characters.</summary>
    public required string Name { get; init; }

    /// <summary>Output volume, 0 to 1. Multiplies the cue volume of every player routed here.</summary>
    public double Volume { get; init; } = 1d;
}

/// <summary>Why an audio routing definition or edit was refused. When several rules fail, the first code in this order wins.</summary>
public enum AudioRoutingErrorCode
{
    /// <summary>The stored document is not valid (unknown id text, wrong shape, version below 1).</summary>
    InvalidDocument,

    /// <summary>The Main output is missing, or is not the first output.</summary>
    MissingMain,

    /// <summary>An output id is not <c>main</c> or <c>output-[a-z0-9-]{1,40}</c>.</summary>
    InvalidId,

    /// <summary>Two outputs share an id.</summary>
    DuplicateId,

    /// <summary>More than <see cref="AudioRoutingDefinition.MaxOutputs"/> outputs.</summary>
    TooManyOutputs,

    /// <summary>A name is empty after trimming.</summary>
    EmptyName,

    /// <summary>A name is longer than <see cref="AudioRoutingDefinition.MaxNameLength"/> after trimming.</summary>
    NameTooLong,

    /// <summary>Two outputs share a name (case ignored).</summary>
    DuplicateName,

    /// <summary>A volume is outside 0 to 1 or is not a number.</summary>
    VolumeOutOfRange,

    /// <summary>A route names an output that is not in the list.</summary>
    UnknownOutput,

    /// <summary>A layer route key names the audio lane (the audio lane uses <see cref="AudioRoutingDefinition.AudioBin"/>).</summary>
    InvalidLayerRoute,

    /// <summary>An edit names an output that is not in the list.</summary>
    UnknownOutputEdit,

    /// <summary>An edit tries to remove the Main output.</summary>
    MainChanged,

    /// <summary>The routing service could not write Audio.json; the routing is unchanged.</summary>
    IoFailed,
}

/// <summary>A refused definition or edit.</summary>
public sealed record AudioRoutingError(AudioRoutingErrorCode Code, string Message);

/// <summary>Result of <see cref="AudioRoutingDefinition.TryCreate"/> and of every <see cref="AudioRoutingEdits"/> method.</summary>
public sealed record AudioRoutingResult
{
    /// <summary>The definition on success; null on error.</summary>
    public AudioRoutingDefinition? Routing { get; init; }

    /// <summary>The error; null on success.</summary>
    public AudioRoutingError? Error { get; init; }

    /// <summary>Whether <see cref="Routing"/> is set.</summary>
    public bool IsSuccess => Routing is not null;

    /// <summary>Creates a success result.</summary>
    public static AudioRoutingResult Ok(AudioRoutingDefinition routing) => new() { Routing = routing };

    /// <summary>Creates an error result.</summary>
    public static AudioRoutingResult Fail(AudioRoutingErrorCode code, string message) => new() { Error = new AudioRoutingError(code, message) };
}

/// <summary>
/// Audio routing (I180): the audio outputs and which output each audio source plays on. ProPresenter routes channels
/// through a matrix; Windows <c>MediaPlayer</c> plays to one device, so each source plays on exactly one output or is off.
/// Gap: C744 (no channel matrix, no fan-out to several outputs, no output delay).
/// Sources: the audio lane (audio bin cues) through <see cref="AudioBin"/>, and every other layer that plays media
/// (video audio follows its layer) through <see cref="LayerRoutes"/>. A layer without a route plays on Main.
/// Looks never read or change this (I101). Stored in Configurations/Audio.json (schema <c>schemas/configurations.audio.schema.json</c>).
/// </summary>
public sealed class AudioRoutingDefinition
{
    /// <summary>Most outputs, Main included.</summary>
    public const int MaxOutputs = 8;

    /// <summary>Longest output name after trimming.</summary>
    public const int MaxNameLength = 40;

    private AudioRoutingDefinition(
        int version,
        IReadOnlyList<AudioOutputDefinition> outputs,
        AudioOutputId? audioBin,
        IReadOnlyDictionary<LayerId, AudioOutputId?> layerRoutes)
    {
        Version = version;
        Outputs = outputs;
        AudioBin = audioBin;
        LayerRoutes = layerRoutes;
    }

    /// <summary>Edit counter, 1 or more.</summary>
    public int Version { get; }

    /// <summary>Outputs in operator order; Main is first.</summary>
    public IReadOnlyList<AudioOutputDefinition> Outputs { get; }

    /// <summary>Output of the audio lane (audio bin cues); null means off (the cue takes, nothing is heard).</summary>
    public AudioOutputId? AudioBin { get; }

    /// <summary>Output per media-playing layer; a null value means off. A layer that is not a key plays on Main.</summary>
    public IReadOnlyDictionary<LayerId, AudioOutputId?> LayerRoutes { get; }

    /// <summary>
    /// Ensures: a definition only when every rule holds, checked in <see cref="AudioRoutingErrorCode"/> order:
    /// version 1 or more (else InvalidDocument); Main first and present; ids valid and unique; at most <see cref="MaxOutputs"/>;
    /// names trimmed, non-empty, at most <see cref="MaxNameLength"/>, unique (case ignored); volumes finite and 0 to 1;
    /// <paramref name="audioBin"/> and every route value null or a listed output; no route key equal to the audio lane id.
    /// Names are stored trimmed. The lists are copied, so later changes to the arguments do not change the definition.
    /// </summary>
    public static AudioRoutingResult TryCreate(
        int version,
        IReadOnlyList<AudioOutputDefinition> outputs,
        AudioOutputId? audioBin,
        IReadOnlyDictionary<LayerId, AudioOutputId?>? layerRoutes = null)
    {
        ArgumentNullException.ThrowIfNull(outputs);
        IReadOnlyDictionary<LayerId, AudioOutputId?> routes = layerRoutes ?? new Dictionary<LayerId, AudioOutputId?>();

        // Each rule group runs in enum order, so the first failing code wins.
        AudioRoutingError? error = version < 1
            ? Error(AudioRoutingErrorCode.InvalidDocument, "The version must be 1 or more.")
            : CheckOutputList(outputs) ?? CheckNames(outputs) ?? CheckVolumes(outputs) ?? CheckRoutes(outputs, audioBin, routes);
        if (error is not null)
            return AudioRoutingResult.Fail(error.Code, error.Message);

        // Copies, so later changes to the arguments never reach the definition.
        List<AudioOutputDefinition> copy = outputs.Select(static o => o with { Name = (o.Name ?? string.Empty).Trim() }).ToList();
        var routeCopy = new Dictionary<LayerId, AudioOutputId?>(routes);
        return AudioRoutingResult.Ok(CreateUnchecked(
            version,
            copy.AsReadOnly(),
            audioBin,
            new ReadOnlyDictionary<LayerId, AudioOutputId?>(routeCopy)));
    }

    /// <summary>Ensures: version 1; one output Main named "Main" at volume 1; audio bin on Main; no layer routes.</summary>
    public static AudioRoutingDefinition CreateDefault() =>
        CreateUnchecked(
            1,
            new List<AudioOutputDefinition> { new() { Id = AudioOutputId.Main, Name = "Main", Volume = 1d } }.AsReadOnly(),
            AudioOutputId.Main,
            new ReadOnlyDictionary<LayerId, AudioOutputId?>(new Dictionary<LayerId, AudioOutputId?>()));

    /// <summary>Ensures: the output with <paramref name="id"/>, or null.</summary>
    public AudioOutputDefinition? Find(AudioOutputId id) =>
        Outputs.FirstOrDefault(o => o.Id == id);

    private static AudioRoutingError Error(AudioRoutingErrorCode code, string message) => new(code, message);

    private static AudioRoutingError? CheckOutputList(IReadOnlyList<AudioOutputDefinition> outputs)
    {
        if (outputs.Count == 0 || !outputs[0].Id.IsMain)
            return Error(AudioRoutingErrorCode.MissingMain, "The Main output must be the first output.");

        foreach (AudioOutputDefinition output in outputs)
        {
            bool valid = AudioOutputId.TryNormalize(output.Id.Value, out AudioOutputId normal) && normal.Value == output.Id.Value;
            if (!valid)
                return Error(AudioRoutingErrorCode.InvalidId, $"'{output.Id.Value}' is not a valid output id.");
        }

        if (outputs.Select(static o => o.Id.Value).Distinct(StringComparer.Ordinal).Count() != outputs.Count)
            return Error(AudioRoutingErrorCode.DuplicateId, "Two outputs share an id.");

        return outputs.Count > MaxOutputs
            ? Error(AudioRoutingErrorCode.TooManyOutputs, $"There can be at most {MaxOutputs} outputs.")
            : null;
    }

    private static AudioRoutingError? CheckNames(IReadOnlyList<AudioOutputDefinition> outputs)
    {
        string[] names = outputs.Select(static o => (o.Name ?? string.Empty).Trim()).ToArray();
        if (names.Any(static n => n.Length == 0))
            return Error(AudioRoutingErrorCode.EmptyName, "An output name is empty.");

        if (names.Any(static n => n.Length > MaxNameLength))
            return Error(AudioRoutingErrorCode.NameTooLong, $"An output name is longer than {MaxNameLength} characters.");

        return names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length
            ? Error(AudioRoutingErrorCode.DuplicateName, "Two outputs share a name.")
            : null;
    }

    private static AudioRoutingError? CheckVolumes(IReadOnlyList<AudioOutputDefinition> outputs) =>
        outputs.Any(static o => !double.IsFinite(o.Volume) || o.Volume < 0d || o.Volume > 1d)
            ? Error(AudioRoutingErrorCode.VolumeOutOfRange, "An output volume must be from 0 to 1.")
            : null;

    private static AudioRoutingError? CheckRoutes(
        IReadOnlyList<AudioOutputDefinition> outputs,
        AudioOutputId? audioBin,
        IReadOnlyDictionary<LayerId, AudioOutputId?> routes)
    {
        HashSet<string> ids = outputs.Select(static o => o.Id.Value).ToHashSet(StringComparer.Ordinal);
        bool unknown = (audioBin is { } bin && !ids.Contains(bin.Value))
            || routes.Values.Any(value => value is { } id && !ids.Contains(id.Value));
        if (unknown)
            return Error(AudioRoutingErrorCode.UnknownOutput, "A route names an output that is not in the list.");

        return routes.Keys.Any(static key => key.Value == BuiltInLayerIds.Audio)
            ? Error(AudioRoutingErrorCode.InvalidLayerRoute, "The audio lane is routed through the audio bin, not a layer route.")
            : null;
    }

    /// <summary>Requires: the arguments already passed every <see cref="TryCreate"/> rule. Only <see cref="TryCreate"/> calls this.</summary>
    private static AudioRoutingDefinition CreateUnchecked(
        int version,
        IReadOnlyList<AudioOutputDefinition> outputs,
        AudioOutputId? audioBin,
        IReadOnlyDictionary<LayerId, AudioOutputId?> layerRoutes) =>
        new(version, outputs, audioBin, layerRoutes);
}

/// <summary>
/// Pure edits of audio routing. Ensures (all methods): on success Version is the input Version plus 1 and the input is
/// unchanged; the result always passes <see cref="AudioRoutingDefinition.TryCreate"/>. An unknown output id gives
/// <see cref="AudioRoutingErrorCode.UnknownOutputEdit"/>.
/// </summary>
public static class AudioRoutingEdits
{
    // Longest id text after "output-".
    private const int MaxIdTail = 40;

    /// <summary>
    /// Ensures: appends an output with a new id <c>output-{slug of name}</c> (a number suffix keeps it unique; a name with no
    /// slug characters gives <c>output-1</c>, <c>output-2</c>, ...) and volume 1. Name rules as in TryCreate; a full list gives TooManyOutputs.
    /// </summary>
    public static AudioRoutingResult AddOutput(AudioRoutingDefinition routing, string name)
    {
        ArgumentNullException.ThrowIfNull(routing);
        string text = name ?? string.Empty;
        var added = new AudioOutputDefinition { Id = NewId(routing, text), Name = text, Volume = 1d };
        return Rebuild(routing, [.. routing.Outputs, added], routing.AudioBin, routing.LayerRoutes);
    }

    /// <summary>Ensures: renames the output (Main may be renamed; its id never changes). Name rules as in TryCreate.</summary>
    public static AudioRoutingResult RenameOutput(AudioRoutingDefinition routing, AudioOutputId id, string name) =>
        ChangeOutput(routing, id, o => o with { Name = name ?? string.Empty });

    /// <summary>Ensures: sets the output volume; outside 0 to 1 gives VolumeOutOfRange.</summary>
    public static AudioRoutingResult SetVolume(AudioRoutingDefinition routing, AudioOutputId id, double volume) =>
        ChangeOutput(routing, id, o => o with { Volume = volume });

    /// <summary>
    /// Ensures: removes the output; Main gives MainChanged. The audio bin and every layer route that named it move to
    /// Main in the same edit (never to off); a layer route that moves to Main loses its key.
    /// </summary>
    public static AudioRoutingResult RemoveOutput(AudioRoutingDefinition routing, AudioOutputId id)
    {
        ArgumentNullException.ThrowIfNull(routing);
        if (id.IsMain)
            return AudioRoutingResult.Fail(AudioRoutingErrorCode.MainChanged, "The Main output cannot be removed.");

        if (routing.Find(id) is null)
            return Unknown(id);

        AudioOutputId? bin = routing.AudioBin == id ? AudioOutputId.Main : routing.AudioBin;
        Dictionary<LayerId, AudioOutputId?> routes = routing.LayerRoutes
            .Where(pair => pair.Value != id)
            .ToDictionary(static pair => pair.Key, static pair => pair.Value);
        return Rebuild(routing, routing.Outputs.Where(o => o.Id != id).ToList(), bin, routes);
    }

    /// <summary>Ensures: sets the audio bin route; null is off; an unknown output gives UnknownOutput.</summary>
    public static AudioRoutingResult SetAudioBin(AudioRoutingDefinition routing, AudioOutputId? output)
    {
        ArgumentNullException.ThrowIfNull(routing);
        return Rebuild(routing, routing.Outputs, output, routing.LayerRoutes);
    }

    /// <summary>
    /// Ensures: sets the route of <paramref name="layer"/>; null is off. Routing a layer to Main removes its key (Main is
    /// the default), so a stored file lists only layers that differ. The audio lane gives InvalidLayerRoute; an unknown
    /// output gives UnknownOutput.
    /// </summary>
    public static AudioRoutingResult SetLayerRoute(AudioRoutingDefinition routing, LayerId layer, AudioOutputId? output)
    {
        ArgumentNullException.ThrowIfNull(routing);
        if (layer.Value == BuiltInLayerIds.Audio)
            return AudioRoutingResult.Fail(AudioRoutingErrorCode.InvalidLayerRoute, "The audio lane is routed through the audio bin.");

        if (output is { } target && routing.Find(target) is null)
            return AudioRoutingResult.Fail(AudioRoutingErrorCode.UnknownOutput, $"The output '{target.Value}' is not in the list.");

        var routes = new Dictionary<LayerId, AudioOutputId?>(routing.LayerRoutes);
        if (output == AudioOutputId.Main)
            routes.Remove(layer);
        else
            routes[layer] = output;

        return Rebuild(routing, routing.Outputs, routing.AudioBin, routes);
    }

    private static AudioRoutingResult ChangeOutput(
        AudioRoutingDefinition routing,
        AudioOutputId id,
        Func<AudioOutputDefinition, AudioOutputDefinition> change)
    {
        ArgumentNullException.ThrowIfNull(routing);
        if (routing.Find(id) is null)
            return Unknown(id);

        List<AudioOutputDefinition> outputs = routing.Outputs.Select(o => o.Id == id ? change(o) : o).ToList();
        return Rebuild(routing, outputs, routing.AudioBin, routing.LayerRoutes);
    }

    // Every edit goes through TryCreate, so an edit result always passes the definition rules.
    private static AudioRoutingResult Rebuild(
        AudioRoutingDefinition routing,
        IReadOnlyList<AudioOutputDefinition> outputs,
        AudioOutputId? audioBin,
        IReadOnlyDictionary<LayerId, AudioOutputId?> routes) =>
        AudioRoutingDefinition.TryCreate(routing.Version + 1, outputs, audioBin, routes);

    private static AudioRoutingResult Unknown(AudioOutputId id) =>
        AudioRoutingResult.Fail(AudioRoutingErrorCode.UnknownOutputEdit, $"The output '{id.Value}' does not exist.");

    private static AudioOutputId NewId(AudioRoutingDefinition routing, string name)
    {
        string slug = Slug(name);
        for (int n = 1; ; n++)
        {
            string number = n.ToString(CultureInfo.InvariantCulture);
            string tail = slug.Length == 0 ? number
                : n == 1 ? Shorten(slug, MaxIdTail)
                : Shorten(slug, MaxIdTail - number.Length - 1) + "-" + number;
            var id = new AudioOutputId("output-" + tail);
            if (routing.Find(id) is null)
                return id;
        }
    }

    private static string Shorten(string slug, int max) => slug.Length > max ? slug[..max].TrimEnd('-') : slug;

    private static string Slug(string name)
    {
        var builder = new StringBuilder();
        foreach (char c in name.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
                builder.Append(c);
            else if (builder.Length > 0 && builder[^1] != '-')
                builder.Append('-');
        }

        // A name such as "Output 2" must give "output-2", not "output-output-2": the id already starts with "output-".
        string slug = builder.ToString().Trim('-');
        return slug == "output" ? string.Empty
            : slug.StartsWith("output-", StringComparison.Ordinal) ? slug["output-".Length..]
            : slug;
    }
}
