namespace ChurchPresenter.Backend.Layers;

/// <summary>
/// Pure edits of a layer stack.
/// Ensures (all methods): on success the Version is the input Version plus 1 and the input stack is
/// unchanged; on error there is no stack. Built-in Accepts and Occupancy never change (I152).
/// An unknown layer id gives UnknownLayer. An edit that targets the audio lane gives BuiltInChanged, except
/// <see cref="SetEnabled"/>. The default targets carry over unchanged except in <see cref="Remove"/> and <see cref="SetDefaultTarget"/>. The result always passes <see cref="LayerStackDefinition.TryCreate"/>.
/// </summary>
public static class LayerStackEdits
{
    /// <summary>Longest layer name, after trimming, that <see cref="AddCustom"/> and <see cref="Rename"/> accept.</summary>
    public const int MaxNameLength = 40;

    /// <summary>
    /// Adds a custom layer at a visual z-index.
    /// Requires: <paramref name="id"/> is a valid custom id.
    /// Ensures: the new layer is below Mask. A <paramref name="zIndex"/> outside 0 to the visual layer count gives
    /// ZIndexOutOfRange (a value equal to the count places the layer directly below Mask). An id already in the stack
    /// gives DuplicateId. Too many custom layers gives TooManyCustomLayers. A trimmed name longer than
    /// <see cref="MaxNameLength"/> gives NameTooLong; the name of another layer (case ignored) gives DuplicateName.
    /// The new layer has VisibleByDefaultInLooks equal to <paramref name="visibleByDefaultInLooks"/>.
    /// </summary>
    public static LayerStackResult AddCustom(
        LayerStackDefinition stack,
        LayerId id,
        string name,
        LayerContentKinds accepts,
        LayerOccupancy occupancy,
        int zIndex,
        bool visibleByDefaultInLooks = true)
    {
        ArgumentNullException.ThrowIfNull(stack);

        int count = stack.VisualBottomToTop.Count;
        if (zIndex < 0 || zIndex > count)
            return LayerStackResult.Fail(LayerStackErrorCode.ZIndexOutOfRange, id, $"z-index {zIndex} is outside 0 to {count}.");

        if (stack.Find(id) is not null)
            return LayerStackResult.Fail(LayerStackErrorCode.DuplicateId, id, "A layer with this id exists.");

        LayerStackResult? badName = CheckName(stack, id, name);
        if (badName is not null)
            return badName;

        var layer = new LayerDefinition
        {
            Id = id,
            Name = name?.Trim() ?? string.Empty,
            Accepts = accepts,
            Occupancy = occupancy,
            VisibleByDefaultInLooks = visibleByDefaultInLooks,
        };

        List<LayerDefinition> visual = [.. stack.VisualBottomToTop];
        visual.Insert(Math.Min(zIndex, count - 1), layer);
        return LayerStackDefinition.TryCreate(stack.Version + 1, visual, stack.Audio, stack.DefaultTargets);
    }

    /// <summary>
    /// Removes a custom layer.
    /// Ensures: a built-in layer gives BuiltInChanged (I152). When another layer names the removed layer as
    /// SlideMediaLayerId, that reference is null in the result. Every default target that names the removed layer is dropped, so that kind
    /// uses its built-in layer again (C741).
    /// </summary>
    public static LayerStackResult Remove(LayerStackDefinition stack, LayerId id)
    {
        ArgumentNullException.ThrowIfNull(stack);

        LayerDefinition? layer = stack.Find(id);
        if (layer is null)
            return Unknown(id);

        if (layer.IsBuiltIn)
            return LayerStackResult.Fail(LayerStackErrorCode.BuiltInChanged, id, "A built-in layer cannot be removed.");

        List<LayerDefinition> visual = stack.VisualBottomToTop
            .Where(candidate => candidate.Id != id)
            .Select(candidate => candidate.SlideMediaLayerId == id ? candidate with { SlideMediaLayerId = null } : candidate)
            .ToList();
        Dictionary<LayerContentKinds, LayerId> targets = stack.DefaultTargets
            .Where(pair => pair.Value != id)
            .ToDictionary(static pair => pair.Key, static pair => pair.Value);
        return LayerStackDefinition.TryCreate(stack.Version + 1, visual, stack.Audio, targets);
    }

    /// <summary>
    /// Moves a visual layer.
    /// Ensures: moving Mask, or moving a layer above Mask, gives MaskNotTop. A <paramref name="newZIndex"/> outside
    /// 0 to the visual layer count minus 1 gives ZIndexOutOfRange.
    /// </summary>
    public static LayerStackResult Move(LayerStackDefinition stack, LayerId id, int newZIndex)
    {
        ArgumentNullException.ThrowIfNull(stack);

        LayerStackResult? rejected = Reject(stack, id, allowAudio: false);
        if (rejected is not null)
            return rejected;

        if (id.Value == BuiltInLayerIds.Mask)
            return LayerStackResult.Fail(LayerStackErrorCode.MaskNotTop, id, "Mask is always the top visual layer.");

        int count = stack.VisualBottomToTop.Count;
        if (newZIndex < 0 || newZIndex >= count)
            return LayerStackResult.Fail(LayerStackErrorCode.ZIndexOutOfRange, id, $"z-index {newZIndex} is outside 0 to {count - 1}.");

        List<LayerDefinition> visual = [.. stack.VisualBottomToTop];
        LayerDefinition moved = visual[stack.ZIndexOf(id)];
        visual.RemoveAt(stack.ZIndexOf(id));
        visual.Insert(newZIndex, moved);
        return LayerStackDefinition.TryCreate(stack.Version + 1, visual, stack.Audio, stack.DefaultTargets);
    }

    /// <summary>Enables or disables a visual layer. Built-in layers may be disabled, never removed. The audio lane gives BuiltInChanged (I161).</summary>
    public static LayerStackResult SetEnabled(LayerStackDefinition stack, LayerId id, bool enabled) =>
        Update(stack, id, allowAudio: false, layer => layer with { IsEnabled = enabled });

    /// <summary>
    /// Renames a layer.
    /// Ensures: the name is trimmed. An empty or blank name gives EmptyName. A trimmed name longer than
    /// <see cref="MaxNameLength"/> gives NameTooLong; the name of another layer (case ignored) gives DuplicateName.
    /// The id, the routes, and the live content do not change.
    /// </summary>
    public static LayerStackResult Rename(LayerStackDefinition stack, LayerId id, string name)
    {
        ArgumentNullException.ThrowIfNull(stack);
        if (stack.Find(id) is not null)
        {
            LayerStackResult? badName = CheckName(stack, id, name);
            if (badName is not null)
                return badName;
        }

        return Update(stack, id, allowAudio: false, layer => layer with { Name = name?.Trim() ?? string.Empty });
    }

    // Names are checked only on add and rename, so a stored file with a long or repeated name still loads.
    private static LayerStackResult? CheckName(LayerStackDefinition stack, LayerId id, string? name)
    {
        string trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length > MaxNameLength)
            return LayerStackResult.Fail(LayerStackErrorCode.NameTooLong, id, $"The name has more than {MaxNameLength} characters.");

        bool taken = stack.VisualBottomToTop.Append(stack.Audio)
            .Any(layer => layer.Id != id && string.Equals(layer.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        return taken ? LayerStackResult.Fail(LayerStackErrorCode.DuplicateName, id, "Another layer has this name.") : null;
    }

    /// <summary>
    /// Sets opacity, blend mode, and default transition of a layer.
    /// Ensures: opacity that is NaN or outside 0 to 1 gives OpacityOutOfRange.
    /// </summary>
    public static LayerStackResult SetAppearance(
        LayerStackDefinition stack,
        LayerId id,
        double opacity,
        LayerBlendMode blend,
        string? defaultTransitionId) =>
        Update(
            stack,
            id,
            allowAudio: false,
            layer => layer with { Opacity = opacity, BlendMode = blend, DefaultTransitionId = defaultTransitionId });

    /// <summary>
    /// Sets or clears the layer that receives the slide background media of a slide layer.
    /// Ensures (I152, I160): a layer that does not accept Slide gives LinkOnNonSlideLayer. A
    /// <paramref name="mediaLayer"/> that is missing, is the layer itself, or does not accept Media or Image gives
    /// InvalidSlideMediaLayer. A disabled target is valid. Null clears the link; on a layer that does not accept Slide
    /// even null gives LinkOnNonSlideLayer.
    /// </summary>
    public static LayerStackResult SetSlideMediaLayer(LayerStackDefinition stack, LayerId id, LayerId? mediaLayer)
    {
        ArgumentNullException.ThrowIfNull(stack);

        LayerStackResult? rejected = Reject(stack, id, allowAudio: false);
        if (rejected is not null)
            return rejected;

        if (!stack.Find(id)!.Accepts.HasFlag(LayerContentKinds.Slide))
            return LayerStackResult.Fail(LayerStackErrorCode.LinkOnNonSlideLayer, id, "Only a layer that accepts Slide can link a slide media layer.");

        return Update(stack, id, allowAudio: false, layer => layer with { SlideMediaLayerId = mediaLayer });
    }

    /// <summary>
    /// Sets or clears the default target layer of a content kind (C741).
    /// Ensures: <paramref name="kind"/> outside <see cref="LayerStackDefinition.DefaultTargetKinds"/> gives
    /// InvalidDefaultTargetKind. A <paramref name="layer"/> that is not in the stack gives UnknownDefaultTarget; one that
    /// does not accept the kind gives DefaultTargetNotAccepted. A disabled layer is valid (the take fails with LayerDisabled,
    /// I153). Null, or the built-in layer of the kind, clears the entry so the kind uses its built-in layer.
    /// </summary>
    public static LayerStackResult SetDefaultTarget(LayerStackDefinition stack, LayerContentKinds kind, LayerId? layer)
    {
        ArgumentNullException.ThrowIfNull(stack);

        var targets = new Dictionary<LayerContentKinds, LayerId>(stack.DefaultTargets);
        if (layer is null || (LayerStackDefinition.DefaultTargetKinds.Contains(kind) && layer == LayerTargetResolver.DefaultFor(kind)))
            targets.Remove(kind);
        else
            targets[kind] = layer.Value;

        return LayerStackDefinition.TryCreate(stack.Version + 1, stack.VisualBottomToTop, stack.Audio, targets);
    }

    private static LayerStackResult Unknown(LayerId id) =>
        LayerStackResult.Fail(LayerStackErrorCode.UnknownLayer, id, $"Layer '{id}' is not in the stack.");

    // Returns an error for an unknown id, or for the audio lane when the edit may not touch it.
    private static LayerStackResult? Reject(LayerStackDefinition stack, LayerId id, bool allowAudio)
    {
        if (stack.Find(id) is null)
            return Unknown(id);

        return !allowAudio && id == stack.Audio.Id
            ? LayerStackResult.Fail(LayerStackErrorCode.BuiltInChanged, id, "The audio lane allows only enable and disable.")
            : null;
    }

    private static LayerStackResult Update(
        LayerStackDefinition stack,
        LayerId id,
        bool allowAudio,
        Func<LayerDefinition, LayerDefinition> change)
    {
        ArgumentNullException.ThrowIfNull(stack);

        LayerStackResult? rejected = Reject(stack, id, allowAudio);
        if (rejected is not null)
            return rejected;

        List<LayerDefinition> visual = stack.VisualBottomToTop
            .Select(layer => layer.Id == id ? change(layer) : layer)
            .ToList();
        LayerDefinition audio = stack.Audio.Id == id ? change(stack.Audio) : stack.Audio;
        return LayerStackDefinition.TryCreate(stack.Version + 1, visual, audio, stack.DefaultTargets);
    }
}
