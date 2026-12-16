using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Models.Output;

namespace ChurchPresenter.Services.Pipeline;

/// <summary>One clear button read model (REQ-RT-014, REQ-STG-025, REQ-STG-074).</summary>
/// <param name="Id">Stable id: <c>clear-layer-{layer id}</c> or the clear-group id.</param>
/// <param name="Name">Operator-facing name.</param>
/// <param name="IsActive">True iff at least one target layer has live content.</param>
/// <param name="ClearGroupId">The configured clear group id for a group row; null for a single-layer row.</param>
/// <param name="Layers">The layers the button clears (I158). The host sends these to <c>ICueDispatcher.ClearLayersAsync</c>.</param>
public sealed record ClearActionQuery(
    string Id,
    string Name,
    bool IsActive,
    string? ClearGroupId,
    IReadOnlyList<LayerId> Layers);

/// <summary>
/// Computes clear-button state in Application so the host only binds it.
/// </summary>
public static class ClearActionProjection
{
    /// <summary>
    /// Projects one row per enabled clearable built-in layer, one row per enabled custom layer (a disabled layer has no row, built-in or custom), and one row per configured clear group.
    /// Requires: <paramref name="query"/> is not null; the custom rows come from <see cref="LiveSessionQuerySnapshot.LayerStack"/>.
    /// Ensures: row order is the built-in layers in <c>OutputRoutingDefaults.Layers</c> order, then custom layers in stack order,
    /// then the clear groups in the order of <see cref="LiveSessionQuerySnapshot.ClearGroups"/>. A built-in row names its one layer;
    /// the Mask layer has no row (I158). <c>IsActive</c> depends only on <paramref name="query"/>: it is true iff a layer of the
    /// row is live (<c>LiveLayerStateQuery.IsLive</c>), never on a press, a selection, or a refresh. Ids are stable across calls,
    /// equal inputs give equal rows, and the method is pure.
    /// </summary>
    public static IReadOnlyList<ClearActionQuery> Project(LiveSessionQuerySnapshot query)
    {
        ArgumentNullException.ThrowIfNull(query);
        LayerStackDefinition stack = query.LayerStack;

        HashSet<LayerId> live = query.ActiveLayers
            .Where(static layer => layer.IsLive)
            .Select(static layer => layer.Layer)
            .ToHashSet();

        List<ClearActionQuery> rows = [];
        foreach (OutputLayerDefinition layer in OutputRoutingDefaults.Layers.Where(static layer => layer.IsClearable))
        {
            if (stack.Find(BuiltInLayerIds.For(layer.Kind)) is { IsEnabled: true })
                rows.Add(LayerRow(layer.Id, layer.DisplayName, BuiltInLayerIds.For(layer.Kind), live));
        }

        foreach (LayerDefinition layer in stack.VisualBottomToTop.Where(static layer => !layer.IsBuiltIn && layer.IsEnabled))
            rows.Add(LayerRow(layer.Id.Value, layer.Name, layer.Id, live));

        foreach (LiveClearGroupQuery group in query.ClearGroups)
            rows.Add(new ClearActionQuery(group.Id, group.Name, group.Layers.Any(live.Contains), group.Id, group.Layers));

        return rows;
    }

    private static ClearActionQuery LayerRow(string idPart, string name, LayerId layer, IReadOnlySet<LayerId> live) =>
        new($"clear-layer-{idPart}", name, live.Contains(layer), null, [layer]);
}
