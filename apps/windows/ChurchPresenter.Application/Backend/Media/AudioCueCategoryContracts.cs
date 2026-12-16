namespace ChurchPresenter.Backend.Media;

/// <summary>
/// Audio cue category (MED-044). Gap: C512 (not yet a field on <see cref="AudioCue"/>).
/// The category never changes the audio layer identity.
/// </summary>
public enum AudioCueCategory
{
    Track,
    Effect,
    Voiceover,
}

/// <summary>Defaults that a category gives a NEW audio cue (MED-044).</summary>
public static class AudioCueCategoryDefaults
{
    /// <summary>
    /// Ensures: Effect -> Stop playback and retrigger true; Track -> Loop or PlayNext; Voiceover -> Stop.
    /// Ensures: returns override values only; does not touch stored cues (same rule as I97).
    /// </summary>
    public static MediaCueOverride For(AudioCueCategory category) =>
        throw new NotImplementedException("Skeleton stub: audio cue category defaults (MED-044).");
}
