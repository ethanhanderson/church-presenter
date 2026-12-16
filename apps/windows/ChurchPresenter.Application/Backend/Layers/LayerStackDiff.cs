namespace ChurchPresenter.Backend.Layers;

/// <summary>
/// The difference between two stacks. The runtime turns <see cref="LayersToClear"/> into explicit clear
/// commands through the normal command path, so live content never changes outside a command (I10, I11).
/// </summary>
public sealed record LayerStackDiff(
    IReadOnlyList<LayerId> LayersToClear,
    IReadOnlyList<LayerId> Added,
    bool OrderChanged)
{
    /// <summary>
    /// Compares two stacks.
    /// Requires: arguments are not null.
    /// Ensures (I154): LayersToClear holds layers removed, layers enabled before and disabled after, and layers whose
    /// Accepts, Occupancy, or BuiltInKind differ between the stacks (this covers remove and re-add of one id).
    /// Added holds layers present only in <paramref name="after"/>. OrderChanged is true when the visual order differs.
    /// </summary>
    public static LayerStackDiff Compute(LayerStackDefinition before, LayerStackDefinition after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        List<LayerId> toClear = AllLayers(before)
            .Where(layer => MustClear(layer, after.Find(layer.Id)))
            .Select(static layer => layer.Id)
            .ToList();
        List<LayerId> added = AllLayers(after)
            .Where(layer => before.Find(layer.Id) is null)
            .Select(static layer => layer.Id)
            .ToList();

        return new LayerStackDiff(toClear, added, OrderDiffers(before, after));
    }

    private static IEnumerable<LayerDefinition> AllLayers(LayerStackDefinition stack) =>
        stack.VisualBottomToTop.Append(stack.Audio);

    private static bool MustClear(LayerDefinition before, LayerDefinition? after) =>
        after is null
        || (before.IsEnabled && !after.IsEnabled)
        || before.Accepts != after.Accepts
        || before.Occupancy != after.Occupancy
        || before.BuiltInKind != after.BuiltInKind;

    // Only layers present in both stacks count, so adding or removing a layer alone is not a reorder.
    private static bool OrderDiffers(LayerStackDefinition before, LayerStackDefinition after)
    {
        LayerId[] beforeCommon = before.VisualBottomToTop
            .Select(static layer => layer.Id)
            .Where(id => after.Find(id) is not null)
            .ToArray();
        LayerId[] afterCommon = after.VisualBottomToTop
            .Select(static layer => layer.Id)
            .Where(id => before.Find(id) is not null)
            .ToArray();
        return !beforeCommon.SequenceEqual(afterCommon);
    }
}
