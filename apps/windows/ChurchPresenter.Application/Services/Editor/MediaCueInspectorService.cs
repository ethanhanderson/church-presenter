using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Services.Editor;

/// <summary>Read/update cue-level overrides for media attached to slides or bins.</summary>
public interface IMediaCueInspectorService
{
    SlideMediaCue? GetCue(PresentationSlide slide, string cueId);

    void UpdateCue(PresentationSlide slide, SlideMediaCue updatedCue);
}

/// <inheritdoc />
public sealed class MediaCueInspectorService : IMediaCueInspectorService
{
    /// <inheritdoc />
    public SlideMediaCue? GetCue(PresentationSlide slide, string cueId) =>
        slide.MediaCues.FirstOrDefault(cue => string.Equals(cue.Id, cueId, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    public void UpdateCue(PresentationSlide slide, SlideMediaCue updatedCue)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(updatedCue);

        int index = slide.MediaCues.FindIndex(cue => string.Equals(cue.Id, updatedCue.Id, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            slide.MediaCues.Add(updatedCue);
        else
            slide.MediaCues[index] = updatedCue;
    }
}
