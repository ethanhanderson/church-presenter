namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Decides when a node needs a Direct2D opacity/clip layer versus an offscreen isolation bitmap
/// (REQ-RND-033, AC-RND-019). Opaque normal-blend groups draw children directly.
/// </summary>
public static class IsolationSurfacePlanner
{
    /// <summary>
    /// True when Direct2D <c>CreateLayer</c> (opacity and/or geometric clip) is required.
    /// This is not an offscreen bitmap.
    /// </summary>
    public static bool NeedsDirect2DOpacityLayer(SlideSceneNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Transform.Opacity < 0.999 || node.Transform.ClipContent;
    }

    /// <summary>
    /// True when an extra <c>CanvasRenderTarget</c> (or equivalent isolation bitmap) is required
    /// before compositing. Contiguous normal-blend opaque runs return false.
    /// Ensures: false for an invisible node, and for a Normal-blend node with opacity 1 and no shadow, feather, clip, or background effect (AC-RND-019).
    /// Ensures: true only for a REQ-RND-033 trigger: non-Normal blend, an enabled object shadow, feather, a background-effect fill,
    /// or a group with opacity &lt; 1 and more than one visible child. Clip alone uses <see cref="NeedsDirect2DOpacityLayer"/>, not a bitmap.
    /// See C204 (the spec trigger list does not name inner shadow, layer blur, noise, texture, or glass).
    /// </summary>
    public static bool NeedsOffscreenIsolationSurface(SlideSceneNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!node.IsVisible)
            return false;

        if (HasNonNormalBlend(node)
            || HasEnabledObjectShadow(node)
            || node.Feather.Enabled
            || HasBackgroundEffectFill(node))
        {
            return true;
        }

        if (node is GroupSceneNode group)
        {
            int visibleChildren = 0;
            foreach (SlideSceneNode child in group.Children)
            {
                if (child.IsVisible)
                    visibleChildren++;
            }

            return node.Transform.Opacity < 0.999 && visibleChildren > 1;
        }

        return false;
    }

    private static bool HasNonNormalBlend(SlideSceneNode node)
    {
        if (node.Blend != BlendModeKind.Normal)
            return true;
        return !string.IsNullOrWhiteSpace(node.BlendMode)
            && BlendModeKindExtensions.Parse(node.BlendMode) != BlendModeKind.Normal;
    }

    private static bool HasEnabledObjectShadow(SlideSceneNode node)
    {
        if (node.Shadows.Count > 0)
        {
            foreach (SceneShadow shadow in node.Shadows)
            {
                if (shadow.Enabled)
                    return true;
            }

            return false;
        }

        return node.Shadow.Enabled;
    }

    private static bool HasBackgroundEffectFill(SlideSceneNode node)
    {
        foreach (SceneFill fill in node.Fills)
        {
            if (fill.Enabled
                && fill.Kind is ObjectFillKind.BackgroundBlur or ObjectFillKind.BackgroundInvert)
            {
                return true;
            }
        }

        return false;
    }
}
