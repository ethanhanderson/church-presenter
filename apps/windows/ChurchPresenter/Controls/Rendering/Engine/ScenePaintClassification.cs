#nullable enable
using ChurchPresenter.Backend.Rendering;
namespace ChurchPresenter.Controls.Rendering.Engine;
/// <summary>One slice of Slide-slot compositing in z order (REQ-OBJ-052, REQ-OBJ-053).</summary>
public enum SlidePaintSegmentKind
{
    /// <summary>Win2D raster of a maximal contiguous static z-run.</summary>
    StaticRaster,
    /// <summary>In-slide live surface for one bound live node or fill.</summary>
    LiveVideo,
    /// <summary>Per-node dynamic glyph surface refreshed on provider ticks.</summary>
    DynamicGlyphs,
}
/// <summary>
/// Ordered segment in the Slide slot: static batch texture, live clip, or dynamic glyphs.
/// </summary>
public readonly struct SlidePaintSegment
{
    public SlidePaintSegmentKind Kind { get; init; }
    /// <summary>Representative scene z-order for this segment.</summary>
    public int ZOrder { get; init; }
    /// <summary>Index into the static-run visual list (static segments only).</summary>
    public int StaticRunIndex { get; init; }
    /// <summary>Node ids rasterized in this static batch (static segments only).</summary>
    public IReadOnlySet<string> NodeIds { get; init; }
    /// <summary>Compiled node id for the live clip (live segments only).</summary>
    public string? LiveNodeId { get; init; }
    /// <summary>Compiled node id for dynamic glyphs (dynamic segments only).</summary>
    public string? DynamicNodeId { get; init; }
    /// <summary>When true, the static raster includes slide background color/gradient/still.</summary>
    public bool DrawSlideBackground { get; init; }
}
/// <summary>
/// Host adapter over <see cref="SlidePaintRunPlanner"/>. Maps host-neutral paint runs onto
/// Slide-slot composition segments and live-fill kinds.
/// </summary>
public static class ScenePaintClassification
{
    /// <summary>True when the scene needs layered static-raster + live/dynamic composition.</summary>
    public static bool SceneRequiresLayeredComposition(SlideScene scene) =>
        SlidePaintRunPlanner.RequiresLayeredComposition(scene);

    /// <summary>True when a node paints via the dynamic glyph tick surface.</summary>
    public static bool IsDynamicGlyphNode(SlideSceneNode node) =>
        SlidePaintRunPlanner.IsDynamicGlyphNode(node);

    /// <summary>Effective paint class for one node.</summary>
    public static ScenePaintClass ResolvePaintClass(SlideSceneNode node) =>
        SlidePaintRunPlanner.ResolvePaintClass(node);

    /// <summary>True when a slide background is live video (not a still preload).</summary>
    public static bool IsLiveVideoBackground(SceneBackground background) =>
        SlidePaintRunPlanner.IsLiveVideoBackground(background);

    /// <summary>
    /// True when the host composites this node outside the static Win2D raster. Unbound object refs and
    /// live fills without resolvable sources stay in the static batch (REQ-OBJ-011 regression guard).
    /// </summary>
    public static bool ShouldOmitFromStaticRaster(SlideSceneNode node, SlideScene? scene = null) =>
        SlidePaintRunPlanner.ShouldOmitFromStaticRaster(node, scene);

    /// <summary>Enumerates visible nodes that must not be baked into the static Win2D raster.</summary>
    public static IEnumerable<SlideSceneNode> EnumerateLiveRasterExclusions(SlideScene scene)
    {
        foreach (SlideSceneNode node in SlidePaintRunPlanner.EnumerateNodes(scene))
        {
            if (node.IsVisible && ShouldOmitFromStaticRaster(node, scene))
                yield return node;
        }
    }

    /// <summary>
    /// True when <see cref="ChurchPresenter.Adapters.Rendering.Pipeline.ProgramRenderService"/> can bind an in-slide live surface for this node.
    /// Layered composition activates only when at least one binding resolves.
    /// </summary>
    public static bool HasLiveSurfaceBindingTarget(SlideSceneNode node, SlideScene? scene) =>
        SlidePaintRunPlanner.HasLiveSurfaceBindingTarget(node, scene);

    /// <summary>
    /// Splits visible paintable nodes into maximal static, live, and dynamic glyph z-runs (REQ-OBJ-053).
    /// Video background bindings are excluded; they remain back-most live visuals.
    /// </summary>
    public static IReadOnlyList<SlidePaintSegment> BuildPaintSegments(SlideScene scene)
    {
        IReadOnlyList<SlidePaintRun> runs = SlidePaintRunPlanner.Plan(scene);
        var segments = new SlidePaintSegment[runs.Count];
        for (int i = 0; i < runs.Count; i++)
        {
            SlidePaintRun run = runs[i];
            segments[i] = new SlidePaintSegment
            {
                Kind = MapKind(run.Kind),
                ZOrder = run.ZOrder,
                StaticRunIndex = run.StaticRunIndex,
                NodeIds = run.NodeIds,
                LiveNodeId = run.LiveNodeId,
                DynamicNodeId = run.DynamicNodeId,
                DrawSlideBackground = run.DrawSlideBackground,
            };
        }

        return segments;
    }

    /// <summary>Describes how one enabled fill binds as an in-slide live surface, when it can.</summary>
    public static bool TryDescribeLiveFillBinding(
        SlideSceneNode node,
        SceneFill fill,
        SlideScene? scene,
        out InSlideLiveSurfaceKind kind)
    {
        kind = InSlideLiveSurfaceKind.Video;
        if (!SlidePaintRunPlanner.TryDescribeLiveFill(node, fill, scene, out LiveFillBindingKind planned))
            return false;

        kind = planned switch
        {
            LiveFillBindingKind.LiveInput => InSlideLiveSurfaceKind.LiveInput,
            LiveFillBindingKind.Web => InSlideLiveSurfaceKind.Web,
            LiveFillBindingKind.BackgroundEffect => InSlideLiveSurfaceKind.BackgroundEffect,
            LiveFillBindingKind.SharedBrush => InSlideLiveSurfaceKind.SharedBrush,
            _ => InSlideLiveSurfaceKind.Video,
        };
        return true;
    }

    /// <summary>Visible nodes that participate in paint-run splitting. Group containers recurse into children.</summary>
    public static IEnumerable<SlideSceneNode> EnumeratePaintableNodes(SlideScene scene) =>
        SlidePaintRunPlanner.EnumeratePaintableNodes(scene);

    /// <summary>Finds one compiled node by id including group children.</summary>
    public static SlideSceneNode? FindNodeById(SlideScene scene, string nodeId) =>
        SlidePaintRunPlanner.FindNodeById(scene, nodeId);

    /// <summary>Depth-first enumeration of scene nodes including group children.</summary>
    public static IEnumerable<SlideSceneNode> EnumerateNodes(SlideScene scene) =>
        SlidePaintRunPlanner.EnumerateNodes(scene);

    private static SlidePaintSegmentKind MapKind(SlidePaintRunKind kind) =>
        kind switch
        {
            SlidePaintRunKind.LiveSurface => SlidePaintSegmentKind.LiveVideo,
            SlidePaintRunKind.DynamicGlyphs => SlidePaintSegmentKind.DynamicGlyphs,
            _ => SlidePaintSegmentKind.StaticRaster,
        };
}
