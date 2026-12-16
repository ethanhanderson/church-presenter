using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Backend.Layers;

/// <summary>
/// Maps a layer to its role: the built-in <see cref="OutputLayerKind"/> that decides how its content behaves
/// (transition fallback, media transport, build steps, overlays). Live state keys by <see cref="LayerId"/>;
/// the role is only the behaviour switch.
/// </summary>
public static class LayerRoles
{
    /// <summary>
    /// Gets the role of a layer.
    /// Requires: <paramref name="layer"/> is not null.
    /// Ensures: a built-in layer returns its <see cref="LayerDefinition.BuiltInKind"/>. A custom layer returns the role
    /// of the first accepted kind in this order: Slide gives Slide; Media or Image gives Media; LiveVideo gives
    /// LiveVideo; Prop gives Props; Message gives Messages. A custom layer that accepts several kinds uses the first
    /// match, so Slide and Image give Slide. A custom layer that accepts none of these kinds (a stack that fails I152)
    /// gives Slide. The method is pure.
    /// </summary>
    public static OutputLayerKind RoleOf(LayerDefinition layer)
    {
        ArgumentNullException.ThrowIfNull(layer);

        if (layer.BuiltInKind is { } builtIn)
            return builtIn;

        LayerContentKinds accepts = layer.Accepts;
        if (accepts.HasFlag(LayerContentKinds.Slide))
            return OutputLayerKind.Slide;

        if ((accepts & (LayerContentKinds.Media | LayerContentKinds.Image)) != 0)
            return OutputLayerKind.Media;

        if (accepts.HasFlag(LayerContentKinds.LiveVideo))
            return OutputLayerKind.LiveVideo;

        if (accepts.HasFlag(LayerContentKinds.Prop))
            return OutputLayerKind.Props;

        return accepts.HasFlag(LayerContentKinds.Message) ? OutputLayerKind.Messages : OutputLayerKind.Slide;
    }

    /// <summary>
    /// Gets the role a take of <paramref name="content"/> gives to a layer.
    /// Requires: <paramref name="layer"/> is not null; <paramref name="content"/> is one flag.
    /// Ensures: a built-in layer returns its <see cref="LayerDefinition.BuiltInKind"/>. A custom layer that accepts
    /// <paramref name="content"/> returns the role of that content: Slide gives Slide; Media and Image give Media;
    /// Audio gives Audio; LiveVideo gives LiveVideo; Prop gives Props; Message gives Messages; Mask gives Mask. A custom
    /// layer that does not accept the content returns <see cref="RoleOf(LayerDefinition)"/>. So a custom layer that
    /// accepts Slide and Media is a Slide layer for a slide and a Media layer for a video (player, media transitions).
    /// The method is pure.
    /// </summary>
    public static OutputLayerKind RoleFor(LayerDefinition layer, LayerContentKinds content)
    {
        ArgumentNullException.ThrowIfNull(layer);

        if (layer.BuiltInKind is { } builtIn)
            return builtIn;

        if (content == LayerContentKinds.None || !layer.Accepts.HasFlag(content))
            return RoleOf(layer);

        return ContentRoles.TryGetValue(content, out OutputLayerKind role) ? role : RoleOf(layer);
    }

    // The role a take of one content kind gives to a custom layer that accepts it.
    private static readonly Dictionary<LayerContentKinds, OutputLayerKind> ContentRoles = new()
    {
        [LayerContentKinds.Slide] = OutputLayerKind.Slide,
        [LayerContentKinds.Media] = OutputLayerKind.Media,
        [LayerContentKinds.Image] = OutputLayerKind.Media,
        [LayerContentKinds.Audio] = OutputLayerKind.Audio,
        [LayerContentKinds.LiveVideo] = OutputLayerKind.LiveVideo,
        [LayerContentKinds.Prop] = OutputLayerKind.Props,
        [LayerContentKinds.Message] = OutputLayerKind.Messages,
        [LayerContentKinds.Mask] = OutputLayerKind.Mask,
    };

    /// <summary>
    /// Gets the role a take of <paramref name="content"/> gives to a layer id in a stack.
    /// Ensures: <see cref="RoleFor(LayerDefinition, LayerContentKinds)"/> when the id is in the stack; else the same
    /// result as <see cref="RoleOf(LayerStackDefinition, LayerId)"/>.
    /// </summary>
    public static OutputLayerKind? RoleFor(LayerStackDefinition stack, LayerId id, LayerContentKinds content)
    {
        ArgumentNullException.ThrowIfNull(stack);

        LayerDefinition? layer = stack.Find(id);
        return layer is not null ? RoleFor(layer, content) : RoleOf(stack, id);
    }

    /// <summary>
    /// Gets the role of a layer id in a stack.
    /// Requires: arguments are not null.
    /// Ensures: the role from <see cref="RoleOf(LayerDefinition)"/> when the id is in the stack; a built-in id that is
    /// not in the stack still gives its built-in role; any other id gives null.
    /// </summary>
    public static OutputLayerKind? RoleOf(LayerStackDefinition stack, LayerId id)
    {
        ArgumentNullException.ThrowIfNull(stack);

        LayerDefinition? layer = stack.Find(id);
        if (layer is not null)
            return RoleOf(layer);

        return BuiltInLayerIds.TryGetKind(id, out OutputLayerKind kind) ? kind : null;
    }
}
