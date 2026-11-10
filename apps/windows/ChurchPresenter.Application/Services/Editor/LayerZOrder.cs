namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Object-list z-order helpers. The Editor list is top-to-bottom highest-first;
/// the document stores layers bottom-to-top.
/// </summary>
public static class LayerZOrder
{
    public static List<string> ToDocumentOrder(IReadOnlyList<string> displayOrder)
    {
        ArgumentNullException.ThrowIfNull(displayOrder);
        var documentOrder = new List<string>(displayOrder.Count);
        for (int i = displayOrder.Count - 1; i >= 0; i--)
            documentOrder.Add(displayOrder[i]);
        return documentOrder;
    }

    public static List<string> ToDisplayOrder(IReadOnlyList<string> documentOrder)
    {
        ArgumentNullException.ThrowIfNull(documentOrder);
        var displayOrder = new List<string>(documentOrder.Count);
        for (int i = documentOrder.Count - 1; i >= 0; i--)
            displayOrder.Add(documentOrder[i]);
        return displayOrder;
    }

    public static bool TryMoveToDocumentIndex(IList<string> documentIds, string layerId, int targetDocumentIndex)
    {
        ArgumentNullException.ThrowIfNull(documentIds);
        if (string.IsNullOrWhiteSpace(layerId) || documentIds.Count == 0)
            return false;

        int currentIndex = IndexOf(documentIds, layerId);
        if (currentIndex < 0)
            return false;

        int clamped = Math.Clamp(targetDocumentIndex, 0, documentIds.Count - 1);
        if (currentIndex == clamped)
            return false;

        documentIds.RemoveAt(currentIndex);
        documentIds.Insert(clamped, layerId);
        return true;
    }

    public static bool TryBringForward(IList<string> documentIds, string layerId) =>
        TryMoveRelative(documentIds, layerId, +1);

    public static bool TrySendBackward(IList<string> documentIds, string layerId) =>
        TryMoveRelative(documentIds, layerId, -1);

    public static bool TryBringToFront(IList<string> documentIds, string layerId) =>
        TryMoveToDocumentIndex(documentIds, layerId, documentIds.Count - 1);

    public static bool TrySendToBack(IList<string> documentIds, string layerId) =>
        TryMoveToDocumentIndex(documentIds, layerId, 0);

    public static bool CanBringForward(IReadOnlyList<string> documentIds, string layerId)
    {
        int index = IndexOf(documentIds, layerId);
        return index >= 0 && index < documentIds.Count - 1;
    }

    public static bool CanSendBackward(IReadOnlyList<string> documentIds, string layerId)
    {
        int index = IndexOf(documentIds, layerId);
        return index > 0;
    }

    public static bool SequenceEqual(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        if (left.Count != right.Count)
            return false;

        for (int i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i], right[i], StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static bool TryMoveRelative(IList<string> documentIds, string layerId, int delta)
    {
        int currentIndex = IndexOf(documentIds, layerId);
        if (currentIndex < 0)
            return false;

        return TryMoveToDocumentIndex(documentIds, layerId, currentIndex + delta);
    }

    private static int IndexOf(IEnumerable<string> ids, string layerId)
    {
        int index = 0;
        foreach (string id in ids)
        {
            if (string.Equals(id, layerId, StringComparison.OrdinalIgnoreCase))
                return index;
            index++;
        }

        return -1;
    }
}
