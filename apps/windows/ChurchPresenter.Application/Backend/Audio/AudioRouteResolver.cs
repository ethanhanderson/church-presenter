using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.Backend.Audio;

/// <summary>Where one player's audio goes and at what output gain. A null <see cref="Output"/> means off (gain 0).</summary>
/// <param name="Output">The output, or null when the source is routed off.</param>
/// <param name="Gain">Output volume, or 0 when the output is muted or the source is off; 0 to 1. The host multiplies it with the cue volume.</param>
public readonly record struct ResolvedAudioRoute(AudioOutputId? Output, double Gain);

/// <summary>The one rule that maps a playing layer to its audio output (I161).</summary>
public static class AudioRouteResolver
{
    /// <summary>
    /// Requires: <paramref name="routing"/> and <paramref name="mutedOutputs"/> are not null.
    /// Ensures: the audio lane (<c>audio</c>) uses <see cref="AudioRoutingDefinition.AudioBin"/>; any other layer uses its
    /// <see cref="AudioRoutingDefinition.LayerRoutes"/> value, or Main when it has no key (slide-linked media and layers added
    /// later play on Main). Off gives (null, 0). Gain is the output volume, or 0 when the output is in
    /// <paramref name="mutedOutputs"/>. Never reads a Look (I101).
    /// </summary>
    public static ResolvedAudioRoute Resolve(
        AudioRoutingDefinition routing,
        IReadOnlySet<AudioOutputId> mutedOutputs,
        LayerId layer)
    {
        ArgumentNullException.ThrowIfNull(routing);
        ArgumentNullException.ThrowIfNull(mutedOutputs);

        AudioOutputId? target = RouteOf(routing, layer);
        if (target is not { } output || routing.Find(output) is not { } definition)
            return new ResolvedAudioRoute(null, 0d);

        return new ResolvedAudioRoute(output, mutedOutputs.Contains(output) ? 0d : definition.Volume);
    }

    // A layer with no key plays on Main (slide-linked media and layers added later).
    private static AudioOutputId? RouteOf(AudioRoutingDefinition routing, LayerId layer)
    {
        if (layer.Value == BuiltInLayerIds.Audio)
            return routing.AudioBin;

        return routing.LayerRoutes.TryGetValue(layer, out AudioOutputId? route) ? route : AudioOutputId.Main;
    }
}
