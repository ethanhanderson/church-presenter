namespace ChurchPresenter.Backend.Media;

/// <summary>Result of validating one cue against its asset. <see cref="Normalized"/> is the clamped profile to store.</summary>
public sealed record MediaCueValidationResult(
    bool IsValid,
    MediaCueProfile Normalized,
    IReadOnlyList<string> Errors);

/// <summary>
/// Cue field rules shared by the Media Cue Inspector, bin defaults, and take (MED-014, MED-032, MED-048).
/// </summary>
public static class MediaCueValidation
{
    /// <summary>Upper bound of an audio-layer transition (MED-032).</summary>
    public static readonly TimeSpan MaxAudioTransition = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Requires: <paramref name="asset"/> owns the cue.
    /// Ensures: Out &lt; In is invalid; In &gt; duration becomes 0; Out null means asset duration; Out &gt; duration clamps to duration (MED-014).
    /// Ensures: PlaybackRate &lt;= 0 is invalid (MED-014).
    /// Ensures: image assets ignore In, Out, Rate, and markers; they are cleared in <see cref="MediaCueValidationResult.Normalized"/>.
    /// Ensures: crop insets clamp to 0..1 and Left+Right, Top+Bottom stay below 1 (MED-048).
    /// Ensures: an audio transition outside 0..<see cref="MaxAudioTransition"/> is clamped (MED-032).
    /// Ensures: does not change <paramref name="profile"/> or <paramref name="asset"/>. See I95.
    /// </summary>
    public static MediaCueValidationResult Validate(MediaCueProfile profile, MediaAsset asset, TimeSpan? assetDuration) =>
        throw new NotImplementedException("Skeleton stub: media cue validation (MED-014, MED-032, MED-048).");
}
