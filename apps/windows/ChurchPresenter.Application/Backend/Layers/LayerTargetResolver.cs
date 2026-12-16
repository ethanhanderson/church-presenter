namespace ChurchPresenter.Backend.Layers;

/// <summary>Failure codes for choosing a target layer.</summary>
public enum LayerTargetErrorCode
{
    /// <summary>The layer id is not in the stack.</summary>
    UnknownLayer,

    /// <summary>The layer is disabled.</summary>
    LayerDisabled,

    /// <summary>The layer does not accept this content kind.</summary>
    ContentNotAccepted,

    /// <summary>The layer is the non-visual Audio lane and the content is visual, or the reverse.</summary>
    NonVisualTarget,
}

/// <summary>Result of target resolution. Exactly one of Layer and Error is set.</summary>
public sealed record LayerTargetResult(LayerId? Layer, LayerTargetErrorCode? Error);

/// <summary>Chooses the layer that receives a take.</summary>
public static class LayerTargetResolver
{
    /// <summary>
    /// Gets the built-in layer a content kind goes to when the cue names no layer.
    /// Requires: <paramref name="content"/> has exactly one flag, else ArgumentException.
    /// Ensures: Slide gives slide; Media and Image give media; LiveVideo gives live-video; Prop gives props;
    /// Message gives messages; Mask gives mask; Audio gives audio.
    /// </summary>
    public static LayerId DefaultFor(LayerContentKinds content) => new(content switch
    {
        LayerContentKinds.Slide => BuiltInLayerIds.Slide,
        LayerContentKinds.Media or LayerContentKinds.Image => BuiltInLayerIds.Media,
        LayerContentKinds.LiveVideo => BuiltInLayerIds.LiveVideo,
        LayerContentKinds.Prop => BuiltInLayerIds.Props,
        LayerContentKinds.Message => BuiltInLayerIds.Messages,
        LayerContentKinds.Mask => BuiltInLayerIds.Mask,
        LayerContentKinds.Audio => BuiltInLayerIds.Audio,
        _ => throw new ArgumentException($"Content must be exactly one known kind, got '{content}'.", nameof(content)),
    });

    /// <summary>
    /// Gets the layer a content kind goes to when the cue names no layer, for a given stack.
    /// Requires: <paramref name="content"/> has exactly one flag, else ArgumentException.
    /// Ensures (C741): the stack's <see cref="LayerStackDefinition.DefaultTargets"/> entry for the kind when set (Image uses the
    /// Media entry), else <see cref="DefaultFor(LayerContentKinds)"/>. The layer may be disabled; <see cref="Resolve"/> then
    /// gives LayerDisabled (I153).
    /// </summary>
    public static LayerId DefaultFor(LayerStackDefinition stack, LayerContentKinds content)
    {
        ArgumentNullException.ThrowIfNull(stack);
        LayerId builtIn = DefaultFor(content);
        LayerContentKinds key = content == LayerContentKinds.Image ? LayerContentKinds.Media : content;
        return stack.DefaultTargets.TryGetValue(key, out LayerId chosen) ? chosen : builtIn;
    }

    /// <summary>The flags a layer must accept to be the default target of a kind. Media needs Media and Image.</summary>
    public static LayerContentKinds RequiredAccepts(LayerContentKinds kind) =>
        kind == LayerContentKinds.Media ? LayerContentKinds.Media | LayerContentKinds.Image : kind;

    /// <summary>
    /// Resolves the target layer for a take.
    /// Requires: <paramref name="content"/> has exactly one flag, else ArgumentException.
    /// Ensures (I153): null <paramref name="requested"/> uses <see cref="DefaultFor(LayerStackDefinition, LayerContentKinds)"/> (the stack default, C741). The result never silently
    /// moves content to another layer. A missing, disabled, or non-accepting layer gives an error. When several errors
    /// apply, the order is UnknownLayer, LayerDisabled, NonVisualTarget, ContentNotAccepted. A null
    /// <paramref name="requested"/> with a disabled default layer gives LayerDisabled (never moved).
    /// </summary>
    public static LayerTargetResult Resolve(
        LayerStackDefinition stack,
        LayerContentKinds content,
        LayerId? requested)
    {
        ArgumentNullException.ThrowIfNull(stack);

        LayerId defaultTarget = DefaultFor(stack, content);
        LayerId target = requested ?? defaultTarget;
        LayerTargetErrorCode? error = Check(stack.Find(target), content);
        return error is null ? new LayerTargetResult(target, null) : new LayerTargetResult(null, error);
    }

    private static LayerTargetErrorCode? Check(LayerDefinition? layer, LayerContentKinds content)
    {
        if (layer is null)
            return LayerTargetErrorCode.UnknownLayer;

        if (!layer.IsEnabled)
            return LayerTargetErrorCode.LayerDisabled;

        if (layer.IsVisual != (content != LayerContentKinds.Audio))
            return LayerTargetErrorCode.NonVisualTarget;

        return layer.Accepts.HasFlag(content) ? null : LayerTargetErrorCode.ContentNotAccepted;
    }
}
