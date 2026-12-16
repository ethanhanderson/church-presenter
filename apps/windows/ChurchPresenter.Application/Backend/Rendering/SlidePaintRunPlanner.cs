using System.Collections.Frozen;

namespace ChurchPresenter.Backend.Rendering;

/// <summary>One z-ordered Slide-slot run: static batch, live surface, or dynamic glyphs.</summary>
public enum SlidePaintRunKind
{
    StaticRaster,
    LiveSurface,
    DynamicGlyphs,
}

/// <summary>
/// Host-neutral paint run used to composite the Slide slot (REQ-RND-027, REQ-OBJ-052, REQ-OBJ-053).
/// </summary>
public readonly record struct SlidePaintRun(
    SlidePaintRunKind Kind,
    int ZOrder,
    int StaticRunIndex,
    IReadOnlySet<string> NodeIds,
    string? LiveNodeId,
    string? DynamicNodeId,
    bool DrawSlideBackground);

/// <summary>Live fill binding kinds that require a surface outside the static Win2D raster.</summary>
public enum LiveFillBindingKind
{
    Video,
    LiveInput,
    Web,
    BackgroundEffect,
    SharedBrush,
}

/// <summary>
/// Splits a compiled <see cref="SlideScene"/> into maximal static / live / dynamic z-runs.
/// Host adapters map <see cref="SlidePaintRun"/> onto Composition visuals.
/// </summary>
public static class SlidePaintRunPlanner
{
    public static bool RequiresLayeredComposition(SlideScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (IsLiveVideoBackground(scene.Background))
            return true;

        foreach (SlideSceneNode node in EnumeratePaintableNodes(scene))
        {
            if (node.IsVisible && (IsDynamicGlyphNode(node) || HasLiveSurfaceBindingTarget(node, scene)))
                return true;
        }

        return false;
    }

    public static bool IsDynamicGlyphNode(SlideSceneNode node) =>
        node is DynamicTextSceneNode || ResolvePaintClass(node) == ScenePaintClass.DynamicGlyphs;

    public static ScenePaintClass ResolvePaintClass(SlideSceneNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node is DynamicTextSceneNode)
            return ScenePaintClass.DynamicGlyphs;
        if (node.PaintClass != ScenePaintClass.StaticVector)
            return node.PaintClass;
        return node switch
        {
            LiveVideoSceneNode => ScenePaintClass.LiveSurface,
            WebSceneNode => ScenePaintClass.LiveSurface,
            MediaSceneNode media when IsVideoMediaType(media.MediaType) => ScenePaintClass.LiveSurface,
            _ when node.Fills.Any(IsCompositedLiveFill) => ScenePaintClass.LiveSurface,
            MediaSceneNode => ScenePaintClass.CachedRaster,
            RasterImageSceneNode => ScenePaintClass.CachedRaster,
            _ => ScenePaintClass.StaticVector,
        };
    }

    public static bool IsLiveVideoBackground(SceneBackground background) =>
        !string.IsNullOrWhiteSpace(background.MediaId)
        && IsVideoMediaType(background.MediaType);

    public static bool ShouldOmitFromStaticRaster(SlideSceneNode node, SlideScene? scene = null) =>
        IsDynamicGlyphNode(node) || HasLiveSurfaceBindingTarget(node, scene);

    public static bool HasLiveSurfaceBindingTarget(SlideSceneNode node, SlideScene? scene)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node is MediaSceneNode media && IsVideoMediaType(media.MediaType))
            return !string.IsNullOrWhiteSpace(media.MediaId);
        if (node is LiveVideoSceneNode liveVideo)
            return !string.IsNullOrWhiteSpace(liveVideo.SourceId);
        if (node is WebSceneNode web)
            return !string.IsNullOrWhiteSpace(web.Url);
        foreach (SceneFill fill in node.Fills.Where(static fill => fill.Enabled))
        {
            if (TryDescribeLiveFill(node, fill, scene, out _))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Splits the Slide slot into z-ordered paint runs (REQ-RND-027, REQ-OBJ-053).
    /// Ensures: runs follow scene z-order; static runs are maximal contiguous z-runs; each bound LiveSurface node and each DynamicGlyphs node is its own run (I37).
    /// Ensures: an all-static scene gives one static run; a LiveSurface node with no binding target stays in the static raster (C219).
    /// Ensures: <c>DrawSlideBackground</c> is false after a live video node or with a live video background (REQ-OBJ-045).
    /// </summary>
    public static IReadOnlyList<SlidePaintRun> Plan(SlideScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        List<SlidePaintRun> runs = [];
        List<string> staticRunIds = [];
        int staticRunIndex = 0;
        int staticRunZOrder = 0;
        bool liveSceneBackground = IsLiveVideoBackground(scene.Background);
        bool sawLiveVideoNode = false;

        void FlushStaticRun()
        {
            if (staticRunIds.Count == 0)
                return;
            runs.Add(new SlidePaintRun(
                SlidePaintRunKind.StaticRaster,
                staticRunZOrder,
                staticRunIndex++,
                staticRunIds.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
                LiveNodeId: null,
                DynamicNodeId: null,
                DrawSlideBackground: !sawLiveVideoNode && !liveSceneBackground));
            staticRunIds.Clear();
        }

        foreach (SlideSceneNode node in EnumeratePaintableNodes(scene))
        {
            if (IsDynamicGlyphNode(node))
            {
                FlushStaticRun();
                runs.Add(new SlidePaintRun(
                    SlidePaintRunKind.DynamicGlyphs,
                    node.ZOrder,
                    StaticRunIndex: 0,
                    NodeIds: FrozenSet<string>.Empty,
                    LiveNodeId: null,
                    DynamicNodeId: node.Id,
                    DrawSlideBackground: false));
                continue;
            }

            if (HasLiveSurfaceBindingTarget(node, scene))
            {
                FlushStaticRun();
                sawLiveVideoNode = true;
                runs.Add(new SlidePaintRun(
                    SlidePaintRunKind.LiveSurface,
                    node.ZOrder,
                    StaticRunIndex: 0,
                    NodeIds: FrozenSet<string>.Empty,
                    LiveNodeId: node.Id,
                    DynamicNodeId: null,
                    DrawSlideBackground: false));
                continue;
            }

            if (staticRunIds.Count == 0)
                staticRunZOrder = node.ZOrder;
            staticRunIds.Add(node.Id);
        }

        FlushStaticRun();
        return runs;
    }

    public static bool TryDescribeLiveFill(
        SlideSceneNode node,
        SceneFill fill,
        SlideScene? scene,
        out LiveFillBindingKind kind)
    {
        kind = LiveFillBindingKind.Video;
        if (!fill.Enabled)
            return false;

        switch (fill.Kind)
        {
            case ObjectFillKind.Video:
                if (string.IsNullOrWhiteSpace(fill.MediaId))
                    return false;
                kind = LiveFillBindingKind.Video;
                return true;
            case ObjectFillKind.LiveInput:
                if (string.IsNullOrWhiteSpace(fill.SourceId))
                    return false;
                kind = LiveFillBindingKind.LiveInput;
                return true;
            case ObjectFillKind.Web:
                if (string.IsNullOrWhiteSpace(fill.Url))
                    return false;
                kind = LiveFillBindingKind.Web;
                return true;
            case ObjectFillKind.BackgroundBlur:
            case ObjectFillKind.BackgroundInvert:
                kind = LiveFillBindingKind.BackgroundEffect;
                return true;
            case ObjectFillKind.ObjectRef:
                if (scene == null || string.IsNullOrWhiteSpace(fill.ObjectId))
                    return false;
                SlideSceneNode? referenced = FindNodeById(scene, fill.ObjectId);
                if (referenced == null || !HasLiveSurfaceBindingTarget(referenced, scene))
                    return false;
                kind = LiveFillBindingKind.SharedBrush;
                return true;
            default:
                return false;
        }
    }

    public static IEnumerable<SlideSceneNode> EnumeratePaintableNodes(SlideScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        foreach (SlideSceneNode node in scene.Nodes.OrderBy(static n => n.ZOrder))
        {
            foreach (SlideSceneNode paintable in EnumeratePaintableNode(node))
                yield return paintable;
        }
    }

    public static SlideSceneNode? FindNodeById(SlideScene scene, string nodeId)
    {
        ArgumentNullException.ThrowIfNull(scene);
        foreach (SlideSceneNode node in EnumerateNodes(scene))
        {
            if (string.Equals(node.Id, nodeId, StringComparison.OrdinalIgnoreCase))
                return node;
        }

        return null;
    }

    public static IEnumerable<SlideSceneNode> EnumerateNodes(SlideScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        foreach (SlideSceneNode node in scene.Nodes.OrderBy(static n => n.ZOrder))
        {
            foreach (SlideSceneNode expanded in EnumerateNode(node))
                yield return expanded;
        }
    }

    private static IEnumerable<SlideSceneNode> EnumeratePaintableNode(SlideSceneNode node)
    {
        if (!node.IsVisible)
            yield break;

        if (node is GroupSceneNode group)
        {
            foreach (SlideSceneNode child in group.Children.OrderBy(static n => n.ZOrder))
            {
                foreach (SlideSceneNode paintable in EnumeratePaintableNode(child))
                    yield return paintable;
            }

            yield break;
        }

        yield return node;
    }

    private static IEnumerable<SlideSceneNode> EnumerateNode(SlideSceneNode node)
    {
        yield return node;
        if (node is GroupSceneNode group)
        {
            foreach (SlideSceneNode child in group.Children.OrderBy(static n => n.ZOrder))
            {
                foreach (SlideSceneNode expanded in EnumerateNode(child))
                    yield return expanded;
            }
        }
    }

    private static bool IsCompositedLiveFill(SceneFill fill) =>
        fill.Enabled && fill.Kind is ObjectFillKind.Video or ObjectFillKind.LiveInput or ObjectFillKind.Web
            or ObjectFillKind.BackgroundBlur or ObjectFillKind.BackgroundInvert or ObjectFillKind.ObjectRef;

    private static bool IsVideoMediaType(string? mediaType) =>
        string.Equals(mediaType, "video", StringComparison.OrdinalIgnoreCase);
}
