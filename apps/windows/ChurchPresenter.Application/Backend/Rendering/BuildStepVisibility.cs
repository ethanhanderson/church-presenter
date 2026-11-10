namespace ChurchPresenter.Backend.Rendering;

/// <summary>Which layers are on screen at a build index (REQ-OBJ-060).</summary>
public static class BuildStepVisibility
{
    public static IReadOnlySet<string> VisibleLayerIds(
        IReadOnlySet<string>? initiallyVisibleLayerIds,
        IReadOnlyList<string> buildStepLayerIds,
        int buildIndex,
        IReadOnlyList<string>? buildStepDirections = null)
    {
        HashSet<string> visibleIds = initiallyVisibleLayerIds?.ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (buildIndex < 0 || buildStepLayerIds.Count == 0)
            return visibleIds;

        Dictionary<string, int> firstInIndex = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> lastReachedDirection = new(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < buildStepLayerIds.Count; index++)
        {
            string layerId = buildStepLayerIds[index];
            if (string.IsNullOrWhiteSpace(layerId))
                continue;

            string direction = DirectionAt(buildStepDirections, index);
            if (IsIn(direction) && !firstInIndex.ContainsKey(layerId))
                firstInIndex[layerId] = index;

            if (index <= buildIndex && !IsEmphasis(direction))
                lastReachedDirection[layerId] = direction;
        }

        foreach ((string layerId, int index) in firstInIndex)
        {
            if (index > buildIndex)
                visibleIds.Remove(layerId);
        }

        foreach ((string layerId, string direction) in lastReachedDirection)
        {
            if (IsOut(direction))
                visibleIds.Remove(layerId);
        }

        return visibleIds;
    }

    private static string DirectionAt(IReadOnlyList<string>? directions, int index)
    {
        if (directions == null || index >= directions.Count || string.IsNullOrWhiteSpace(directions[index]))
            return "in";

        return directions[index];
    }

    private static bool IsIn(string direction) =>
        string.Equals(direction, "in", StringComparison.OrdinalIgnoreCase);

    private static bool IsOut(string direction) =>
        string.Equals(direction, "out", StringComparison.OrdinalIgnoreCase);

    private static bool IsEmphasis(string direction) =>
        string.Equals(direction, "emphasis", StringComparison.OrdinalIgnoreCase);
}
