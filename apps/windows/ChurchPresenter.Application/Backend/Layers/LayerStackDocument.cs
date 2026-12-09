using System.Text.Json.Serialization;

using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Backend.Layers;

/// <summary>
/// JSON shape of the <c>layerStack</c> section of Configurations/Output.json.
/// Schema: <c>schemas/output.layer-stack.schema.json</c>.
/// </summary>
public sealed class LayerStackDocument
{
    /// <summary>Edit counter.</summary>
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    /// <summary>Visual layers from bottom to top. Mask is last.</summary>
    [JsonPropertyName("layers")]
    public List<LayerDocumentEntry> Layers { get; set; } = new();

    /// <summary>
    /// The removed <c>audioEnabled</c> field, read only for the one-time migration to Configurations/Audio.json (I161):
    /// <c>false</c> becomes the audio bin route off. Never written: <see cref="FromDefinition"/> leaves it null, and the
    /// migration sets it to null before it saves.
    /// </summary>
    [JsonPropertyName("audioEnabled")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? LegacyAudioEnabled { get; set; }

    /// <summary>
    /// Default target layer per content kind: key is a content kind name (Slide, Media, LiveVideo, Prop, Message), value a layer id.
    /// Null or empty means every kind uses its built-in layer (C741).
    /// </summary>
    [JsonPropertyName("defaultTargets")]
    public Dictionary<string, string>? DefaultTargets { get; set; }

    /// <summary>
    /// Converts a document to a stack. The audio lane is fixed (the default Audio layer, always enabled); audio routing lives in Audio.json (I161).
    /// Ensures (I152): a stack only when <see cref="LayerStackDefinition.TryCreate"/> accepts it. Unknown enum text,
    /// an unknown content kind name in defaultTargets, or a missing builtInKind on a built-in id, gives InvalidDocument. A stack that fails validation also gives
    /// InvalidDocument; its message names the validation code.
    /// </summary>
    public static LayerStackResult ToDefinition(LayerStackDocument doc)
    {
        if (doc?.Layers is null)
            return Invalid("The document has no layers list.");

        List<LayerDefinition> visual = [];
        foreach (LayerDocumentEntry? entry in doc.Layers)
        {
            LayerDefinition? layer = entry is null ? null : TryConvert(entry);
            if (layer is null)
                return Invalid($"Layer entry '{entry?.Id}' has unknown enum text, a missing builtInKind, or is null.");

            visual.Add(layer);
        }

        LayerDefinition audio = LayerStackDefaults.CreateBuiltIn(OutputLayerKind.Audio);
        if (!TryParseTargets(doc.DefaultTargets, out Dictionary<LayerContentKinds, LayerId> targets))
            return Invalid("defaultTargets has an unknown content kind name, a duplicate kind, or an empty layer id.");

        LayerStackResult result = LayerStackDefinition.TryCreate(doc.Version, visual, audio, targets);
        return result.IsSuccess
            ? result
            : Invalid($"{result.Error!.Code}: {result.Error.Message}");
    }

    /// <summary>
    /// Converts a stack to a document.
    /// Ensures: <c>ToDefinition(FromDefinition(s))</c> gives a stack with the same Version, the same audio lane, and
    /// equal <see cref="LayerDefinition"/> records in the same order, and equal default targets.
    /// </summary>
    public static LayerStackDocument FromDefinition(LayerStackDefinition stack)
    {
        ArgumentNullException.ThrowIfNull(stack);

        return new LayerStackDocument
        {
            Version = stack.Version,
            Layers = stack.VisualBottomToTop.Select(ToEntry).ToList(),
            DefaultTargets = stack.DefaultTargets.Count == 0
                ? null
                : stack.DefaultTargets.ToDictionary(static pair => pair.Key.ToString(), static pair => pair.Value.Value),
        };
    }

    private static LayerStackResult Invalid(string message) =>
        LayerStackResult.Fail(LayerStackErrorCode.InvalidDocument, null, message);

    private static LayerDocumentEntry ToEntry(LayerDefinition layer) => new()
    {
        Id = layer.Id.Value,
        Name = layer.Name,
        BuiltInKind = layer.BuiltInKind?.ToString(),
        Accepts = Enum.GetValues<LayerContentKinds>()
            .Where(kind => kind != LayerContentKinds.None && layer.Accepts.HasFlag(kind))
            .Select(static kind => kind.ToString())
            .ToList(),
        Occupancy = layer.Occupancy.ToString(),
        Enabled = layer.IsEnabled,
        VisibleByDefaultInLooks = layer.VisibleByDefaultInLooks,
        Opacity = layer.Opacity,
        BlendMode = layer.BlendMode.ToString(),
        DefaultTransitionId = layer.DefaultTransitionId,
        SlideMediaLayerId = layer.SlideMediaLayerId?.Value,
    };

    // Null when the entry has unknown enum text or lacks builtInKind on a built-in id.
    private static LayerDefinition? TryConvert(LayerDocumentEntry entry)
    {
        var id = new LayerId(entry.Id);
        OutputLayerKind? kind = null;
        if (entry.BuiltInKind is not null)
        {
            if (!TryParseName(entry.BuiltInKind, out OutputLayerKind parsedKind))
                return null;

            kind = parsedKind;
        }
        else if (id.IsBuiltIn)
        {
            return null;
        }

        if (!TryParseAccepts(entry.Accepts, out LayerContentKinds accepts)
            || !TryParseName(entry.Occupancy, out LayerOccupancy occupancy)
            || !TryParseName(entry.BlendMode, out LayerBlendMode blend))
        {
            return null;
        }

        return new LayerDefinition
        {
            Id = id,
            Name = entry.Name,
            BuiltInKind = kind,
            Accepts = accepts,
            Occupancy = occupancy,
            IsEnabled = entry.Enabled,
            VisibleByDefaultInLooks = entry.VisibleByDefaultInLooks,
            Opacity = entry.Opacity,
            BlendMode = blend,
            DefaultTransitionId = entry.DefaultTransitionId,
            SlideMediaLayerId = entry.SlideMediaLayerId is null ? null : new LayerId(entry.SlideMediaLayerId),
        };
    }

    private static bool TryParseTargets(Dictionary<string, string>? source, out Dictionary<LayerContentKinds, LayerId> targets)
    {
        targets = [];
        foreach ((string name, string? layer) in source ?? [])
        {
            if (!TryParseName(name, out LayerContentKinds kind) || string.IsNullOrWhiteSpace(layer) || !targets.TryAdd(kind, new LayerId(layer)))
                return false;
        }

        return true;
    }

    private static bool TryParseAccepts(IEnumerable<string>? names, out LayerContentKinds accepts)
    {
        accepts = LayerContentKinds.None;
        foreach (string name in names ?? [])
        {
            if (!TryParseName(name, out LayerContentKinds kind))
                return false;

            accepts |= kind;
        }

        return true;
    }

    // Only enum names parse. Numbers and unknown text do not.
    private static bool TryParseName<T>(string? text, out T value) where T : struct, Enum
    {
        value = default;
        foreach (string name in Enum.GetNames<T>())
        {
            if (string.Equals(name, text, StringComparison.OrdinalIgnoreCase))
            {
                value = Enum.Parse<T>(name);
                return true;
            }
        }

        return false;
    }
}

/// <summary>One visual layer in <see cref="LayerStackDocument"/>.</summary>
public sealed class LayerDocumentEntry
{
    /// <summary>Layer id.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Operator-facing name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Built-in role name (an OutputLayerKind name), or null for a custom layer.</summary>
    [JsonPropertyName("builtInKind")]
    public string? BuiltInKind { get; set; }

    /// <summary>Accepted content kinds as names of <see cref="LayerContentKinds"/> flags.</summary>
    [JsonPropertyName("accepts")]
    public List<string> Accepts { get; set; } = new();

    /// <summary>Occupancy: "Single" or "Multi".</summary>
    [JsonPropertyName("occupancy")]
    public string Occupancy { get; set; } = "Single";

    /// <summary>Whether the layer is enabled.</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>Whether a new Look shows this layer.</summary>
    [JsonPropertyName("visibleByDefaultInLooks")]
    public bool VisibleByDefaultInLooks { get; set; } = true;

    /// <summary>Opacity from 0 to 1.</summary>
    [JsonPropertyName("opacity")]
    public double Opacity { get; set; } = 1.0;

    /// <summary>Blend mode name.</summary>
    [JsonPropertyName("blendMode")]
    public string BlendMode { get; set; } = "Normal";

    /// <summary>A TransitionCatalog id, or null for the global fallback.</summary>
    [JsonPropertyName("defaultTransitionId")]
    public string? DefaultTransitionId { get; set; }

    /// <summary>Id of the layer that receives the slide background media, or null. See I152, I160.</summary>
    [JsonPropertyName("slideMediaLayerId")]
    public string? SlideMediaLayerId { get; set; }
}
