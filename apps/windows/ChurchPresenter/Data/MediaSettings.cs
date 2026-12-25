using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>How a new image starts in the bin.</summary>
public sealed record ImageDefaults(bool Foreground = false, string Scale = "Fill");
/// <summary>How a new video starts in the bin.</summary>
public sealed record VideoDefaults(bool Foreground = false, string Scale = "Fill", EndAction AtEnd = EndAction.Hold);

/// <summary>
/// The choices of Settings › Media. The defaults are for new files only: an item that is in the bins keeps its own choices.
/// </summary>
/// <param name="ForegroundStopsAudio">A video in the foreground fades the audio bin out. Else both play at the same time.</param>
public sealed record MediaSettings(ImageDefaults Images, VideoDefaults Videos, bool ForegroundStopsAudio = false)
{
    public static MediaSettings Default { get; } = new(new(), new());
    public static MediaSettings Current { get; set { if (field == value) return; field = value; Changed?.Invoke(); } } = Default;
    public static event Action? Changed;

    internal void Apply(StoredCue cue, MediaType type)
    {
        if (type == MediaType.Image) (cue.Foreground, cue.Scale) = (Images.Foreground, Images.Scale);
        if (type == MediaType.Video) (cue.Foreground, cue.Scale, cue.AtEnd) = (Videos.Foreground, Videos.Scale, Videos.AtEnd);
        // "Clouds loop.mp4" is a loop. The operator can change it in the item's menu.
        if (type != MediaType.Image && cue.Name.Contains("loop", StringComparison.OrdinalIgnoreCase)) cue.AtEnd = EndAction.Loop;
    }
}
