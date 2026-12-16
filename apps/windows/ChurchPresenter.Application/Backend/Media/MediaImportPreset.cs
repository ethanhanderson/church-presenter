namespace ChurchPresenter.Backend.Media;

/// <summary>Image hold policy for new image cues (MED-043, I §9 random duration).</summary>
public enum ImageDurationKind
{
    None,
    Fixed,
    Random,
}

/// <summary>Image hold policy. Random samples a value between min and max at each take, not at import.</summary>
public sealed record ImageDurationPolicy(ImageDurationKind Kind, TimeSpan? Fixed, TimeSpan? RandomMin, TimeSpan? RandomMax);

/// <summary>
/// Defaults for cues created by a media file import (MED-018, MED-043). Settings own the stored copy (request C516).
/// </summary>
public sealed record MediaImportPreset(
    MediaCueRole DefaultRole,
    MediaScalingMode BackgroundScaling,
    MediaScalingMode ForegroundScaling,
    ImageDurationPolicy ImageDuration,
    MediaPlaybackMode VideoEnd,
    MediaPlaybackMode AudioEnd)
{
    /// <summary>Spec default: background Stretch, foreground Scale to Fit (MED-018). Gap: C515 (current import defaults differ).</summary>
    public static MediaImportPreset Default { get; } = new(
        MediaCueRole.Background,
        MediaScalingMode.StretchToFill,
        MediaScalingMode.ScaleToFit,
        new ImageDurationPolicy(ImageDurationKind.None, null, null, null),
        MediaPlaybackMode.Loop,
        MediaPlaybackMode.Stop);

    /// <summary>
    /// Ensures: returns the profile for a NEW cue of <paramref name="kind"/>; scaling follows the role.
    /// Ensures: never rewrites stored cues; a preset change affects only later imports (MED-043, AC-013, I97).
    /// Ensures: role is set from the preset, never from the file extension (MED-006).
    /// </summary>
    public MediaCueProfile CreateProfile(MediaAssetKind kind) =>
        throw new NotImplementedException("Skeleton stub: media import preset (MED-043).");
}
