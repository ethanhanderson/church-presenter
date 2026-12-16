using System.Text.Json;

using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Show.Deck;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Document mutations for the editor with shared persistence/invalidation pipeline.
/// Every Editor gesture reaches the document through this service; host lists only re-project after a result (I70, I79).
/// Missing (target): <c>EditorMutationResult? AddLiveInputLayer(string sourceId, string? name = null)</c> (AUTH-068). Gap: C438.
/// </summary>
public interface IEditorMutationService
{
    /// <summary>
    /// Ensures: null without a project or active slide; otherwise the mutation runs on a clone of the active slide;
    /// an equivalent result returns <c>Changed = false</c> and leaves the session clean; a change replaces the slide,
    /// stamps <c>updatedAt</c>, keeps surviving selected ids, and sets the session dirty (debounced autosave, no disk write).
    /// </summary>
    EditorMutationResult? CommitActiveSlideMutation(Action<PresentationSlide> mutation);

    EditorMutationResult? CommitActiveLayerMutation(Action<SlideLayer> mutation);

    EditorMutationResult? AddTextLayer();

    EditorMutationResult? AddShapeLayer(string shapeType = "rectangle");

    EditorMutationResult? AddMediaLayer(string mediaId, string mediaType, string? name = null);

    EditorMutationResult? AddVideoLayer(string mediaId, string? name = null);

    EditorMutationResult? AddWebLayer(string url, string? name = null);

    EditorMutationResult? AddPenLayer(string path = "M 100 100 L 300 200");

    EditorMutationResult? DeleteSelectedLayers(IReadOnlyList<string> layerIds);

    /// <summary>Deep-clones layers, assigns new ids, offsets position, inserts after originals, and selects clones.</summary>
    EditorMutationResult? DuplicateSelectedLayers(
        IReadOnlyList<string> layerIds,
        double offsetX = 16,
        double offsetY = 16);

    /// <summary>
    /// Object List drag rewrites z-order (AUTH-023, REQ-EDT-004).
    /// Ensures: listed known ids come first in the given order, unlisted ids keep their relative order after them;
    /// unknown ids are ignored; selection is kept; same order → <c>Changed = false</c>.
    /// </summary>
    EditorMutationResult? ReorderLayers(IReadOnlyList<string> orderedLayerIds);

    /// <summary>
    /// Ensures: inserts one blank slide (no layers, transparent background) and selects it.
    /// Ensures (target, AUTH-004, REQ-EDT-010): structural ops persist immediately when a save path exists (I71).
    /// Gap: C402 (only marks the session dirty; the host debounces it as a created change).
    /// </summary>
    EditorMutationResult? AddSlide();

    /// <summary>Ensures: as <see cref="AddSlide"/>, inserted after the active slide in the same section. Gap: C402.</summary>
    EditorMutationResult? AddSlideAfterActiveSlide();

    Task<EditorMutationResult?> SaveAsync(string presentationPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ensures: commits through <see cref="IPresentationCommitService"/>, reloads the session from the result, and clears dirty.
    /// Ensures (target, EDT §9): a zero-size <c>slideSize</c> is rejected before any write. Gap: C428.
    /// </summary>
    Task<EditorMutationResult?> SaveProjectAsync(PresentationProject project, string presentationPath, string? selectedSlideId, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class EditorMutationService(
    IPresentationCommitService presentationCommit,
    IEditorSessionService session,
    ILogger<EditorMutationService> logger) : IEditorMutationService
{
    private static readonly JsonSerializerOptions JsonOptions = PresentationJsonSerialization.CreateOptions();

    private readonly IPresentationCommitService _presentationCommit = presentationCommit ?? throw new ArgumentNullException(nameof(presentationCommit));
    private readonly IEditorSessionService _session = session ?? throw new ArgumentNullException(nameof(session));
    private readonly ILogger<EditorMutationService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <inheritdoc />
    public EditorMutationResult? CommitActiveSlideMutation(Action<PresentationSlide> mutation)
    {
        if (_session.Project == null || _session.ActiveSlide == null)
            return null;

        return CommitSlideMutation(_session.ActiveSlide.Id, mutation);
    }

    /// <inheritdoc />
    public EditorMutationResult? CommitActiveLayerMutation(Action<SlideLayer> mutation)
    {
        string? layerId = _session.SelectedLayerIds.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(layerId))
            return null;

        return CommitSlideMutation(_session.ActiveSlideId!, slide =>
        {
            SlideLayer? layer = slide.Layers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
            if (layer == null)
                return;

            mutation(layer);
            PresentationModelUtilities.NormalizeLayer(layer, _session.Project?.Manifest.SlideSize);
        });
    }

    /// <inheritdoc />
    public EditorMutationResult? AddTextLayer()
    {
        if (_session.Project == null || _session.ActiveSlide == null)
            return null;

        TextLayer layer = PresentationModelUtilities.CreateTextLayer("New text", slideSize: _session.Project.Manifest.SlideSize);
        return CommitSlideMutation(_session.ActiveSlide.Id, slide =>
        {
            SlideTextBlock block = PresentationModelUtilities.CreateTextBlock("New text", "body", layer.Name, layer.Id);
            layer.TextBinding = new ThemeTextBinding
            {
                TextBlockId = block.Id,
                Role = block.Role,
                FallbackIndex = slide.TextBlocks.Count,
                PlaceholderText = "New text",
            };
            slide.TextBlocks.Add(block);
            slide.Layers.Add(layer);
        }, selectLayerId: layer.Id);
    }

    /// <inheritdoc />
    public EditorMutationResult? AddShapeLayer(string shapeType = "rectangle")
    {
        if (_session.Project == null || _session.ActiveSlide == null)
            return null;

        ShapeLayer layer = PresentationModelUtilities.CreateShapeLayer(shapeType, _session.Project.Manifest.SlideSize);
        return CommitSlideMutation(_session.ActiveSlide.Id, slide => slide.Layers.Add(layer), selectLayerId: layer.Id);
    }

    /// <inheritdoc />
    public EditorMutationResult? AddPenLayer(string path = "M 100 100 L 300 200")
    {
        if (_session.Project == null || _session.ActiveSlide == null)
            return null;

        var layer = new VectorLayer
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = "Path",
            Path = path,
        };
        PresentationModelUtilities.NormalizeLayer(layer, _session.Project.Manifest.SlideSize);
        return CommitSlideMutation(_session.ActiveSlide.Id, slide => slide.Layers.Add(layer), selectLayerId: layer.Id);
    }

    /// <inheritdoc />
    public EditorMutationResult? AddWebLayer(string url, string? name = null)
    {
        if (_session.Project == null || _session.ActiveSlide == null)
            return null;

        var layer = new WebLayer
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? "Web" : name,
            Url = url,
        };
        PresentationModelUtilities.NormalizeLayer(layer, _session.Project.Manifest.SlideSize);
        return CommitSlideMutation(_session.ActiveSlide.Id, slide => slide.Layers.Add(layer), selectLayerId: layer.Id);
    }

    /// <inheritdoc />
    public EditorMutationResult? AddVideoLayer(string mediaId, string? name = null)
    {
        if (_session.Project == null || _session.ActiveSlide == null)
            return null;

        var layer = new MediaLayer
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? "Video" : name,
            MediaType = "video",
            MediaId = mediaId,
        };
        PresentationModelUtilities.NormalizeLayer(layer, _session.Project.Manifest.SlideSize);
        return CommitSlideMutation(_session.ActiveSlide.Id, slide => slide.Layers.Add(layer), selectLayerId: layer.Id);
    }

    /// <inheritdoc />
    public EditorMutationResult? AddMediaLayer(string mediaId, string mediaType, string? name = null)
    {
        if (_session.Project == null || _session.ActiveSlide == null)
            return null;

        var layer = new MediaLayer
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? "Media" : name,
            MediaType = mediaType,
            MediaId = mediaId,
        };
        PresentationModelUtilities.NormalizeLayer(layer, _session.Project.Manifest.SlideSize);
        return CommitSlideMutation(_session.ActiveSlide.Id, slide => slide.Layers.Add(layer), selectLayerId: layer.Id);
    }

    /// <inheritdoc />
    public EditorMutationResult? DeleteSelectedLayers(IReadOnlyList<string> layerIds)
    {
        if (_session.Project == null || _session.ActiveSlide == null || layerIds.Count == 0)
            return null;

        return CommitSlideMutation(_session.ActiveSlide.Id, slide =>
        {
            slide.Layers.RemoveAll(layer => layerIds.Contains(layer.Id, StringComparer.OrdinalIgnoreCase));
        }, selectLayerId: null);
    }

    /// <inheritdoc />
    public EditorMutationResult? DuplicateSelectedLayers(
        IReadOnlyList<string> layerIds,
        double offsetX = 16,
        double offsetY = 16)
    {
        if (_session.Project == null || _session.ActiveSlide == null || layerIds.Count == 0)
            return null;

        var newLayerIds = new List<string>();
        EditorMutationResult? result = CommitSlideMutation(
            _session.ActiveSlide.Id,
            slide =>
            {
                var sourceLayers = slide.Layers
                    .Select((layer, index) => (layer, index))
                    .Where(entry => layerIds.Contains(entry.layer.Id, StringComparer.OrdinalIgnoreCase))
                    .OrderBy(entry => entry.index)
                    .ToList();
                if (sourceLayers.Count == 0)
                    return;

                int insertIndex = sourceLayers[^1].index + 1;
                var clones = new List<SlideLayer>(sourceLayers.Count);
                foreach ((SlideLayer layer, _) in sourceLayers)
                {
                    SlideLayer? clone = PresentationModelUtilities.DeepClone(layer);
                    if (clone == null)
                        continue;

                    clone.Id = Guid.NewGuid().ToString("N");
                    clone.Transform.X += offsetX;
                    clone.Transform.Y += offsetY;
                    PresentationModelUtilities.NormalizeLayer(clone, _session.Project?.Manifest.SlideSize);
                    clones.Add(clone);
                    newLayerIds.Add(clone.Id);
                }

                slide.Layers.InsertRange(insertIndex, clones);
            },
            replacementLayerSelection: null);

        if (result == null || !result.Changed || newLayerIds.Count == 0)
            return result;

        _session.SetSelectedLayerIds(newLayerIds);
        return new EditorMutationResult
        {
            Project = _session.Project,
            SelectedSlideId = _session.ActiveSlideId,
            SelectedLayerIds = [..newLayerIds],
            Changed = true,
        };
    }

    /// <inheritdoc />
    public EditorMutationResult? ReorderLayers(IReadOnlyList<string> orderedLayerIds)
    {
        if (_session.Project == null || _session.ActiveSlide == null)
            return null;

        var currentIds = _session.ActiveSlide.Layers.Select(layer => layer.Id).ToList();
        var desiredIds = new List<string>(currentIds.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in orderedLayerIds)
        {
            if (seen.Add(id) && currentIds.Contains(id, StringComparer.OrdinalIgnoreCase))
                desiredIds.Add(id);
        }

        foreach (string id in currentIds)
        {
            if (seen.Add(id))
                desiredIds.Add(id);
        }

        if (LayerZOrder.SequenceEqual(currentIds, desiredIds))
        {
            return new EditorMutationResult
            {
                Project = _session.Project,
                SelectedSlideId = _session.ActiveSlide.Id,
                SelectedLayerIds = [.._session.SelectedLayerIds],
                Changed = false,
            };
        }

        return CommitSlideMutation(_session.ActiveSlide.Id, slide =>
        {
            var lookup = slide.Layers.ToDictionary(layer => layer.Id, StringComparer.OrdinalIgnoreCase);
            var reordered = new List<SlideLayer>(desiredIds.Count);
            foreach (string id in desiredIds)
            {
                if (lookup.TryGetValue(id, out SlideLayer? layer))
                    reordered.Add(layer);
            }

            slide.Layers.Clear();
            slide.Layers.AddRange(reordered);
        });
    }

    /// <inheritdoc />
    public EditorMutationResult? AddSlide()
    {
        if (_session.Project == null)
            return null;

        return InsertSlide(_session.Project.Slides.Count, sectionTemplate: null);
    }

    /// <inheritdoc />
    public EditorMutationResult? AddSlideAfterActiveSlide()
    {
        if (_session.Project == null || string.IsNullOrWhiteSpace(_session.ActiveSlideId))
            return null;

        int anchorIndex = _session.Project.Slides.FindIndex(slide =>
            string.Equals(slide.Id, _session.ActiveSlideId, StringComparison.OrdinalIgnoreCase));
        if (anchorIndex < 0)
            return null;

        PresentationSlide anchorSlide = _session.Project.Slides[anchorIndex];
        return InsertSlide(anchorIndex + 1, anchorSlide);
    }

    private EditorMutationResult? InsertSlide(int insertIndex, PresentationSlide? sectionTemplate)
    {
        if (_session.Project == null)
            return null;

        PresentationSlide slide = PresentationModelUtilities.CreateSlide("blank", slideSize: _session.Project.Manifest.SlideSize);
        if (sectionTemplate != null)
        {
            slide.Section = sectionTemplate.Section;
            slide.SectionLabel = sectionTemplate.SectionLabel;
            slide.SectionIndex = sectionTemplate.SectionIndex;
        }

        insertIndex = Math.Clamp(insertIndex, 0, _session.Project.Slides.Count);
        _session.Project.Slides.Insert(insertIndex, slide);
        PresentationModelUtilities.ReconcileArrangement(_session.Project);
        _session.SetActiveSlideId(slide.Id, clearLayerSelection: true);
        _session.SetDirty(true);

        return new EditorMutationResult
        {
            Project = _session.Project,
            SelectedSlideId = slide.Id,
            Changed = true,
        };
    }

    /// <inheritdoc />
    public async Task<EditorMutationResult?> SaveAsync(string presentationPath, CancellationToken cancellationToken = default)
    {
        if (_session.Project == null)
            return null;

        return await SaveProjectAsync(_session.Project, presentationPath, _session.ActiveSlideId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<EditorMutationResult?> SaveProjectAsync(
        PresentationProject project,
        string presentationPath,
        string? selectedSlideId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(presentationPath);

        PresentationCommitResult commitResult = await _presentationCommit
            .CommitAsync(project, presentationPath, selectedSlideId, cancellationToken)
            .ConfigureAwait(false);

        _session.Load(commitResult.Project, presentationPath, selectedSlideId);
        _session.SetDirty(false);

        _logger.LogInformation("Editor saved presentation to {PresentationPath}.", presentationPath);

        return new EditorMutationResult
        {
            Project = commitResult.Project,
            SelectedSlideId = selectedSlideId,
            SelectedLayerIds = [.._session.SelectedLayerIds],
            Changed = true,
        };
    }

    private EditorMutationResult? CommitSlideMutation(
        string slideId,
        Action<PresentationSlide> mutation,
        string? selectLayerId = null,
        IReadOnlyList<string>? replacementLayerSelection = null)
    {
        if (_session.Project == null)
            return null;

        int slideIndex = _session.Project.Slides.FindIndex(slide =>
            string.Equals(slide.Id, slideId, StringComparison.OrdinalIgnoreCase));
        if (slideIndex < 0)
            return null;

        PresentationSlide currentSlide = _session.Project.Slides[slideIndex];
        PresentationSlide updatedSlide = PresentationModelUtilities.CloneSlide(currentSlide);
        mutation(updatedSlide);
        PresentationModelUtilities.NormalizeSlide(updatedSlide, _session.Project.Manifest.SlideSize);
        if (AreEquivalent(currentSlide, updatedSlide))
            return new EditorMutationResult { Project = _session.Project, SelectedSlideId = slideId, Changed = false };

        var retainedLayerIds = _session.SelectedLayerIds.ToList();
        updatedSlide.UpdatedAt = DateTime.UtcNow.ToString("O");
        _session.Project.Slides[slideIndex] = updatedSlide;
        PresentationModelUtilities.ReconcileArrangement(_session.Project);
        _session.SetActiveSlideId(updatedSlide.Id, clearLayerSelection: false);
        if (replacementLayerSelection != null)
            _session.SetSelectedLayerIds(replacementLayerSelection);
        else if (!string.IsNullOrWhiteSpace(selectLayerId))
            _session.SetSelectedLayerIds([selectLayerId]);
        else
        {
            var remaining = retainedLayerIds
                .Where(id => updatedSlide.Layers.Any(layer =>
                    string.Equals(layer.Id, id, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            _session.SetSelectedLayerIds(remaining);
        }
        _session.SetDirty(true);

        return new EditorMutationResult
        {
            Project = _session.Project,
            SelectedSlideId = updatedSlide.Id,
            SelectedLayerIds = [.._session.SelectedLayerIds],
            Changed = true,
        };
    }

    private static bool AreEquivalent<T>(T current, T updated) =>
        string.Equals(
            JsonSerializer.Serialize(current, JsonOptions),
            JsonSerializer.Serialize(updated, JsonOptions),
            StringComparison.Ordinal);
}
