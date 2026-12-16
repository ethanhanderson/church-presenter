namespace ChurchPresenter.ViewModels;

public partial class ShowViewModel
{
    private string? GetLiveSlideId() => _liveSessionQuery.Current.LiveSlideId;

    private string? GetLivePresentationPath() => _liveSessionQuery.Current.LivePresentationPath;

    private string? GetLiveSlideInstanceKey()
    {
        // The live slide is the one on the most recent live Slide-role layer (C743), so the key comes from the layer that holds that slide.
        string? liveSlideId = GetLiveSlideId();
        string? instanceKey = _liveSessionQuery.Current.ActiveLayers
            .Where(static layer => layer.Role == Backend.Rendering.OutputLayerKind.Slide && layer.IsLive)
            .FirstOrDefault(layer => string.Equals(layer.PayloadSlideId ?? layer.PayloadId, liveSlideId, StringComparison.OrdinalIgnoreCase))
            ?.PayloadInstanceKey;
        return !string.IsNullOrWhiteSpace(instanceKey)
            ? instanceKey
            : _operatorSelection.SelectionCursor.InstanceKey;
    }
}
