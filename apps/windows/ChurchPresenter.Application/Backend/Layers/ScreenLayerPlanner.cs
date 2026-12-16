using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;

namespace ChurchPresenter.Backend.Layers;

/// <summary>One layer a screen draws in a frame. MaskId comes from the explicit route of that layer.</summary>
public sealed record PlannedLayer(
    LayerId Layer,
    int ZIndex,
    double Opacity,
    LayerBlendMode BlendMode,
    string? ThemeVariantId,
    string? MaskId);

/// <summary>
/// Decides whether a Look shows a layer on one feed. This is the only visibility rule of the new path. The old
/// <c>OutputLookFeedRouting.Routes(kind)</c> (routeless non-slide and non-media layers are visible; Audio follows
/// Media) is retired by C732 (I157).
/// A route matches a layer when <see cref="LayerId.TryNormalize"/> of <c>route.Layer</c> equals the layer id.
/// <c>OutputLayerRouteDefinition.LayerId</c> is ignored. When several routes normalize to one layer, the first wins.
/// </summary>
public static class LookRouteResolver
{
    /// <summary>
    /// Whether a feed shows a layer.
    /// Requires: arguments are not null.
    /// Ensures (I157): false for Audio and for a disabled layer. A matching explicit route decides. With no explicit
    /// route, a built-in slide or media layer uses the legacy Slide and Media flags; any other layer uses
    /// VisibleByDefaultInLooks. Never throws for unknown route ids. Routes that name no layer in the stack are ignored.
    /// </summary>
    public static bool IsVisible(OutputLookFeedRouting routing, LayerDefinition layer)
    {
        ArgumentNullException.ThrowIfNull(routing);
        ArgumentNullException.ThrowIfNull(layer);

        if (!layer.IsVisual || !layer.IsEnabled)
            return false;

        OutputLayerRouteDefinition? route = FindRoute(routing, layer.Id);
        if (route is not null)
            return route.Enabled;

        return layer.BuiltInKind switch
        {
            OutputLayerKind.Slide => routing.Slide,
            OutputLayerKind.Media => routing.Media,
            _ => layer.VisibleByDefaultInLooks,
        };
    }

    /// <summary>
    /// Gets the theme variant a feed uses for a layer.
    /// Requires: <paramref name="routing"/> is not null.
    /// Ensures (I157): the ThemeVariantId of the matching explicit route (first wins), else null.
    /// </summary>
    public static string? ThemeVariantFor(OutputLookFeedRouting routing, LayerId layer)
    {
        ArgumentNullException.ThrowIfNull(routing);
        return FindRoute(routing, layer)?.ThemeVariantId;
    }

    /// <summary>Gets the mask id of the matching explicit route (first wins), else null.</summary>
    internal static string? MaskFor(OutputLookFeedRouting routing, LayerId layer) =>
        FindRoute(routing, layer)?.MaskId;

    private static OutputLayerRouteDefinition? FindRoute(OutputLookFeedRouting routing, LayerId layer)
    {
        foreach (OutputLayerRouteDefinition route in routing.Layers ?? [])
        {
            if (LayerId.TryNormalize(route?.Layer, out LayerId id) && id == layer)
                return route;
        }

        return null;
    }
}

/// <summary>Plans the layers one screen draws. The target input of the frame composer (C734).</summary>
public static class ScreenLayerPlanner
{
    /// <summary>
    /// Plans one screen. The runtime calls it once per live-state or Look change, not per frame.
    /// Requires: arguments are not null (ArgumentNullException).
    /// Ensures (I156): the result holds only layers that are enabled, visual, visible by
    /// <see cref="LookRouteResolver.IsVisible"/>, and in <paramref name="liveLayers"/>. Live ids that are not in the
    /// stack are skipped. Order is bottom to top. ZIndex is <see cref="LayerStackDefinition.ZIndexOf"/>. Opacity and
    /// BlendMode come from the layer. ThemeVariantId and MaskId come from the matching explicit route (null when
    /// none). The method is pure: the same inputs give equal output, with no I/O and no clock.
    /// </summary>
    public static IReadOnlyList<PlannedLayer> Plan(
        LayerStackDefinition stack,
        OutputLookFeedRouting routing,
        IReadOnlySet<LayerId> liveLayers)
    {
        ArgumentNullException.ThrowIfNull(stack);
        ArgumentNullException.ThrowIfNull(routing);
        ArgumentNullException.ThrowIfNull(liveLayers);

        List<PlannedLayer> plan = [];
        for (int zIndex = 0; zIndex < stack.VisualBottomToTop.Count; zIndex++)
        {
            LayerDefinition layer = stack.VisualBottomToTop[zIndex];
            if (liveLayers.Contains(layer.Id) && LookRouteResolver.IsVisible(routing, layer))
                plan.Add(Plan(routing, layer, zIndex));
        }

        return plan;
    }

    private static PlannedLayer Plan(OutputLookFeedRouting routing, LayerDefinition layer, int zIndex) => new(
        layer.Id,
        zIndex,
        layer.Opacity,
        layer.BlendMode,
        LookRouteResolver.ThemeVariantFor(routing, layer.Id),
        LookRouteResolver.MaskFor(routing, layer.Id));
}
