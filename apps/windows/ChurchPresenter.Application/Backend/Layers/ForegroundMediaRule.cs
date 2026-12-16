using ChurchPresenter.Backend.Media;

namespace ChurchPresenter.Backend.Layers;

/// <summary>Rule for foreground media that a slide layer linked to a media layer.</summary>
public static class ForegroundMediaRule
{
    /// <summary>
    /// Gets the layers to clear when a slide is taken on a slide layer.
    /// Requires: <paramref name="slideLayer"/> is in the stack, else ArgumentException.
    /// Ensures (I160): when the SlideMediaLayerId of <paramref name="slideLayer"/> names a layer whose live media
    /// role is Foreground, that one layer id. Otherwise empty. A Background role, no live media, or no link gives empty.
    /// A link to a disabled layer is valid: background media sent to it is not shown and the slide take still
    /// succeeds (I155).
    /// </summary>
    public static IReadOnlyList<LayerId> LayersToClearOnSlideTake(
        LayerStackDefinition stack,
        LayerId slideLayer,
        Func<LayerId, MediaCueRole?> liveMediaRole)
    {
        ArgumentNullException.ThrowIfNull(stack);
        ArgumentNullException.ThrowIfNull(liveMediaRole);

        LayerDefinition layer = stack.Find(slideLayer)
            ?? throw new ArgumentException($"Layer '{slideLayer}' is not in the stack.", nameof(slideLayer));

        if (layer.SlideMediaLayerId is not { } media)
            return [];

        return liveMediaRole(media) == MediaCueRole.Foreground ? [media] : [];
    }
}
