using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Show.Deck;

namespace ChurchPresenter.ViewModels;

public partial class ShowViewModel
{
    public bool CanReorderDeckSlides => OpenProject != null && OpenDocument != null;

    private bool IsCustomArrangementActive =>
        !string.IsNullOrEmpty(_playbackSequence.ActiveArrangementId)
        && !string.Equals(_playbackSequence.ActiveArrangementId, "natural", StringComparison.OrdinalIgnoreCase);

    public async Task ReorderSlideAsync(
        string presentationPath,
        string sourceSlideId,
        string? sourceInstanceKey,
        string anchorSlideId,
        string? anchorInstanceKey,
        SlidePastePosition position,
        ShowPresentationDeckSection? targetGroup = null)
    {
        if (!CanReorderDeckSlides
            || string.IsNullOrWhiteSpace(presentationPath)
            || string.IsNullOrWhiteSpace(sourceSlideId)
            || string.IsNullOrWhiteSpace(anchorSlideId))
        {
            return;
        }

        var openPath = GetCurrentOpenPresentationPath();
        if (string.IsNullOrWhiteSpace(openPath)
            || !PathsMatch(openPath, presentationPath))
        {
            return;
        }

        sourceInstanceKey = NormalizeInstanceKey(sourceSlideId, sourceInstanceKey);
        anchorInstanceKey = NormalizeInstanceKey(anchorSlideId, anchorInstanceKey);

        IReadOnlyList<string> sourceSlideIds = ResolveReorderSourceSlideIds(
            presentationPath,
            sourceSlideId,
            sourceInstanceKey);

        if (sourceSlideIds.Contains(anchorSlideId, StringComparer.OrdinalIgnoreCase))
            return;

        var savedSelectionKeys = _selectedSlideKeys.Count > 1
            ? _selectedSlideKeys.ToList()
            : null;

        if (IsCustomArrangementActive && sourceSlideIds.Count == 1)
        {
            await ReorderSlideInCustomArrangementAsync(
                presentationPath,
                sourceSlideId,
                sourceInstanceKey,
                anchorSlideId,
                anchorInstanceKey,
                position,
                targetGroup).ConfigureAwait(true);
            return;
        }

        await ReorderSlidesInMasterAsync(
            presentationPath,
            sourceSlideIds,
            anchorSlideId,
            position,
            targetGroup,
            sourceSlideId,
            sourceInstanceKey,
            anchorInstanceKey,
            savedSelectionKeys).ConfigureAwait(true);
    }

    /// <summary>
    /// Ordered master slide ids to move when dragging from the deck; expands to the full selection when the dragged row is selected.
    /// </summary>
    internal IReadOnlyList<string> ResolveReorderSourceSlideIds(
        string presentationPath,
        string draggedSlideId,
        string? draggedInstanceKey)
    {
        draggedInstanceKey = NormalizeInstanceKey(draggedSlideId, draggedInstanceKey);
        IReadOnlyList<SlideDeckSelectionKey> selectionKeys = ResolveReorderSelectionKeys(
            presentationPath,
            draggedSlideId,
            draggedInstanceKey);

        var slideIds = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SlideDeckSelectionKey key in selectionKeys)
        {
            if (seen.Add(key.SlideId))
                slideIds.Add(key.SlideId);
        }

        return slideIds;
    }

    private IReadOnlyList<SlideDeckSelectionKey> ResolveReorderSelectionKeys(
        string presentationPath,
        string draggedSlideId,
        string draggedInstanceKey)
    {
        var draggedKey = new SlideDeckSelectionKey(presentationPath, draggedSlideId, draggedInstanceKey);
        if (_selectedSlideKeys.Count <= 1
            || !_selectedSlideKeys.Any(key => SelectionKeysEqual(key, draggedKey)))
        {
            return (SlideDeckSelectionKey[])[draggedKey];
        }

        var keys = new List<SlideDeckSelectionKey>();
        foreach (SlideDeckSelectionKey visibleKey in GetVisibleDeckSelectionKeys())
        {
            if (!PathsMatch(visibleKey.PresentationPath, presentationPath))
                continue;

            if (_selectedSlideKeys.Any(key => SelectionKeysEqual(key, visibleKey)))
                keys.Add(visibleKey);
        }

        return keys.Count == 0 ? [draggedKey] : keys;
    }

    /// <summary>Visible deck rows for the current reorder drag, in deck order.</summary>
    internal IReadOnlyList<ShowSlideDeckItem> ResolveReorderDragDeckItems(
        string presentationPath,
        string draggedSlideId,
        string? draggedInstanceKey)
    {
        draggedInstanceKey = NormalizeInstanceKey(draggedSlideId, draggedInstanceKey);
        IReadOnlyList<SlideDeckSelectionKey> selectionKeys = ResolveReorderSelectionKeys(
            presentationPath,
            draggedSlideId,
            draggedInstanceKey);

        var items = new List<ShowSlideDeckItem>();
        foreach (SlideDeckSelectionKey key in selectionKeys)
        {
            ShowSlideDeckItem? item = FindDeckItemForSelectionKey(key, presentationPath);
            if (item != null)
                items.Add(item);
        }

        if (items.Count > 0)
            return items;

        ShowSlideDeckItem? dragged = FindDeckItemForSelectionKey(
            new SlideDeckSelectionKey(presentationPath, draggedSlideId, draggedInstanceKey),
            presentationPath);
        return dragged == null ? Array.Empty<ShowSlideDeckItem>() : [dragged];
    }

    private ShowSlideDeckItem? FindDeckItemForSelectionKey(SlideDeckSelectionKey key, string presentationPath)
    {
        foreach (ShowSlideDeckItem item in SlideDeckItems)
        {
            if (DeckItemMatchesSelectionKey(item, key, presentationPath))
                return item;
        }

        foreach (ShowPresentationDeckSection section in BrowseStackSections)
        {
            foreach (ShowSlideDeckItem item in section.SlideRows)
            {
                if (DeckItemMatchesSelectionKey(item, key, section.PresentationPath ?? presentationPath))
                    return item;
            }
        }

        return null;
    }

    private bool DeckItemMatchesSelectionKey(
        ShowSlideDeckItem item,
        SlideDeckSelectionKey key,
        string presentationPath)
    {
        if (!string.Equals(item.Slide.Id, key.SlideId, StringComparison.OrdinalIgnoreCase))
            return false;

        string itemPath = ResolveItemPresentationPath(item) ?? presentationPath;
        if (!PathsMatch(itemPath, key.PresentationPath ?? presentationPath))
            return false;

        return string.Equals(item.InstanceKey, key.InstanceKey, StringComparison.OrdinalIgnoreCase);
    }

    private async Task ReorderSlideInCustomArrangementAsync(
        string presentationPath,
        string sourceSlideId,
        string sourceInstanceKey,
        string anchorSlideId,
        string anchorInstanceKey,
        SlidePastePosition position,
        ShowPresentationDeckSection? targetGroup)
    {
        PlaybackInstance? sourceInst = _playbackSequence.FindByInstanceKey(sourceInstanceKey)
            ?? _playbackSequence.Instances.FirstOrDefault(i =>
                string.Equals(i.SlideId, sourceSlideId, StringComparison.OrdinalIgnoreCase));
        PlaybackInstance? anchorInst = _playbackSequence.FindByInstanceKey(anchorInstanceKey)
            ?? _playbackSequence.Instances.FirstOrDefault(i =>
                string.Equals(i.SlideId, anchorSlideId, StringComparison.OrdinalIgnoreCase));

        if (sourceInst == null || anchorInst == null)
            return;

        if (sourceInst.SectionGroupId == anchorInst.SectionGroupId
            && sourceInst.OccurrenceIndex == anchorInst.OccurrenceIndex)
        {
            await ReorderSlideInMasterAsync(
                presentationPath,
                sourceSlideId,
                anchorSlideId,
                position,
                targetGroup,
                sourceInstanceKey,
                anchorInstanceKey).ConfigureAwait(true);
            return;
        }

        if (!string.Equals(sourceInst.SectionGroupId, anchorInst.SectionGroupId, StringComparison.OrdinalIgnoreCase))
        {
            await ReorderSlideInMasterAsync(
                presentationPath,
                sourceSlideId,
                anchorSlideId,
                position,
                targetGroup,
                sourceInstanceKey,
                anchorInstanceKey).ConfigureAwait(true);
            return;
        }

        NamedArrangement? arrangement = ResolveActiveNamedArrangement(OpenProject!);
        if (arrangement == null || arrangement.IsNatural)
            return;

        int sourceGroupRefIndex = PresentationModelUtilities.FindArrangementGroupRefIndex(
            arrangement.Groups,
            sourceInst.SectionGroupId,
            sourceInst.OccurrenceIndex);
        int anchorGroupRefIndex = PresentationModelUtilities.FindArrangementGroupRefIndex(
            arrangement.Groups,
            anchorInst.SectionGroupId,
            anchorInst.OccurrenceIndex);

        if (sourceGroupRefIndex < 0 || anchorGroupRefIndex < 0)
            return;

        PresentationModelUtilities.MoveArrangementGroupRef(
            arrangement,
            sourceGroupRefIndex,
            anchorGroupRefIndex,
            position);

        await PersistArrangementReorderAsync(presentationPath, sourceSlideId, sourceInst.SectionGroupId).ConfigureAwait(true);
        StatusMessage = "Reordered arrangement";
    }

    private async Task ReorderSlideInMasterAsync(
        string presentationPath,
        string sourceSlideId,
        string anchorSlideId,
        SlidePastePosition position,
        ShowPresentationDeckSection? targetGroup,
        string? sourceInstanceKey,
        string? anchorInstanceKey = null)
        => await ReorderSlidesInMasterAsync(
            presentationPath,
            (string[])[sourceSlideId],
            anchorSlideId,
            position,
            targetGroup,
            sourceSlideId,
            sourceInstanceKey,
            anchorInstanceKey).ConfigureAwait(true);

    private async Task ReorderSlidesInMasterAsync(
        string presentationPath,
        IReadOnlyList<string> sourceSlideIds,
        string anchorSlideId,
        SlidePastePosition position,
        ShowPresentationDeckSection? targetGroup,
        string primarySourceSlideId,
        string? primarySourceInstanceKey,
        string? anchorInstanceKey = null,
        IReadOnlyList<SlideDeckSelectionKey>? restoreSelectionKeys = null)
    {
        if (sourceSlideIds.Count == 0)
            return;

        ShowPresentationDeckSection? sourceGroup = FindDeckGroupContaining(primarySourceSlideId, primarySourceInstanceKey);
        targetGroup ??= FindDeckGroupContaining(anchorSlideId, anchorInstanceKey);

        bool crossGroup = IsCrossGroupDeckMove(sourceGroup, targetGroup, primarySourceSlideId, anchorSlideId);

        PresentationSlide? sectionTemplate = crossGroup
            ? ResolveSectionTemplate(targetGroup, anchorSlideId)
                ?? OpenProject?.Slides.FirstOrDefault(slide =>
                    string.Equals(slide.Id, anchorSlideId, StringComparison.OrdinalIgnoreCase))
            : null;

        SlideItemMutationResult result = await _slideItemActions
            .MoveSlidesRelativeAsync(
                presentationPath,
                sourceSlideIds,
                anchorSlideId,
                position,
                sectionTemplate == null
                    ? null
                    : slide =>
                    {
                        slide.Section = sectionTemplate.Section;
                        slide.SectionLabel = sectionTemplate.SectionLabel;
                        slide.SectionIndex = sectionTemplate.SectionIndex;
                    })
            .ConfigureAwait(true);

        await RefreshCommittedOpenPresentationAsync(
            result.PresentationPath,
            result.SelectedSlideId,
            primarySourceInstanceKey,
            restoreSelectionKeys).ConfigureAwait(true);

        StatusMessage = crossGroup
            ? sourceSlideIds.Count == 1 ? "Moved slide to group" : $"Moved {sourceSlideIds.Count} slides to group"
            : sourceSlideIds.Count == 1 ? "Reordered slides" : $"Reordered {sourceSlideIds.Count} slides";
    }

    private bool IsCrossGroupDeckMove(
        ShowPresentationDeckSection? sourceGroup,
        ShowPresentationDeckSection? targetGroup,
        string sourceSlideId,
        string anchorSlideId)
    {
        if (targetGroup != null && sourceGroup != null)
            return !ReferenceEquals(sourceGroup, targetGroup);

        if (OpenProject == null)
            return false;

        PresentationSlide? sourceSlide = OpenProject.Slides.FirstOrDefault(slide =>
            string.Equals(slide.Id, sourceSlideId, StringComparison.OrdinalIgnoreCase));
        PresentationSlide? anchorSlide = OpenProject.Slides.FirstOrDefault(slide =>
            string.Equals(slide.Id, anchorSlideId, StringComparison.OrdinalIgnoreCase));

        if (sourceSlide == null || anchorSlide == null)
            return false;

        return !PresentationModelUtilities.SlidesBelongToSameSectionRun(sourceSlide, anchorSlide);
    }

    private async Task PersistArrangementReorderAsync(
        string presentationPath,
        string selectedSlideId,
        string movedSectionGroupId)
    {
        if (OpenProject == null || string.IsNullOrWhiteSpace(OpenDocument?.SourcePath))
            return;

        PresentationCommitResult commitResult = await _presentationCommit
            .CommitAsync(OpenProject, OpenDocument.SourcePath, selectedSlideId)
            .ConfigureAwait(true);

        OpenDocument = commitResult.Document;
        await SetFocusedDocumentAsync(commitResult.Document, clearSelection: false).ConfigureAwait(true);

        string? instanceKey = ResolveInstanceKeyAfterArrangementGroupMove(selectedSlideId, movedSectionGroupId);
        await ActivateSlideSelectionAsync(presentationPath, selectedSlideId, instanceKey).ConfigureAwait(true);
    }

    private string? ResolveInstanceKeyAfterArrangementGroupMove(string slideId, string sectionGroupId)
    {
        foreach (PlaybackInstance instance in _playbackSequence.Instances)
        {
            if (string.Equals(instance.SlideId, slideId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(instance.SectionGroupId, sectionGroupId, StringComparison.OrdinalIgnoreCase))
            {
                return instance.InstanceKey;
            }
        }

        return _playbackSequence.Instances
            .FirstOrDefault(i => string.Equals(i.SlideId, slideId, StringComparison.OrdinalIgnoreCase))
            ?.InstanceKey;
    }

    private static string NormalizeInstanceKey(string slideId, string? instanceKey) =>
        string.IsNullOrWhiteSpace(instanceKey) ? slideId : instanceKey;

    public ShowPresentationDeckSection? FindDeckGroupContaining(string slideId, string? instanceKey = null)
    {
        foreach (ShowPresentationDeckSection group in SlideDeckGroupedSections)
        {
            if (TryGroupContainsSlide(group, slideId, instanceKey))
                return group;
        }

        foreach (ShowPresentationDeckSection section in BrowseStackSections)
        {
            foreach (ShowPresentationDeckSection group in section.GroupedSlideSections)
            {
                if (TryGroupContainsSlide(group, slideId, instanceKey))
                    return group;
            }
        }

        return null;
    }

    private static bool TryGroupContainsSlide(
        ShowPresentationDeckSection group,
        string slideId,
        string? instanceKey)
    {
        foreach (ShowSlideDeckItem item in group.SlideRows)
        {
            if (!string.Equals(item.Slide.Id, slideId, StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.IsNullOrWhiteSpace(instanceKey)
                || string.Equals(item.InstanceKey, instanceKey, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static PresentationSlide? ResolveSectionTemplate(
        ShowPresentationDeckSection? targetGroup,
        string anchorSlideId)
    {
        if (targetGroup != null)
        {
            foreach (ShowSlideDeckItem item in targetGroup.SlideRows)
            {
                if (string.Equals(item.Slide.Id, anchorSlideId, StringComparison.OrdinalIgnoreCase))
                    return item.Slide;
            }

            if (targetGroup.SlideRows.Count > 0)
                return targetGroup.SlideRows[0].Slide;
        }

        return null;
    }
}
