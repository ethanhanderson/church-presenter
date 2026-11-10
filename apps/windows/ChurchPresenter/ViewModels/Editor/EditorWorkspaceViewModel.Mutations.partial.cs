using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
    private void SyncSessionForMutation()
    {
        if (Project == null || string.IsNullOrWhiteSpace(_currentPath))
            return;

        var selectedIds = CaptureSelectedLayerIds();
        bool dirty = _editorSession.IsDirty;
        bool alreadyLoaded = ReferenceEquals(_editorSession.Project, Project)
            && string.Equals(_editorSession.CurrentPath, _currentPath, StringComparison.OrdinalIgnoreCase);

        if (!alreadyLoaded)
        {
            _editorSession.Load(Project, _currentPath, SelectedSlide?.Id);
            if (dirty)
                _editorSession.SetDirty(true);
        }
        else if (SelectedSlide != null
            && !string.Equals(_editorSession.ActiveSlideId, SelectedSlide.Id, StringComparison.OrdinalIgnoreCase))
        {
            _editorSession.SetActiveSlideId(SelectedSlide.Id, clearLayerSelection: false);
        }

        _editorSession.SetSelectedLayerIds(selectedIds);
    }

    private bool ApplyMutationResult(EditorMutationResult? result, string? statusMessage = null)
    {
        if (result == null)
            return false;

        if (!result.Changed)
            return false;

        if (result.Project != null)
        {
            string[] selectedLayerIds = [..result.SelectedLayerIds];
            string? preferredPrimaryId = SelectedLayer?.Id;
            Project = result.Project;
            RefreshSlidesCollection();
            if (!string.IsNullOrWhiteSpace(result.SelectedSlideId))
                SelectSlideById(result.SelectedSlideId);

            ApplyLayerSelection(selectedLayerIds, preferredPrimaryId);
            SyncLayerTreeSelection();
        }

        if (_editorSession.IsDirty)
            MarkDirty(statusMessage ?? "Updated slide");
        else
            IsDirty = false;

        OnPropertyChanged(nameof(SelectedSlidePreview));
        OnPropertyChanged(nameof(ProjectPreview));
        RefreshLayersCollection();
        RefreshAdornerLayout();
        InvalidateCanvasScene();
        return true;
    }

    private void CommitSlideMutation(Action<PresentationSlide> mutation)
    {
        if (Project == null || SelectedSlide == null)
            return;

        if (_interactiveGeometryPreview)
        {
            mutation(SelectedSlide);
            MarkInteractivePreviewMutated();
            NotifyInteractivePreviewChanged();
            return;
        }

        SyncSessionForMutation();
        EditorMutationResult? result = _editorMutation.CommitActiveSlideMutation(mutation);
        if (ApplyMutationResult(result, "Updated slide"))
            return;

        var slideIndex = Project.Slides.FindIndex(slide => string.Equals(slide.Id, SelectedSlide.Id, StringComparison.OrdinalIgnoreCase));
        if (slideIndex < 0)
            return;

        var currentSlide = Project.Slides[slideIndex];
        var updatedSlide = PresentationModelUtilities.CloneSlide(currentSlide);
        mutation(updatedSlide);
        PresentationModelUtilities.NormalizeSlide(updatedSlide, Project.Manifest.SlideSize);
        if (AreEquivalent(currentSlide, updatedSlide))
            return;

        var selectedLayerIds = CaptureSelectedLayerIds();
        string? preferredPrimaryId = SelectedLayer?.Id;
        updatedSlide.UpdatedAt = DateTime.UtcNow.ToString("O");
        Project.Slides[slideIndex] = updatedSlide;
        PresentationModelUtilities.ReconcileArrangement(Project);
        RefreshSlidesCollection();
        SelectSlideById(updatedSlide.Id);
        ApplyLayerSelection(selectedLayerIds, preferredPrimaryId);

        RefreshLayersCollection();
        RefreshAdornerLayout();
        InvalidateCanvasScene();
        MarkDirty("Updated slide");
    }

    private void CommitLayerMutation(Action<SlideLayer> mutation)
    {
        if (SelectedLayer == null)
            return;

        if (_interactiveGeometryPreview)
        {
            mutation(SelectedLayer);
            MarkInteractivePreviewMutated();
            NotifyInteractivePreviewChanged();
            return;
        }

        SyncSessionForMutation();
        EditorMutationResult? result = _editorMutation.CommitActiveLayerMutation(mutation);
        if (ApplyMutationResult(result, "Updated layer"))
            return;

        var selectedLayerId = SelectedLayer.Id;
        CommitSlideMutation(slide =>
        {
            SlideLayer? layer = slide.Layers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, selectedLayerId, StringComparison.OrdinalIgnoreCase));
            if (layer == null)
                return;

            mutation(layer);
            PresentationModelUtilities.NormalizeLayer(layer, Project?.Manifest.SlideSize);
        });
    }
}
