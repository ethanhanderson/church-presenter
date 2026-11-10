using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Backend.Pipeline.Routing;

/// <summary>
/// Mutates frozen slide/announcements payloads without re-preparing cues (REQ-RT-024, REQ-OBJ-061).
/// </summary>
internal static class FrozenSlidePayloadMutation
{
    public static bool TryAdvanceBuild(
        PresentationRenderPayload payload,
        int delta,
        out PresentationRenderPayload updated)
    {
        ArgumentNullException.ThrowIfNull(payload);
        updated = payload;

        if (payload.BuildStepLayerIds is not { Count: > 0 } buildSteps || delta == 0)
            return false;

        int nextIndex = payload.BuildIndex + delta;
        if (nextIndex < 0 || nextIndex >= buildSteps.Count)
            return false;

        IReadOnlySet<string> visibleLayerIds = ComputeVisibleLayerIds(
            payload.InitiallyVisibleLayerIds,
            buildSteps,
            nextIndex,
            payload.BuildStepDirections);

        updated = payload with
        {
            BuildIndex = nextIndex,
            VisibleLayerIds = visibleLayerIds,
            Scene = ApplyNodeVisibility(payload.Scene, visibleLayerIds),
            VariantScenes = ApplyVariantVisibility(payload.VariantScenes, visibleLayerIds),
        };
        return true;
    }

    public static bool TryApplyProviderTicks(
        PresentationRenderPayload payload,
        GeneratedStateSnapshot generatedState,
        out PresentationRenderPayload updated)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(generatedState);
        updated = payload;

        IReadOnlyDictionary<string, string> tokens = payload.HasDynamicGlyphs
            ? BuildGlyphTokens(generatedState)
            : payload.GlyphTokens;
        bool tokensChanged = payload.HasDynamicGlyphs && !MapsEqual(payload.GlyphTokens, tokens);

        HashSet<string> visibleLayerIds = payload.VisibleLayerIds?.ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? payload.InitiallyVisibleLayerIds?.ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool visibilityChanged = false;
        if (payload.VisibilityBindings is { Count: > 0 } bindings)
        {
            foreach (FrozenVisibilityBinding binding in bindings)
            {
                bool providerVisible = EvaluateVisibilityProvider(binding, generatedState);
                if (providerVisible)
                    visibleLayerIds.Add(binding.LayerId);
                else
                    visibleLayerIds.Remove(binding.LayerId);
            }

            visibilityChanged = !SetsEqual(payload.VisibleLayerIds, visibleLayerIds);
        }

        if (!visibilityChanged && !tokensChanged)
            return false;

        updated = payload with
        {
            VisibleLayerIds = visibilityChanged ? visibleLayerIds : payload.VisibleLayerIds,
            Scene = visibilityChanged ? ApplyNodeVisibility(payload.Scene, visibleLayerIds) : payload.Scene,
            VariantScenes = visibilityChanged
                ? ApplyVariantVisibility(payload.VariantScenes, visibleLayerIds)
                : payload.VariantScenes,
            GlyphTokens = payload.HasDynamicGlyphs ? tokens : payload.GlyphTokens,
        };
        return true;
    }

    public static IReadOnlyList<string> CollectBuildStepLayerIds(PresentationSlide? slide)
    {
        if (slide?.BuildSteps is { Count: > 0 } buildSteps)
        {
            string[] fromRoot = SelectLayerIds(buildSteps.Select(static step => step.LayerId));
            if (fromRoot.Length > 0)
                return fromRoot;
        }

        return SelectLayerIds(LegacyBuildSteps(slide).Select(static step => step.LayerId));
    }

    public static IReadOnlyList<string> CollectBuildStepDirections(PresentationSlide? slide)
    {
        if (slide?.BuildSteps is { Count: > 0 } buildSteps
            && buildSteps.Any(static step => !string.IsNullOrWhiteSpace(step.LayerId)))
        {
            return buildSteps
                .Where(static step => !string.IsNullOrWhiteSpace(step.LayerId))
                .Select(static step => string.IsNullOrWhiteSpace(step.Direction) ? "in" : step.Direction)
                .ToArray();
        }

        return LegacyBuildSteps(slide)
            .Select(static step => step.Direction)
            .ToArray();
    }

    private static IEnumerable<(string LayerId, string Direction)> LegacyBuildSteps(PresentationSlide? slide)
    {
        if (slide?.Animations == null)
            yield break;

        foreach (BuildStep step in slide.Animations.BuildIn ?? [])
            yield return (step.LayerId, "in");

        foreach (BuildStep step in slide.Animations.BuildOut ?? [])
            yield return (step.LayerId, "out");
    }

    public static IReadOnlySet<string> CollectInitiallyVisibleLayerIds(PresentationSlide? slide)
    {
        if (slide?.Layers is not { Count: > 0 } layers)
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return layers
            .Where(static layer => layer.Visible)
            .Select(static layer => layer.Id)
            .Where(static id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<FrozenVisibilityBinding> CollectVisibilityBindings(PresentationSlide? slide)
    {
        if (slide?.Layers is not { Count: > 0 } layers)
            return Array.Empty<FrozenVisibilityBinding>();

        return layers
            .Where(static layer =>
                !string.IsNullOrWhiteSpace(layer.Id)
                && layer.VisibilityLink is { ProviderId.Length: > 0 })
            .Select(static layer => new FrozenVisibilityBinding
            {
                LayerId = layer.Id,
                ProviderId = layer.VisibilityLink!.ProviderId,
                Invert = layer.VisibilityLink.Invert == true,
            })
            .ToArray();
    }

    public static bool SceneHasDynamicGlyphs(SlideScene scene) =>
        scene.Nodes.Any(HasDynamicGlyphsRecursive);

    public static IReadOnlySet<string> ComputeVisibleLayerIds(
        IReadOnlySet<string>? initiallyVisibleLayerIds,
        IReadOnlyList<string> buildStepLayerIds,
        int buildIndex,
        IReadOnlyList<string>? buildStepDirections = null) =>
        BuildStepVisibility.VisibleLayerIds(
            initiallyVisibleLayerIds,
            buildStepLayerIds,
            buildIndex,
            buildStepDirections);

    private static bool EvaluateVisibilityProvider(FrozenVisibilityBinding binding, GeneratedStateSnapshot generatedState)
    {
        if (!generatedState.Timers.TryGetValue(binding.ProviderId, out TimerSnapshot? timer))
            return binding.Invert;

        bool providerVisible = timer.Status is GeneratedTimerStatus.Running or GeneratedTimerStatus.Paused;
        return binding.Invert ? !providerVisible : providerVisible;
    }

    private static bool HasDynamicGlyphsRecursive(SlideSceneNode node)
    {
        if (node.PaintClass == ScenePaintClass.DynamicGlyphs || node is DynamicTextSceneNode)
            return true;

        if (node is TextSceneNode text && text.TokenKeys.Count > 0)
            return true;

        return node is GroupSceneNode group && group.Children.Any(HasDynamicGlyphsRecursive);
    }

    private static IReadOnlyDictionary<string, SlideScene> ApplyVariantVisibility(
        IReadOnlyDictionary<string, SlideScene> variantScenes,
        IReadOnlySet<string> visibleLayerIds)
    {
        if (variantScenes.Count == 0)
            return variantScenes;

        Dictionary<string, SlideScene> updated = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, SlideScene scene) in variantScenes)
            updated[key] = ApplyNodeVisibility(scene, visibleLayerIds);

        return updated;
    }

    private static SlideScene ApplyNodeVisibility(SlideScene scene, IReadOnlySet<string> visibleLayerIds) =>
        scene with
        {
            Nodes = scene.Nodes
                .Select(node => ApplyNodeVisibility(node, visibleLayerIds))
                .ToArray(),
        };

    private static SlideSceneNode ApplyNodeVisibility(SlideSceneNode node, IReadOnlySet<string> visibleLayerIds)
    {
        string? layerId = ExtractLayerId(node.SourceReference);
        SlideSceneNode updated = layerId == null
            ? node
            : WithVisibility(node, visibleLayerIds.Contains(layerId));

        if (updated is GroupSceneNode group)
        {
            return group with
            {
                Children = group.Children
                    .Select(child => ApplyNodeVisibility(child, visibleLayerIds))
                    .ToArray(),
            };
        }

        return updated;
    }

    private static SlideSceneNode WithVisibility(SlideSceneNode node, bool isVisible) => node switch
    {
        TextSceneNode text => text with { IsVisible = isVisible },
        DynamicTextSceneNode dynamicText => dynamicText with { IsVisible = isVisible },
        ShapeSceneNode shape => shape with { IsVisible = isVisible },
        MediaSceneNode media => media with { IsVisible = isVisible },
        RasterImageSceneNode raster => raster with { IsVisible = isVisible },
        LiveVideoSceneNode liveVideo => liveVideo with { IsVisible = isVisible },
        WebSceneNode web => web with { IsVisible = isVisible },
        VectorSceneNode vector => vector with { IsVisible = isVisible },
        GroupSceneNode group => group with { IsVisible = isVisible },
        _ => node,
    };

    private static string? ExtractLayerId(string? sourceReference)
    {
        if (string.IsNullOrWhiteSpace(sourceReference))
            return null;

        int separator = sourceReference.IndexOf(':');
        return separator >= 0 ? sourceReference[(separator + 1)..] : sourceReference;
    }

    private static IReadOnlyDictionary<string, string> BuildGlyphTokens(GeneratedStateSnapshot generatedState)
    {
        if (generatedState.Timers.Count == 0)
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        Dictionary<string, string> tokens = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string timerId, TimerSnapshot timer) in generatedState.Timers)
        {
            string display = timer.DisplayValue ?? string.Empty;
            tokens[timerId] = display;
            if (!string.IsNullOrWhiteSpace(timer.Id) && !tokens.ContainsKey(timer.Id))
                tokens[timer.Id] = display;
        }

        return tokens;
    }

    private static string[] SelectLayerIds(IEnumerable<string> layerIds) =>
        layerIds
            .Where(static id => !string.IsNullOrWhiteSpace(id))
            .ToArray();

    private static bool SetsEqual(IReadOnlySet<string>? left, IReadOnlySet<string> right)
    {
        if (left is null)
            return right.Count == 0;

        return left.Count == right.Count && left.All(right.Contains);
    }

    private static bool MapsEqual(
        IReadOnlyDictionary<string, string>? left,
        IReadOnlyDictionary<string, string> right)
    {
        if (left is null)
            return right.Count == 0;

        if (left.Count != right.Count)
            return false;

        foreach ((string key, string value) in right)
        {
            if (!left.TryGetValue(key, out string? existing)
                || !string.Equals(existing, value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
