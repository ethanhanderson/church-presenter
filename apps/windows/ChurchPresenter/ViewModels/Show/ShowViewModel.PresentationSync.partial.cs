using ChurchPresenter.Services.Documents;

namespace ChurchPresenter.ViewModels;

public partial class ShowViewModel
{
    /// <summary>
    /// Reloads the open presentation from disk when another workspace may have saved changes
    /// while Show was cached off-screen (for example after Editor slide reorder).
    /// </summary>
    public async Task RefreshOpenPresentationFromDiskAsync()
    {
        string? path = GetCurrentOpenPresentationPath();
        if (string.IsNullOrWhiteSpace(path))
            return;

        string? selectedSlideId = SelectedSlideId;
        string? selectedInstanceKey = _selectedSlideInstanceKey;
        string? selectedPresentationPath = SelectedSlidePresentationPath;

        _sessionCache.Invalidate(path);
        PresentationDocument? document = _sessionCache.GetOrLoad(path);
        if (document == null)
        {
            try
            {
                document = _presentationDocs.Open(path);
            }
            catch
            {
                return;
            }
        }

        _sessionCache.UpdateEntry(path, document);

        if (OpenProject != null
            && document.Project != null
            && TryApplyCommittedSlidesInPlace(document))
        {
            return;
        }

        await SetFocusedDocumentAsync(document, clearSelection: false).ConfigureAwait(true);

        if (!string.IsNullOrWhiteSpace(selectedSlideId))
        {
            await ActivateSlideSelectionAsync(
                selectedPresentationPath ?? path,
                selectedSlideId,
                selectedInstanceKey).ConfigureAwait(true);
        }
    }

    private async Task RefreshCommittedOpenPresentationAsync(
        string presentationPath,
        string? selectedSlideId = null,
        string? selectedInstanceKey = null,
        IReadOnlyList<SlideDeckSelectionKey>? restoreSelectionKeys = null)
    {
        if (string.IsNullOrWhiteSpace(presentationPath))
            return;

        _sessionCache.Invalidate(presentationPath);
        PresentationDocument? document = _sessionCache.GetOrLoad(presentationPath)
            ?? _presentationDocs.Open(presentationPath);
        _sessionCache.UpdateEntry(presentationPath, document);
        if (document.Project is null || !TryApplyCommittedSlidesInPlace(document))
            await SetFocusedDocumentAsync(document, clearSelection: false).ConfigureAwait(true);

        if (restoreSelectionKeys is { Count: > 1 })
        {
            RestoreSlideDeckSelection(restoreSelectionKeys, selectedSlideId, selectedInstanceKey, presentationPath);
            return;
        }

        if (!string.IsNullOrWhiteSpace(selectedSlideId))
        {
            await ActivateSlideSelectionAsync(presentationPath, selectedSlideId, selectedInstanceKey)
                .ConfigureAwait(true);
        }
    }

    internal void RestoreSlideDeckSelection(
        IReadOnlyList<SlideDeckSelectionKey> savedKeys,
        string? primarySlideId,
        string? primaryInstanceKey,
        string presentationPath)
    {
        if (string.IsNullOrWhiteSpace(primarySlideId))
            return;

        var visibleKeys = GetVisibleDeckSelectionKeys();
        var restoredKeys = new List<SlideDeckSelectionKey>();
        foreach (SlideDeckSelectionKey savedKey in savedKeys)
        {
            SlideDeckSelectionKey? restored = TryResolveRestoredSelectionKey(visibleKeys, savedKey, presentationPath);
            if (restored.HasValue)
                restoredKeys.Add(restored.Value);
        }

        if (restoredKeys.Count == 0)
        {
            _ = ActivateSlideSelectionAsync(presentationPath, primarySlideId, primaryInstanceKey);
            return;
        }

        string? resolvedPrimaryInstanceKey = restoredKeys
            .FirstOrDefault(key => string.Equals(key.SlideId, primarySlideId, StringComparison.OrdinalIgnoreCase))
            .InstanceKey;
        if (string.IsNullOrWhiteSpace(resolvedPrimaryInstanceKey))
            resolvedPrimaryInstanceKey = primaryInstanceKey;

        ApplySlideSelectionState(
            primarySlideId,
            presentationPath,
            resolvedPrimaryInstanceKey,
            userOverride: true,
            selectedKeys: restoredKeys,
            anchorKey: _selectionAnchor);
    }

    private SlideDeckSelectionKey? TryResolveRestoredSelectionKey(
        IReadOnlyList<SlideDeckSelectionKey> visibleKeys,
        SlideDeckSelectionKey savedKey,
        string presentationPath)
    {
        SlideDeckSelectionKey? fallback = null;
        foreach (SlideDeckSelectionKey visibleKey in visibleKeys)
        {
            if (!string.Equals(visibleKey.SlideId, savedKey.SlideId, StringComparison.OrdinalIgnoreCase)
                || !PathsMatch(visibleKey.PresentationPath, savedKey.PresentationPath ?? presentationPath))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(savedKey.InstanceKey)
                && string.Equals(visibleKey.InstanceKey, savedKey.InstanceKey, StringComparison.OrdinalIgnoreCase))
            {
                return visibleKey;
            }

            fallback ??= visibleKey;
        }

        return fallback;
    }

    private bool TryApplyCommittedSlidesInPlace(PresentationDocument document)
    {
        if (document.Project is null || OpenDocument?.Project is null)
            return false;

        if (!PresentationSlideOrderMatches(OpenDocument.Project, document.Project))
            return false;

        OpenDocument = document;
        Slides.ReplaceAll(document.Project.Slides);
        _activePresentation.SetCurrentPresentation(document.Project, document.SourcePath);
        ApplyCommittedSlidesToDeckItems(document.Project, document.SourcePath);
        FinishInPlaceSlideMutation();
        return true;
    }

    private void ApplyCommittedSlidesToDeckItems(
        PresentationProject project,
        string presentationPath,
        bool forceRefresh = true)
    {
        foreach (ShowSlideDeckItem item in EnumerateDeckThumbnailItems())
        {
            if (!PathsMatchNullable(ResolveItemPresentationPath(item), presentationPath))
                continue;

            item.SyncThumbnailProject(project);

            PresentationSlide? updatedSlide = project.Slides.FirstOrDefault(slide =>
                string.Equals(slide.Id, item.Slide.Id, StringComparison.OrdinalIgnoreCase));
            if (updatedSlide is null)
                continue;

            if (!forceRefresh
                && string.Equals(item.Slide.UpdatedAt, updatedSlide.UpdatedAt, StringComparison.Ordinal))
            {
                continue;
            }

            item.ApplySlideModel(updatedSlide);
        }
    }

    private void FinishInPlaceSlideMutation()
    {
        RebuildPlaybackSequence();
        RebuildGroupedSections();
        RefreshContiguousGroupFooterLabelsEverywhere();
        SyncBrowseStackSlideRowsFromSlideDeck();
        RefreshAllSlideDeckState();
        NotifyCenterPanes();
        NotifyArrangementState();
    }

    private static bool PresentationSlideOrderMatches(PresentationProject left, PresentationProject right)
    {
        if (left.Slides.Count != right.Slides.Count)
            return false;

        for (int index = 0; index < left.Slides.Count; index++)
        {
            if (!string.Equals(left.Slides[index].Id, right.Slides[index].Id, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }
}
