using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.Input;

using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Show.Deck;

using Microsoft.UI.Xaml.Media;

using Windows.UI;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
    public ObservableCollection<EditorSlideGroupItem> SlideGroups { get; } = new();

    [RelayCommand]
    private void CopySlideTextStyle()
    {
        if (SelectedSlide == null)
            return;

        _textStyleClipboard.SetFromSlide(SelectedSlide);
        StatusMessage = "Copied text style from slide";
    }

    [RelayCommand]
    private void ApplyThemeToSlide()
    {
        if (SelectedSlide == null || SelectedThemeForSlide == null || SelectedThemeSlideForSlide == null)
        {
            StatusMessage = "Choose a theme and slide style in the inspector first";
            return;
        }

        CommitSlideMutation(slide =>
            _themeApplier.ApplyLinkedTheme(Project!, slide, SelectedThemeForSlide, SelectedThemeSlideForSlide));
        RefreshThemeState();
        MarkDirty("Applied theme to slide");
    }

    public void AssignSlideGroup(string slideId, string? section)
    {
        if (Project == null)
            return;

        SelectSlideById(slideId);
        CommitSlideMutation(slide =>
        {
            if (string.IsNullOrWhiteSpace(section))
            {
                slide.Section = null;
                slide.SectionLabel = null;
                return;
            }

            slide.Section = section;
            slide.SectionLabel = PresentationModelUtilities.FormatSectionLabel(section, slide.SectionIndex);
        });
        RefreshSlideGroups();
        MarkDirty(string.IsNullOrWhiteSpace(section)
            ? "Cleared slide group"
            : $"Assigned slide to {PresentationModelUtilities.FormatSectionLabel(section)}");
    }

    public async Task ReorderSlideAsync(
        string sourceSlideId,
        string anchorSlideId,
        SlidePastePosition position,
        EditorSlideGroupItem? targetGroup = null)
    {
        if (Project == null
            || string.IsNullOrWhiteSpace(sourceSlideId)
            || string.IsNullOrWhiteSpace(anchorSlideId)
            || string.IsNullOrWhiteSpace(_currentPath))
        {
            return;
        }

        if (!await PersistBeforeSharedSlideMutationAsync().ConfigureAwait(true))
            return;

        EditorSlideGroupItem? sourceGroup = FindSlideGroupContaining(sourceSlideId);
        targetGroup ??= FindSlideGroupContaining(anchorSlideId);
        bool crossGroup = IsCrossGroupNavigatorMove(sourceGroup, targetGroup, sourceSlideId, anchorSlideId);

        PresentationSlide? sectionTemplate = crossGroup
            ? ResolveSectionTemplate(targetGroup, anchorSlideId)
                ?? Project.Slides.FirstOrDefault(slide =>
                    string.Equals(slide.Id, anchorSlideId, StringComparison.OrdinalIgnoreCase))
            : null;

        SlideItemMutationResult result = await _slideActions
            .MoveSlideRelativeAsync(
                _currentPath,
                sourceSlideId,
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

        LoadProject(result.Project, result.PresentationPath);
        SelectSlideById(result.SelectedSlideId);
        StatusMessage = crossGroup ? "Moved slide to group" : "Reordered slides";
    }

    private bool IsCrossGroupNavigatorMove(
        EditorSlideGroupItem? sourceGroup,
        EditorSlideGroupItem? targetGroup,
        string sourceSlideId,
        string anchorSlideId)
    {
        if (targetGroup != null && sourceGroup != null)
            return !ReferenceEquals(sourceGroup, targetGroup);

        if (Project == null)
            return false;

        PresentationSlide? sourceSlide = Project.Slides.FirstOrDefault(slide =>
            string.Equals(slide.Id, sourceSlideId, StringComparison.OrdinalIgnoreCase));
        PresentationSlide? anchorSlide = Project.Slides.FirstOrDefault(slide =>
            string.Equals(slide.Id, anchorSlideId, StringComparison.OrdinalIgnoreCase));

        if (sourceSlide == null || anchorSlide == null)
            return false;

        return !PresentationModelUtilities.SlidesBelongToSameSectionRun(sourceSlide, anchorSlide);
    }

    private EditorSlideGroupItem? FindSlideGroupContaining(string slideId)
    {
        foreach (EditorSlideGroupItem group in SlideGroups)
        {
            foreach (WorkspaceSlideCardItem card in group.Slides)
            {
                if (string.Equals(card.Slide.Id, slideId, StringComparison.OrdinalIgnoreCase))
                    return group;
            }
        }

        return null;
    }

    private PresentationSlide? ResolveSectionTemplate(EditorSlideGroupItem? targetGroup, string anchorSlideId)
    {
        if (targetGroup != null)
        {
            foreach (WorkspaceSlideCardItem card in targetGroup.Slides)
            {
                if (string.Equals(card.Slide.Id, anchorSlideId, StringComparison.OrdinalIgnoreCase))
                    return card.Slide;
            }

            if (targetGroup.Slides.Count > 0)
                return targetGroup.Slides[0].Slide;
        }

        return null;
    }

    private void RefreshSlideGroups()
    {
        if (Slides.Count == 0)
        {
            SlideGroups.Clear();
            return;
        }

        IReadOnlyList<SlideGroupSpec> desiredGroups = BuildSlideGroupSpecs();
        if (TryUpdateSlideGroupsInPlace(desiredGroups))
            return;

        Dictionary<string, bool> expandedByKey = SlideGroups.ToDictionary(
            group => group.Key,
            group => group.IsExpanded,
            StringComparer.Ordinal);

        SlideGroups.Clear();
        foreach (SlideGroupSpec spec in desiredGroups)
        {
            EditorSlideGroupItem group = spec.CreateItem();
            if (expandedByKey.TryGetValue(spec.Key, out bool isExpanded))
                group.IsExpanded = isExpanded;

            foreach (WorkspaceSlideCardItem card in spec.Cards)
                group.Slides.Add(card);

            SlideGroups.Add(group);
        }
    }

    private IReadOnlyList<SlideGroupSpec> BuildSlideGroupSpecs()
    {
        var sectionGroupBySlideId = BuildSectionGroupLookup();
        var specs = new List<SlideGroupSpec>();
        SlideGroupSpec? currentGroup = null;
        string? currentKey = null;

        foreach (WorkspaceSlideCardItem card in Slides)
        {
            string key = BuildSectionRunKey(card.Slide, sectionGroupBySlideId);
            if (currentGroup == null || !string.Equals(key, currentKey, StringComparison.Ordinal))
            {
                string label = BuildSlideSectionLabel(card.Slide, sectionGroupBySlideId);
                bool hasSlideGroup = PresentationModelUtilities.SlideHasGroup(card.Slide);
                SolidColorBrush background;
                SolidColorBrush foreground;
                if (hasSlideGroup)
                {
                    string hex = SlideGroupThumbnailColors.GetHexColorForSlide(card.Slide);
                    (background, foreground) = SectionGroupChipDisplay.CreateBrushesFromHex(hex);
                }
                else
                {
                    background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                    foreground = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                }

                currentGroup = new SlideGroupSpec(key, label, hasSlideGroup, background, foreground);
                specs.Add(currentGroup);
                currentKey = key;
            }

            currentGroup.Cards.Add(card);
        }

        return specs;
    }

    private bool TryUpdateSlideGroupsInPlace(IReadOnlyList<SlideGroupSpec> desiredGroups)
    {
        if (desiredGroups.Count != SlideGroups.Count)
            return false;

        for (int index = 0; index < desiredGroups.Count; index++)
        {
            if (!string.Equals(desiredGroups[index].Key, SlideGroups[index].Key, StringComparison.Ordinal))
                return false;
        }

        for (int index = 0; index < desiredGroups.Count; index++)
        {
            EditorSlideGroupItem group = SlideGroups[index];
            group.Slides.Clear();
            foreach (WorkspaceSlideCardItem card in desiredGroups[index].Cards)
                group.Slides.Add(card);
        }

        return true;
    }

    private sealed class SlideGroupSpec(
        string key,
        string label,
        bool hasSlideGroup,
        SolidColorBrush headerBackgroundBrush,
        SolidColorBrush headerForegroundBrush)
    {
        public string Key { get; } = key;

        public string Label { get; } = label;

        public bool HasSlideGroup { get; } = hasSlideGroup;

        public SolidColorBrush HeaderBackgroundBrush { get; } = headerBackgroundBrush;

        public SolidColorBrush HeaderForegroundBrush { get; } = headerForegroundBrush;

        public List<WorkspaceSlideCardItem> Cards { get; } = new();

        public EditorSlideGroupItem CreateItem() =>
            new(Key, Label, HasSlideGroup, HeaderBackgroundBrush, HeaderForegroundBrush);
    }

    private Dictionary<string, SectionGroup> BuildSectionGroupLookup()
    {
        var sections = Project?.Arrangement?.Sections;
        if (sections == null || sections.Count == 0)
            return new Dictionary<string, SectionGroup>(StringComparer.OrdinalIgnoreCase);

        var lookup = new Dictionary<string, SectionGroup>(StringComparer.OrdinalIgnoreCase);
        foreach (SectionGroup section in sections)
        {
            foreach (string slideId in section.SlideIds)
            {
                if (!string.IsNullOrWhiteSpace(slideId))
                    lookup[slideId] = section;
            }
        }

        return lookup;
    }

    private static string BuildSectionRunKey(PresentationSlide slide, IReadOnlyDictionary<string, SectionGroup> lookup)
    {
        if (!PresentationModelUtilities.SlideHasGroup(slide))
            return "ungrouped";

        if (!string.IsNullOrWhiteSpace(slide.SectionLabel))
            return $"label:{slide.SectionLabel.Trim().ToUpperInvariant()}";

        if (!string.IsNullOrWhiteSpace(slide.Section))
            return $"section:{slide.Section.Trim().ToUpperInvariant()}|idx:{slide.SectionIndex ?? -1}";

        return $"slide:{slide.Id}";
    }

    private static string BuildSlideSectionLabel(PresentationSlide slide, IReadOnlyDictionary<string, SectionGroup> lookup)
    {
        if (!PresentationModelUtilities.SlideHasGroup(slide))
            return string.Empty;

        if (lookup.TryGetValue(slide.Id, out SectionGroup? group) && !string.IsNullOrWhiteSpace(group.Label))
            return group.Label.Trim();

        if (!string.IsNullOrWhiteSpace(slide.SectionLabel))
            return slide.SectionLabel.Trim();

        if (!string.IsNullOrWhiteSpace(slide.Section))
            return PresentationModelUtilities.FormatSectionLabel(slide.Section, slide.SectionIndex);

        return string.Empty;
    }
}
