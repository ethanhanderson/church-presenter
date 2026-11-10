using System.Collections.ObjectModel;

using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
    public ObservableCollection<EditorLayerTreeItem> LayerTreeItems { get; } = new();

    public bool CanReorderLayers => string.IsNullOrWhiteSpace(LayerSearchFilter);

    public IEnumerable<EditorLayerTreeItem> FilteredLayerTreeItems =>
        string.IsNullOrWhiteSpace(LayerSearchFilter)
            ? LayerTreeItems
            : LayerTreeItems.Where(item => item.Name.Contains(LayerSearchFilter, StringComparison.OrdinalIgnoreCase));

    public void ReorderLayerTreeItems(IReadOnlyList<string> displayOrderIds)
    {
        if (displayOrderIds.Count == 0 || SelectedSlide == null)
            return;

        var documentOrder = LayerZOrder.ToDocumentOrder(displayOrderIds);
        var currentDocumentOrder = SelectedSlide.Layers.Select(layer => layer.Id).ToList();
        if (LayerZOrder.SequenceEqual(documentOrder, currentDocumentOrder))
            return;

        SyncSessionForMutation();
        ApplyMutationResult(_editorMutation.ReorderLayers(documentOrder), "Reordered layers");
    }

    internal void RestoreLayerListFromDocument() => RefreshLayersCollection();

    public void MoveSelectedLayerForward() => MoveLayerForward(SelectedLayer?.Id);

    public void MoveSelectedLayerBackward() => MoveLayerBackward(SelectedLayer?.Id);

    public void MoveSelectedLayerToFront() => MoveLayerToFront(SelectedLayer?.Id);

    public void MoveSelectedLayerToBack() => MoveLayerToBack(SelectedLayer?.Id);

    public void MoveLayerForward(string? layerId) =>
        MoveLayer(layerId, LayerZOrder.TryBringForward);

    public void MoveLayerBackward(string? layerId) =>
        MoveLayer(layerId, LayerZOrder.TrySendBackward);

    public void MoveLayerToFront(string? layerId) =>
        MoveLayer(layerId, LayerZOrder.TryBringToFront);

    public void MoveLayerToBack(string? layerId) =>
        MoveLayer(layerId, LayerZOrder.TrySendToBack);

    public bool CanBringLayerForward(string? layerId) =>
        SelectedSlide != null
        && !string.IsNullOrWhiteSpace(layerId)
        && LayerZOrder.CanBringForward(SelectedSlide.Layers.Select(layer => layer.Id).ToList(), layerId);

    public bool CanSendLayerBackward(string? layerId) =>
        SelectedSlide != null
        && !string.IsNullOrWhiteSpace(layerId)
        && LayerZOrder.CanSendBackward(SelectedSlide.Layers.Select(layer => layer.Id).ToList(), layerId);

    private void MoveLayer(string? layerId, Func<IList<string>, string, bool> tryMove)
    {
        if (SelectedSlide == null || string.IsNullOrWhiteSpace(layerId))
            return;

        var documentIds = SelectedSlide.Layers.Select(layer => layer.Id).ToList();
        if (!tryMove(documentIds, layerId))
            return;

        ReorderLayerTreeItems(LayerZOrder.ToDisplayOrder(documentIds));
    }

    public void ToggleLayerVisibility(EditorLayerTreeItem item)
    {
        if (item == null)
            return;

        SelectLayerById(item.Id);
        // Only mutate the clone. Writing back onto the live tree item makes the commit a no-op.
        CommitLayerMutation(layer => layer.Visible = !layer.Visible);
    }

    public void ToggleLayerLock(EditorLayerTreeItem item)
    {
        if (item == null)
            return;

        SelectLayerById(item.Id);
        CommitLayerMutation(layer => layer.Locked = !layer.Locked);
    }

    public void RenameLayerTreeItem(EditorLayerTreeItem item, string name)
    {
        if (item == null)
            return;

        var trimmed = name.Trim();
        if (string.IsNullOrEmpty(trimmed)
            || string.Equals(trimmed, item.Name, StringComparison.Ordinal))
        {
            item.CancelRename();
            return;
        }

        SelectLayerById(item.Id);
        CommitLayerMutation(layer => layer.Name = trimmed);
        item.RefreshFromLayer();
        item.CancelRename();
    }

    private void RefreshLayerTreeItems()
    {
        if (SelectedSlide == null)
        {
            if (LayerTreeItems.Count == 0)
                return;

            LayerTreeItems.Clear();
            OnPropertyChanged(nameof(FilteredLayerTreeItems));
            return;
        }

        var desiredLayers = new SlideLayer[SelectedSlide.Layers.Count];
        int writeIndex = 0;
        for (int index = SelectedSlide.Layers.Count - 1; index >= 0; index--)
            desiredLayers[writeIndex++] = SelectedSlide.Layers[index];

        if (LayerTreeMatches(desiredLayers))
        {
            for (int i = 0; i < desiredLayers.Length; i++)
            {
                LayerTreeItems[i].AttachLayer(desiredLayers[i]);
                LayerTreeItems[i].IsSelected = SelectedLayer != null
                    && string.Equals(desiredLayers[i].Id, SelectedLayer.Id, StringComparison.OrdinalIgnoreCase);
            }

            return;
        }

        var existingById = LayerTreeItems.ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
        var nextItems = new List<EditorLayerTreeItem>(desiredLayers.Length);
        foreach (SlideLayer layer in desiredLayers)
        {
            if (!existingById.TryGetValue(layer.Id, out EditorLayerTreeItem? item))
                item = new EditorLayerTreeItem(layer);
            else
                item.AttachLayer(layer);

            item.IsSelected = SelectedLayer != null
                && string.Equals(layer.Id, SelectedLayer.Id, StringComparison.OrdinalIgnoreCase);
            nextItems.Add(item);
        }

        ApplyLayerTreeItems(nextItems);
        if (!string.IsNullOrWhiteSpace(LayerSearchFilter))
            OnPropertyChanged(nameof(FilteredLayerTreeItems));
    }

    private bool LayerTreeMatches(IReadOnlyList<SlideLayer> desiredLayers)
    {
        if (LayerTreeItems.Count != desiredLayers.Count)
            return false;

        for (int i = 0; i < desiredLayers.Count; i++)
        {
            if (!string.Equals(LayerTreeItems[i].Id, desiredLayers[i].Id, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private void ApplyLayerTreeItems(IReadOnlyList<EditorLayerTreeItem> nextItems)
    {
        for (int i = 0; i < nextItems.Count; i++)
        {
            int currentIndex = IndexOfLayerTreeItem(nextItems[i]);
            if (currentIndex < 0)
                LayerTreeItems.Insert(i, nextItems[i]);
            else if (currentIndex != i)
                LayerTreeItems.Move(currentIndex, i);
        }

        while (LayerTreeItems.Count > nextItems.Count)
            LayerTreeItems.RemoveAt(LayerTreeItems.Count - 1);
    }

    private int IndexOfLayerTreeItem(EditorLayerTreeItem item)
    {
        for (int i = 0; i < LayerTreeItems.Count; i++)
        {
            if (ReferenceEquals(LayerTreeItems[i], item))
                return i;
        }

        return -1;
    }

    private void SyncLayerTreeSelection()
    {
        foreach (EditorLayerTreeItem item in LayerTreeItems)
        {
            item.IsSelected = SelectedLayer != null
                && string.Equals(item.Id, SelectedLayer.Id, StringComparison.OrdinalIgnoreCase);
        }
    }
}
