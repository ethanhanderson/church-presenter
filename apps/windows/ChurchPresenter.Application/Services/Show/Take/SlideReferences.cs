using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.Services.Show.Take;

/// <summary>Which presentation a reference take addresses. Stored in macros; JSON discriminator <c>kind</c> (<c>byPath</c>, <c>live</c>).</summary>
public abstract record PresentationRef
{
    /// <summary>
    /// A stored presentation by content-relative path (for example <c>Presentations/Amazing Grace</c>). With <see cref="SlideRef.Relative"/>,
    /// the live slide is the one on the first layer, in layer stack order, that shows this presentation; when no layer shows it, the take fails with NotLive.
    /// </summary>
    public sealed record ByPath(string ContentRelativePath) : PresentationRef;

    /// <summary>The presentation whose slide is live on <paramref name="LayerId"/> (null: the built-in slide layer). No live slide fails the take with NotLive.</summary>
    public sealed record Live(string? LayerId = null) : PresentationRef;
}

/// <summary>Which slide in a presentation's active arrangement. JSON discriminator <c>kind</c> (<c>byId</c>, <c>byPosition</c>, <c>byGroup</c>, <c>relative</c>).</summary>
public abstract record SlideRef
{
    /// <summary>A slide id. With an instance key when the arrangement repeats the slide. A disabled slide fails with SlideDisabled.</summary>
    public sealed record ById(string SlideId, string? InstanceKey = null) : SlideRef;

    /// <summary>1-based position among the ENABLED slides of the active arrangement (the same list <see cref="Relative"/> moves in). Requires: at least 1.</summary>
    public sealed record ByPosition(int Position) : SlideRef;

    /// <summary>
    /// The first slide of the <paramref name="Occurrence"/>-th group whose label equals <paramref name="GroupLabel"/> (case-insensitive), for example "Chorus".
    /// Requires: <paramref name="Occurrence"/> at least 1. A disabled first slide fails with SlideDisabled.
    /// </summary>
    public sealed record ByGroup(string GroupLabel, int Occurrence = 1) : SlideRef;

    /// <summary>
    /// Relative to the live slide of the presentation, skipping disabled slides; no wrap. Requires a live slide unless the step is
    /// First or Last (else NotLive). A live slide that is not in the current active arrangement fails with NotInArrangement.
    /// </summary>
    public sealed record Relative(SlideStep Step) : SlideRef;
}

/// <summary>A relative move in an ordered list (arrangement slides or playlist rows).</summary>
public enum SlideStep
{
    /// <summary>The next enabled item.</summary>
    Next,

    /// <summary>The previous enabled item.</summary>
    Previous,

    /// <summary>The first enabled item.</summary>
    First,

    /// <summary>The last enabled item.</summary>
    Last,
}

/// <summary>A resolved reference: the slide to take, or why there is none.</summary>
/// <param name="Error">None when <paramref name="SlideId"/> is set.</param>
/// <param name="Message">Plain words for the operator.</param>
/// <param name="PresentationPath">The presentation path, when the presentation resolved.</param>
/// <param name="SlideId">The slide id.</param>
/// <param name="InstanceKey">The arrangement instance key, or null.</param>
internal sealed record SlideTarget(SlideTakeError Error, string? Message, string? PresentationPath = null, string? SlideId = null, string? InstanceKey = null)
{
    public static SlideTarget Fail(SlideTakeError error, string message, string? path = null) => new(error, message, path);
}

/// <summary>The result of a document load: the document, or the reason it could not be opened.</summary>
internal sealed record DocumentLoad(PresentationDocument? Document, string? Error);

/// <summary>A slide that is live: its presentation path as the pipeline reports it, its id, and its instance key when known.</summary>
internal sealed record LiveSlidePosition(string PresentationPath, string SlideId, string? InstanceKey);

/// <summary>One slide of a presentation's active arrangement, in playback order.</summary>
internal sealed record ArrangedSlide(string InstanceKey, string SlideId, bool Disabled, string GroupKey, string GroupLabel);

/// <summary>
/// Resolves a <see cref="PresentationRef"/> and a <see cref="SlideRef"/> to one slide (the reference half of
/// <see cref="IPresentationTakeService.TakeReferenceAsync"/>). Reads documents through <paramref name="load"/> (the session cache,
/// not the live payload, I10) and live positions from <paramref name="live"/>. Never dispatches.
/// </summary>
internal sealed class SlideReferenceResolver(Func<string, DocumentLoad> load, LiveSessionQuerySnapshot live)
{
    /// <summary>Resolves both references. Ensures: the errors of the <see cref="IPresentationTakeService.TakeReferenceAsync"/> contract.</summary>
    public SlideTarget Resolve(PresentationRef presentation, SlideRef slide)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(slide);
        return presentation switch
        {
            PresentationRef.Live byLive => ResolveLive(byLive, slide),
            PresentationRef.ByPath byPath => ResolveByPath(byPath.ContentRelativePath, slide),
            _ => SlideTarget.Fail(SlideTakeError.PresentationNotFound, "The presentation reference is not supported."),
        };
    }

    private SlideTarget ResolveLive(PresentationRef.Live reference, SlideRef slide)
    {
        LiveSlidePosition? position = LiveOn(reference.LayerId);
        if (position is null)
            return SlideTarget.Fail(SlideTakeError.NotLive, "No slide is live on that layer.");

        DocumentLoad loaded = load(position.PresentationPath);
        return loaded.Document is not { } document
            ? SlideTarget.Fail(SlideTakeError.PresentationNotFound, $"The live presentation could not be opened. {loaded.Error}", position.PresentationPath)
            : ResolveSlide(document, CanonicalPath(document, position.PresentationPath), slide, position);
    }

    private SlideTarget ResolveByPath(string path, SlideRef slide)
    {
        DocumentLoad loaded = string.IsNullOrWhiteSpace(path) ? new DocumentLoad(null, "The path is empty.") : load(path);
        if (loaded.Document is not { } document)
            return SlideTarget.Fail(SlideTakeError.PresentationNotFound, $"The presentation '{path}' could not be opened. {loaded.Error}", path);

        LiveSlidePosition? position = slide is SlideRef.Relative ? FirstLayerShowing(path, document) : null;
        return ResolveSlide(document, CanonicalPath(document, path), slide, position);
    }

    // The live slide of a layer. Null layer id: the built-in slide layer. The stage-only id: the stage cursor (I17).
    private LiveSlidePosition? LiveOn(string? layerId)
    {
        if (PresentationDestinationResolver.IsStageOnlyLayerId(layerId))
            return live.StageCursor is { } cursor ? new LiveSlidePosition(cursor.PresentationPath, cursor.SlideId, cursor.InstanceKey) : null;

        LayerId layer = BuiltInLayerIds.For(OutputLayerKind.Slide);
        if (layerId is not null && !LayerId.TryNormalize(layerId, out layer))
            return null;

        return LiveOnLayer(layer);
    }

    // The slot fields name the live slide of a layer (C815); when they are empty, the built-in slide layer falls back to the snapshot's live slide fields.
    private LiveSlidePosition? LiveOnLayer(LayerId layer)
    {
        (string? path, string? slideId) = live.LayerSlots.TryGetValue(layer, out LiveLayerSlotQuery? slot)
            ? (slot.PresentationPath, slot.SlideId)
            : (null, null);
        if (string.IsNullOrWhiteSpace(path) && layer == BuiltInLayerIds.For(OutputLayerKind.Slide))
            (path, slideId) = (live.LivePresentationPath, live.LiveSlideId);

        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(slideId))
            return null;

        return new LiveSlidePosition(path, slideId, AudienceInstanceKey(path, slideId));
    }

    // The stage cursor of an audience take keeps the instance key, so a repeated slide starts from the right occurrence.
    private string? AudienceInstanceKey(string path, string slideId) =>
        live.StageCursor is { IsStageOnly: false } cursor
        && SamePath(cursor.PresentationPath, path)
        && string.Equals(cursor.SlideId, slideId, StringComparison.OrdinalIgnoreCase)
            ? cursor.InstanceKey
            : null;

    private LiveSlidePosition? FirstLayerShowing(string requestedPath, PresentationDocument document) =>
        live.LayerStack.VisualBottomToTop
            .Select(layer => LiveOnLayer(layer.Id))
            .FirstOrDefault(position => position is not null && ShowsDocument(position.PresentationPath, requestedPath, document));

    // The pipeline may report an absolute path for a content-relative reference, so a match on the loaded document also counts.
    private bool ShowsDocument(string livePath, string requestedPath, PresentationDocument document)
    {
        if (SamePath(livePath, requestedPath) || SamePath(livePath, document.SourcePath))
            return true;

        PresentationDocument? liveDocument = load(livePath).Document;
        return ReferenceEquals(liveDocument, document) || (liveDocument is not null && SamePath(liveDocument.SourcePath, document.SourcePath));
    }

    private static SlideTarget ResolveSlide(PresentationDocument document, string path, SlideRef slide, LiveSlidePosition? position)
    {
        IReadOnlyList<ArrangedSlide> arranged = SlideArrangement.Of(document);
        SlideTarget target = slide switch
        {
            SlideRef.ById byId => SlideArrangement.ById(document, arranged, byId),
            SlideRef.ByPosition byPosition => SlideArrangement.ByPosition(arranged, byPosition.Position),
            SlideRef.ByGroup byGroup => SlideArrangement.ByGroup(arranged, byGroup),
            SlideRef.Relative relative => SlideArrangement.Relative(arranged, relative.Step, position),
            _ => SlideTarget.Fail(SlideTakeError.SlideNotFound, "The slide reference is not supported."),
        };
        return target with { PresentationPath = path };
    }

    // The take uses the document's own source path (the canonical path that the cue cache and the host use); a document with none keeps the reference path.
    internal static string CanonicalPath(PresentationDocument document, string path) =>
        string.IsNullOrWhiteSpace(document.SourcePath) ? path : document.SourcePath;

    // True when the absolute path ends with the content-relative path at a folder boundary (Presentations/Song matches C:/root/Presentations/Song).
    internal static bool PathEndsWith(string? fullPath, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(fullPath) || string.IsNullOrWhiteSpace(relativePath))
            return false;

        string full = NormalizePath(fullPath);
        string relative = NormalizePath(relativePath);
        return full.EndsWith("/" + relative, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool SamePath(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b)
        && string.Equals(NormalizePath(a), NormalizePath(b), StringComparison.OrdinalIgnoreCase);

    private static string NormalizePath(string path) => path.Trim().Replace('\\', '/').TrimEnd('/');
}

/// <summary>The active arrangement of a presentation and the slide lookups on it.</summary>
internal static class SlideArrangement
{
    /// <summary>
    /// Gets the active arrangement in playback order, disabled slides included (callers skip them).
    /// Ensures: with a typed project, the <c>PresentationModelUtilities.BuildPlaybackSequence</c> order; without one, the document slide order.
    /// </summary>
    public static IReadOnlyList<ArrangedSlide> Of(PresentationDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Project is not { } project)
        {
            return document.Slides
                .Select(slide => new ArrangedSlide(slide.Id, slide.Id, false, slide.Section ?? string.Empty, slide.SectionLabel ?? slide.Section ?? string.Empty))
                .ToList();
        }

        Dictionary<string, string> labels = (project.Arrangement?.Sections ?? [])
            .Where(section => !string.IsNullOrEmpty(section.Id))
            .GroupBy(section => section.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Label, StringComparer.OrdinalIgnoreCase);
        return PresentationModelUtilities.BuildPlaybackSequence(project).Instances
            .Select(instance => new ArrangedSlide(
                instance.InstanceKey,
                instance.SlideId,
                instance.Slide.Disabled,
                $"{instance.SectionGroupId}#{instance.OccurrenceIndex}",
                GroupLabel(labels, instance)))
            .ToList();
    }

    /// <summary>A slide by id (and instance key). A slide of the document that is not in the arrangement is taken with no instance key.</summary>
    public static SlideTarget ById(PresentationDocument document, IReadOnlyList<ArrangedSlide> arranged, SlideRef.ById reference)
    {
        ArrangedSlide? found = Find(arranged, reference.InstanceKey, reference.SlideId);
        if (found is not null)
            return Take(found);

        PresentationSlide? loose = document.Project?.Slides.FirstOrDefault(slide => SameId(slide.Id, reference.SlideId));
        if (loose is not null)
            return Take(new ArrangedSlide(string.Empty, loose.Id, loose.Disabled, string.Empty, string.Empty)) with { InstanceKey = null };

        return document.Slides.Any(slide => SameId(slide.Id, reference.SlideId))
            ? new SlideTarget(SlideTakeError.None, null, SlideId: reference.SlideId)
            : SlideTarget.Fail(SlideTakeError.SlideNotFound, $"The presentation has no slide '{reference.SlideId}'.");
    }

    /// <summary>The 1-based position among the enabled slides.</summary>
    public static SlideTarget ByPosition(IReadOnlyList<ArrangedSlide> arranged, int position)
    {
        List<ArrangedSlide> enabled = arranged.Where(slide => !slide.Disabled).ToList();
        return position >= 1 && position <= enabled.Count
            ? Take(enabled[position - 1])
            : SlideTarget.Fail(SlideTakeError.SlideNotFound, $"The arrangement has no enabled slide at position {position}.");
    }

    /// <summary>The first slide of the n-th group with the label.</summary>
    public static SlideTarget ByGroup(IReadOnlyList<ArrangedSlide> arranged, SlideRef.ByGroup reference)
    {
        ArrangedSlide? first = arranged
            .Where((slide, index) => index == 0 || !string.Equals(arranged[index - 1].GroupKey, slide.GroupKey, StringComparison.Ordinal))
            .Where(slide => string.Equals(slide.GroupLabel.Trim(), reference.GroupLabel.Trim(), StringComparison.OrdinalIgnoreCase))
            .Skip(Math.Max(reference.Occurrence, 1) - 1)
            .FirstOrDefault();
        return first is null
            ? SlideTarget.Fail(SlideTakeError.SlideNotFound, $"The arrangement has no group '{reference.GroupLabel}' number {reference.Occurrence}.")
            : Take(first);
    }

    /// <summary>A step from the live slide over the enabled slides; no wrap.</summary>
    public static SlideTarget Relative(IReadOnlyList<ArrangedSlide> arranged, SlideStep step, LiveSlidePosition? position)
    {
        List<ArrangedSlide> enabled = arranged.Where(slide => !slide.Disabled).ToList();
        if (step is SlideStep.First or SlideStep.Last)
            return enabled.Count == 0 ? NoSlide() : Take(step == SlideStep.First ? enabled[0] : enabled[^1]);

        if (position is null)
            return SlideTarget.Fail(SlideTakeError.NotLive, "No slide of this presentation is live.");

        ArrangedSlide? current = Find(arranged, position.InstanceKey, position.SlideId);
        if (current is null)
            return SlideTarget.Fail(SlideTakeError.NotInArrangement, "The live slide is not in the active arrangement.");

        return Step(arranged, IndexOf(arranged, current), step == SlideStep.Next ? 1 : -1);
    }

    private static SlideTarget Step(IReadOnlyList<ArrangedSlide> arranged, int index, int delta)
    {
        for (int next = index + delta; next >= 0 && next < arranged.Count; next += delta)
        {
            if (!arranged[next].Disabled)
                return Take(arranged[next]);
        }

        return NoSlide();
    }

    private static SlideTarget NoSlide() =>
        SlideTarget.Fail(SlideTakeError.SlideNotFound, "There is no enabled slide there; the arrangement does not wrap.");

    private static SlideTarget Take(ArrangedSlide slide) =>
        slide.Disabled
            ? SlideTarget.Fail(SlideTakeError.SlideDisabled, $"The slide '{slide.SlideId}' is disabled.")
            : new SlideTarget(SlideTakeError.None, null, SlideId: slide.SlideId, InstanceKey: slide.InstanceKey);

    // An instance key that matches wins; else the first instance of the slide id.
    private static ArrangedSlide? Find(IReadOnlyList<ArrangedSlide> arranged, string? instanceKey, string slideId) =>
        (string.IsNullOrWhiteSpace(instanceKey) ? null : arranged.FirstOrDefault(slide => string.Equals(slide.InstanceKey, instanceKey, StringComparison.Ordinal)))
        ?? arranged.FirstOrDefault(slide => SameId(slide.SlideId, slideId));

    private static int IndexOf(IReadOnlyList<ArrangedSlide> arranged, ArrangedSlide slide)
    {
        for (int index = 0; index < arranged.Count; index++)
        {
            if (ReferenceEquals(arranged[index], slide))
                return index;
        }

        return -1;
    }

    private static string GroupLabel(Dictionary<string, string> labels, PlaybackInstance instance) =>
        labels.TryGetValue(instance.SectionGroupId, out string? label) && !string.IsNullOrWhiteSpace(label)
            ? label
            : instance.Slide.SectionLabel ?? instance.Slide.Section ?? string.Empty;

    private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
