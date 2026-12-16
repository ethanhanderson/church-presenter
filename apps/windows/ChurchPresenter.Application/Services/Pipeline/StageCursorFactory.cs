using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Documents;

namespace ChurchPresenter.Services.Pipeline;

/// <summary>
/// Builds the <see cref="StageCursor"/> of a slide take from the prepared cue and its presentation (I10).
/// </summary>
internal static class StageCursorFactory
{
    /// <summary>
    /// Builds the cursor of a take.
    /// Requires: <paramref name="cue"/> is not null.
    /// Ensures: the arrangement is the active arrangement of the cue presentation (repeats included, disabled slides kept and flagged);
    /// the index is the instance whose key is <c>cue.InstanceKey</c>, else the first instance of <c>cue.SlideId</c>.
    /// Ensures: returns null when the cue has no presentation project, no slide id, or the slide is not in the arrangement. Never throws for those.
    /// Ensures: reads only the cue, so the result is frozen at take time (I10).
    /// </summary>
    public static StageCursor? Create(PreparedSlideCue cue, bool isStageOnly)
    {
        ArgumentNullException.ThrowIfNull(cue);

        PresentationProject? project = ((PresentationDocument?)cue.Presentation)?.Project;
        if (project is null || string.IsNullOrWhiteSpace(cue.SlideId))
            return null;

        IReadOnlyList<PlaybackInstance> instances = ResolveInstances(project);
        int index = IndexOf(instances, cue);
        if (index < 0)
            return null;

        Dictionary<string, SectionGroup> groups = (project.Arrangement?.Sections ?? [])
            .Where(static group => !string.IsNullOrEmpty(group.Id))
            .GroupBy(static group => group.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static group => group.Key, static group => group.First(), StringComparer.OrdinalIgnoreCase);
        StageSlideEntry[] entries = instances.Select(instance => ToEntry(instance, groups)).ToArray();

        string path = string.IsNullOrWhiteSpace(cue.PresentationPath) ? cue.Presentation.SourcePath : cue.PresentationPath;
        return new StageCursor(path, cue.SlideId, instances[index].InstanceKey, index, isStageOnly, entries);
    }

    private static IReadOnlyList<PlaybackInstance> ResolveInstances(PresentationProject project)
    {
        PlaybackSequence sequence = PresentationModelUtilities.BuildPlaybackSequence(project);
        if (sequence.Count > 0)
            return sequence.Instances;

        return project.Slides
            .Select(static slide => new PlaybackInstance
            {
                InstanceKey = slide.Id,
                SectionGroupId = slide.Section ?? string.Empty,
                SlideId = slide.Id,
                Slide = slide,
            })
            .ToArray();
    }

    private static int IndexOf(IReadOnlyList<PlaybackInstance> instances, PreparedSlideCue cue)
    {
        if (!string.IsNullOrWhiteSpace(cue.InstanceKey))
        {
            for (int i = 0; i < instances.Count; i++)
            {
                if (string.Equals(instances[i].InstanceKey, cue.InstanceKey, StringComparison.Ordinal))
                    return i;
            }
        }

        for (int i = 0; i < instances.Count; i++)
        {
            if (string.Equals(instances[i].SlideId, cue.SlideId, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    private static StageSlideEntry ToEntry(PlaybackInstance instance, Dictionary<string, SectionGroup> groups)
    {
        PresentationSlide slide = instance.Slide;
        string text = string.Join(
            Environment.NewLine,
            slide.TextBlocks.Select(static block => block.Text).Where(static line => !string.IsNullOrWhiteSpace(line)));
        string? groupName = groups.TryGetValue(instance.SectionGroupId, out SectionGroup? group) && !string.IsNullOrWhiteSpace(group.Label)
            ? group.Label
            : slide.SectionLabel ?? slide.Section;

        return new StageSlideEntry(
            slide.Id,
            text,
            string.IsNullOrWhiteSpace(slide.Notes) ? null : slide.Notes,
            string.IsNullOrWhiteSpace(groupName) ? null : groupName,
            GroupColor: null,
            IsEnabled: !slide.Disabled);
    }
}
