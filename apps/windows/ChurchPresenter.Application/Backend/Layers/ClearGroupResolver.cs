using ChurchPresenter.Models.Output;

namespace ChurchPresenter.Backend.Layers;

/// <summary>Turns clear groups and Clear All into layer ids for a stack.</summary>
public static class ClearGroupResolver
{
    // What a scope clears: one built-in layer, custom layers that accept some kinds, and maybe the audio lane.
    private readonly record struct ScopeRule(string? BuiltIn, LayerContentKinds CustomKinds, bool IncludesAudio);

    private static ScopeRule RuleOf(OutputClearScope scope) => scope switch
    {
        OutputClearScope.Presentation => new(BuiltInLayerIds.Slide, LayerContentKinds.Slide, false),
        OutputClearScope.Announcements => new(BuiltInLayerIds.Announcements, LayerContentKinds.None, false),
        OutputClearScope.PresentationMedia => new(BuiltInLayerIds.Media, LayerContentKinds.Media | LayerContentKinds.Image, true),
        OutputClearScope.VideoInput => new(BuiltInLayerIds.LiveVideo, LayerContentKinds.LiveVideo, false),
        OutputClearScope.Props => new(BuiltInLayerIds.Props, LayerContentKinds.Prop, false),
        OutputClearScope.Messages => new(BuiltInLayerIds.Messages, LayerContentKinds.Message, false),
        OutputClearScope.Music or OutputClearScope.AudioEffects => new(null, LayerContentKinds.None, true),
        _ => new(null, LayerContentKinds.None, false),
    };

    private static bool Matches(ScopeRule rule, LayerDefinition layer, LayerStackDefinition stack) =>
        layer.Id.Value == rule.BuiltIn
        || (!layer.IsBuiltIn && (layer.Accepts & rule.CustomKinds) != 0)
        || (rule.IncludesAudio && layer.Id == stack.Audio.Id);

    /// <summary>
    /// Resolves the layers a clear group clears.
    /// Requires: arguments are not null.
    /// Ensures (I158): the union of the layers each Scope maps to and the explicit Layers ids that exist in the stack.
    /// Scope mapping:
    /// Presentation gives built-in slide plus every custom layer that accepts Slide;
    /// Announcements gives built-in announcements;
    /// PresentationMedia gives built-in media, every custom layer that accepts Media or Image, and the audio lane;
    /// VideoInput gives built-in live-video plus custom layers that accept LiveVideo;
    /// Props gives built-in props plus custom layers that accept Prop;
    /// Messages gives built-in messages plus custom layers that accept Message;
    /// Music and AudioEffects give the audio lane (one audio lane, so music and effects clear together, C741).
    /// Explicit Layers ids are normalized with <see cref="LayerId.TryNormalize"/>. Unknown ids and <c>mask</c> are
    /// dropped, never an error. Disabled layers are included (clearing them is a no-op). Each id appears once.
    /// Order is stack order bottom to top, audio lane last.
    /// </summary>
    public static IReadOnlyList<LayerId> Resolve(OutputLookClearGroupDefinition group, LayerStackDefinition stack)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(stack);

        ScopeRule[] rules = (group.Scopes ?? []).Select(RuleOf).ToArray();
        HashSet<LayerId> explicitIds = NormalizeExplicit(group.Layers);

        return AllInStackOrder(stack)
            .Where(layer => layer.Id.Value != BuiltInLayerIds.Mask)
            .Where(layer => explicitIds.Contains(layer.Id) || rules.Any(rule => Matches(rule, layer, stack)))
            .Select(static layer => layer.Id)
            .ToList();
    }

    /// <summary>
    /// Resolves Clear All.
    /// Requires: <paramref name="stack"/> is not null.
    /// Ensures (I158): every layer in the stack, including disabled layers and the audio lane, except Mask.
    /// Order is stack order, audio last. Replaces the hard-coded list of C109.
    /// </summary>
    public static IReadOnlyList<LayerId> ClearAll(LayerStackDefinition stack)
    {
        ArgumentNullException.ThrowIfNull(stack);

        return AllInStackOrder(stack)
            .Where(static layer => layer.Id.Value != BuiltInLayerIds.Mask)
            .Select(static layer => layer.Id)
            .ToList();
    }

    private static IEnumerable<LayerDefinition> AllInStackOrder(LayerStackDefinition stack) =>
        stack.VisualBottomToTop.Append(stack.Audio);

    private static HashSet<LayerId> NormalizeExplicit(IEnumerable<string>? raw)
    {
        HashSet<LayerId> ids = [];
        foreach (string text in raw ?? [])
        {
            if (LayerId.TryNormalize(text, out LayerId id))
                ids.Add(id);
        }

        return ids;
    }
}
