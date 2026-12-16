namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// The key a host uses to decide that a layer descriptor needs no redraw: equal keys mean the slot already shows this state.
/// </summary>
public static class RenderLayerStateKey
{
    /// <summary>
    /// Builds the key of one layer descriptor at one render size.
    /// Ensures: the key changes when the payload, its visibility or clear state, its transition, or the layer's own mask id (<see cref="RenderLayerDescriptor.MaskId"/>) changes (C743).
    /// Ensures: a media payload includes its take id, so a retake of the same file gets a new key and a new player (I159).
    /// A content change that is not a take never changes the key of a frozen payload (I10).
    /// </summary>
    public static string Build(RenderLayerDescriptor layer, PixelSize? renderSize)
    {
        ArgumentNullException.ThrowIfNull(layer);
        return string.Join(
            "|",
            renderSize?.Width ?? 0,
            renderSize?.Height ?? 0,
            layer.Payload.Id,
            layer.Payload.Kind,
            layer.IsVisible,
            layer.IsSuppressed,
            layer.ClearState,
            layer.Transition.Type ?? string.Empty,
            layer.Transition.Phase,
            layer.Transition.Duration.Ticks,
            layer.MaskId ?? string.Empty,
            DescribeDetail(layer.Payload.Detail, layer.Payload.TakeId));
    }

    /// <summary>
    /// Builds the stamp of what a layer draws, without the render size, transition, or visibility: the part of <see cref="Build"/> that decides the pixels of a static raster.
    /// Ensures: a build step (same take id, new build index or visible layer ids) gives a new stamp, so a shared raster keyed by it is not stale (I159).
    /// </summary>
    public static string BuildContentStamp(RenderLayerDescriptor layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        return DescribeDetail(layer.Payload.Detail, layer.Payload.TakeId);
    }

    private static string DescribeDetail(RenderPayloadDetail? detail, long takeId) =>
        detail switch
        {
            PresentationRenderPayload p =>
                $"{p.Scene.Id}:{p.Scene.Version}:{p.ThemeVariantId}:{p.BuildIndex}:{StampVisibleLayerIds(p.VisibleLayerIds)}",
            OverlayRenderPayload { Scene: { } s } => $"{s.Id}:{s.Version}",
            MediaRenderPayload m => $"{takeId}:{m.Media.MediaId}:{m.Media.ResolvedSourcePath}:{m.Media.Fit}:{m.Media.Loop}:{m.Media.Muted}",
            LiveVideoRenderPayload l => $"{l.SourceId}:{l.Fit}:{l.HasAudio}",
            MaskRenderPayload k => $"{k.MaskId}:{k.MaskKind}:{k.SourcePath}:{k.Scene?.Version}:{k.Invert}",
            _ => string.Empty,
        };

    private static string StampVisibleLayerIds(IReadOnlySet<string>? visibleLayerIds)
    {
        if (visibleLayerIds is not { Count: > 0 })
            return "-";

        return string.Join(
            ",",
            visibleLayerIds.OrderBy(static id => id, StringComparer.OrdinalIgnoreCase));
    }
}
