using ChurchPresenter.Backend.Layers;
using System.Text.Json.Serialization;

namespace ChurchPresenter.Backend.Audio;

/// <summary>
/// JSON shape of Configurations/Audio.json. Schema: <c>schemas/configurations.audio.schema.json</c>.
/// A route value is an output id or <see cref="Off"/>. <see cref="Version"/> 0 means "no file was loaded" (a stored file has 1 or more);
/// the routing service uses it to run the one-time migration from the old layer-stack <c>audioEnabled</c> field.
/// </summary>
public sealed class AudioRoutingDocument
{
    /// <summary>Route value that means off.</summary>
    public const string Off = "off";

    /// <summary>Edit counter; 0 only for a document that was not read from disk.</summary>
    [JsonPropertyName("version")]
    public int Version { get; set; }

    /// <summary>Outputs in operator order; Main first.</summary>
    [JsonPropertyName("outputs")]
    public List<AudioOutputDocumentEntry> Outputs { get; set; } = new();

    /// <summary>Audio bin route: an output id or "off". Missing means Main.</summary>
    [JsonPropertyName("audioBin")]
    public string? AudioBin { get; set; }

    /// <summary>Layer id to output id or "off". Layers not listed play on Main.</summary>
    [JsonPropertyName("layerRoutes")]
    public Dictionary<string, string>? LayerRoutes { get; set; }

    /// <summary>
    /// Ensures: a definition only when every output id, layer id (<c>LayerId.TryNormalize</c>) and route value parses and
    /// <see cref="AudioRoutingDefinition.TryCreate"/> accepts the result; otherwise <see cref="AudioRoutingErrorCode.InvalidDocument"/>
    /// whose message gives the reason (a TryCreate failure names its code). A missing <see cref="AudioBin"/> is Main.
    /// </summary>
    public static AudioRoutingResult ToDefinition(AudioRoutingDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);

        string? reason = ParseOutputs(doc, out List<AudioOutputDefinition> outputs);
        if (reason is not null)
            return Invalid(reason);

        if (!TryParseRoute(doc.AudioBin, out AudioOutputId? audioBin))
            return Invalid($"audioBin '{doc.AudioBin}' is not valid.");

        reason = ParseRoutes(doc, out Dictionary<LayerId, AudioOutputId?> routes);
        if (reason is not null)
            return Invalid(reason);

        AudioRoutingResult created = AudioRoutingDefinition.TryCreate(doc.Version, outputs, audioBin, routes);
        return created.IsSuccess ? created : Invalid($"{created.Error!.Code}: {created.Error.Message}");
    }

    private static string? ParseOutputs(AudioRoutingDocument doc, out List<AudioOutputDefinition> outputs)
    {
        outputs = [];
        foreach (AudioOutputDocumentEntry? entry in doc.Outputs ?? [])
        {
            if (entry is null || !AudioOutputId.TryNormalize(entry.Id, out AudioOutputId id))
                return $"Output id '{entry?.Id}' is not valid.";

            outputs.Add(new AudioOutputDefinition { Id = id, Name = entry.Name ?? string.Empty, Volume = entry.Volume });
        }

        return null;
    }

    private static string? ParseRoutes(AudioRoutingDocument doc, out Dictionary<LayerId, AudioOutputId?> routes)
    {
        routes = [];
        foreach ((string key, string value) in doc.LayerRoutes ?? [])
        {
            if (!LayerId.TryNormalize(key, out LayerId layer))
                return $"Layer id '{key}' is not valid.";

            if (!TryParseRoute(value, out AudioOutputId? route))
                return $"Route '{value}' of layer '{key}' is not valid.";

            routes[layer] = route;
        }

        return null;
    }

    /// <summary>
    /// Ensures: <c>ToDefinition(FromDefinition(r))</c> equals <paramref name="routing"/> in Version, outputs (in order), audio bin
    /// and layer routes. Off is written as "off"; <see cref="LayerRoutes"/> is null when there are no routes.
    /// </summary>
    public static AudioRoutingDocument FromDefinition(AudioRoutingDefinition routing)
    {
        ArgumentNullException.ThrowIfNull(routing);
        return new AudioRoutingDocument
        {
            Version = routing.Version,
            Outputs = routing.Outputs
                .Select(static o => new AudioOutputDocumentEntry { Id = o.Id.Value, Name = o.Name, Volume = o.Volume })
                .ToList(),
            AudioBin = Write(routing.AudioBin),
            LayerRoutes = routing.LayerRoutes.Count == 0
                ? null
                : routing.LayerRoutes.ToDictionary(static pair => pair.Key.Value, static pair => Write(pair.Value), StringComparer.Ordinal),
        };
    }

    private static string Write(AudioOutputId? route) => route is { } id ? id.Value : Off;

    // Missing text is Main; "off" is null (off); anything else must be an output id.
    private static bool TryParseRoute(string? text, out AudioOutputId? route)
    {
        route = null;
        if (text is null)
        {
            route = AudioOutputId.Main;
            return true;
        }

        if (string.Equals(text.Trim(), Off, StringComparison.OrdinalIgnoreCase))
            return true;

        bool ok = AudioOutputId.TryNormalize(text, out AudioOutputId id);
        route = ok ? id : null;
        return ok;
    }

    private static AudioRoutingResult Invalid(string reason) =>
        AudioRoutingResult.Fail(AudioRoutingErrorCode.InvalidDocument, reason);
}

/// <summary>One output in Audio.json.</summary>
public sealed class AudioOutputDocumentEntry
{
    /// <summary><c>main</c> or <c>output-[a-z0-9-]{1,40}</c>.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Operator name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Output volume, 0 to 1.</summary>
    [JsonPropertyName("volume")]
    public double Volume { get; set; } = 1d;
}
