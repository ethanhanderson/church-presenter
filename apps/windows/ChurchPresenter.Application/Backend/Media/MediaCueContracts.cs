namespace ChurchPresenter.Backend.Media;

/// <summary>
/// Minimal transition contract reserved for media inspector overrides and future playback policies.
/// </summary>
public sealed record MediaTransition
{
    public string? TransitionId { get; init; }

    public TimeSpan? Duration { get; init; }
}

/// <summary>
/// Asset-level cue defaults that seed new media or audio cue placements.
/// Role is explicit, never inferred from the file extension (MED-006). Delay postpones start; rate is a speed multiplier;
/// Duration caps or extends an image hold; video is not time-stretched (MED-015). Field rules: <see cref="MediaCueValidation"/>.
/// Gap: C506 (missing fields), C515 (record default scaling differs from the import preset).
/// </summary>
public sealed record MediaCueProfile
{
    public MediaCueRole Role { get; init; } = MediaCueRole.Background;

    public MediaScalingMode Scaling { get; init; } = MediaScalingMode.ScaleToFill;

    public MediaPlaybackMode PlaybackMode { get; init; } = MediaPlaybackMode.Stop;

    public bool AutoPlay { get; init; } = true;

    /// <summary>
    /// Optional explicit retrigger policy. When unset, ProPresenter-style role/playback rules apply.
    /// </summary>
    public bool? Retrigger { get; init; }

    public TimeSpan? Duration { get; init; }

    public TimeSpan? InPoint { get; init; }

    public TimeSpan? OutPoint { get; init; }

    public TimeSpan? Delay { get; init; }

    public double PlaybackRate { get; init; } = 1d;

    public MediaCropRegion? Crop { get; init; }

    public MediaTransition? Transition { get; init; }

    public MediaEffectSettings Effects { get; init; } = new();

    public bool Muted { get; init; }

    public double Volume { get; init; } = 1d;

    public AudioRoutingMetadata AudioRouting { get; init; } = new();

    /// <summary>
    /// Ensures: <see cref="Retrigger"/> wins when set; else Foreground -> true; Background + Loop -> false; Background + Stop or PlayNext -> true
    /// (MED-007, MED-008). An explicit restart and Clear Media ignore this result (MED-009). See I96.
    /// </summary>
    public bool ResolveRetriggerBehavior()
    {
        if (Retrigger.HasValue)
            return Retrigger.Value;

        return Role switch
        {
            MediaCueRole.Foreground => true,
            MediaCueRole.Background when PlaybackMode == MediaPlaybackMode.Loop => false,
            _ => true,
        };
    }

    /// <summary>
    /// Ensures: each non-null override field replaces the profile field; null fields inherit the asset default (MED-001).
    /// Ensures: returns a new profile; this profile (the asset default) is not changed. See I95.
    /// </summary>
    public MediaCueProfile Apply(MediaCueOverride? overrides)
    {
        if (overrides is null)
            return this;

        return this with
        {
            Role = overrides.Role ?? Role,
            Scaling = overrides.Scaling ?? Scaling,
            PlaybackMode = overrides.PlaybackMode ?? PlaybackMode,
            AutoPlay = overrides.AutoPlay ?? AutoPlay,
            Retrigger = overrides.Retrigger ?? Retrigger,
            Duration = overrides.Duration ?? Duration,
            InPoint = overrides.InPoint ?? InPoint,
            OutPoint = overrides.OutPoint ?? OutPoint,
            Delay = overrides.Delay ?? Delay,
            PlaybackRate = overrides.PlaybackRate ?? PlaybackRate,
            Crop = overrides.Crop ?? Crop,
            Transition = overrides.Transition ?? Transition,
            Effects = overrides.Effects ?? Effects,
            Muted = overrides.Muted ?? Muted,
            Volume = overrides.Volume ?? Volume,
            AudioRouting = overrides.AudioRouting ?? AudioRouting,
        };
    }
}

/// <summary>
/// Cue-local overrides kept separate from the owning asset defaults.
/// </summary>
public sealed record MediaCueOverride
{
    public MediaCueRole? Role { get; init; }

    public MediaScalingMode? Scaling { get; init; }

    public MediaPlaybackMode? PlaybackMode { get; init; }

    public bool? AutoPlay { get; init; }

    public bool? Retrigger { get; init; }

    public TimeSpan? Duration { get; init; }

    public TimeSpan? InPoint { get; init; }

    public TimeSpan? OutPoint { get; init; }

    public TimeSpan? Delay { get; init; }

    public double? PlaybackRate { get; init; }

    public MediaCropRegion? Crop { get; init; }

    public MediaTransition? Transition { get; init; }

    public MediaEffectSettings? Effects { get; init; }

    public bool? Muted { get; init; }

    public double? Volume { get; init; }

    public AudioRoutingMetadata? AudioRouting { get; init; }
}

/// <summary>
/// Placement of an asset into a slide, theme, macro, playlist, or automation surface.
/// </summary>
public sealed record MediaCue
{
    public string CueId { get; init; } = string.Empty;

    public string AssetId { get; init; } = string.Empty;

    public string? DisplayName { get; init; }

    public string? OwnerReferenceId { get; init; }

    public MediaCueOverride Overrides { get; init; } = new();

    /// <summary>
    /// Requires: <paramref name="asset"/>.AssetId equals <see cref="AssetId"/> (case-insensitive); else throws before any change.
    /// Ensures: the one resolved settings object that inspector preview, bin thumbnail, and output all read (MED-016, I95).
    /// Ensures: <see cref="ResolvedMediaCue.RetriggersOnTake"/> = <see cref="MediaCueProfile.ResolveRetriggerBehavior"/> of the effective profile.
    /// </summary>
    public ResolvedMediaCue Resolve(MediaAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if (!string.Equals(AssetId, asset.AssetId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Cue '{CueId}' targets asset '{AssetId}' but received '{asset.AssetId}'.");

        MediaCueProfile effectiveCue = asset.DefaultCue.Apply(Overrides);
        return new ResolvedMediaCue
        {
            CueId = CueId,
            AssetId = asset.AssetId,
            DisplayName = string.IsNullOrWhiteSpace(DisplayName) ? asset.DisplayName : DisplayName,
            AssetKind = asset.Kind,
            OwnerReferenceId = OwnerReferenceId,
            ResolvedPath = asset.ResolvedPath,
            Availability = asset.Availability,
            EffectiveCue = effectiveCue,
            RetriggersOnTake = effectiveCue.ResolveRetriggerBehavior(),
        };
    }
}

/// <summary>
/// Fully resolved cue used by future playback, command, and UI-facade layers.
/// </summary>
public sealed record ResolvedMediaCue
{
    public string CueId { get; init; } = string.Empty;

    public string AssetId { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public MediaAssetKind AssetKind { get; init; }

    public string? OwnerReferenceId { get; init; }

    public string? ResolvedPath { get; init; }

    public MediaAvailability Availability { get; init; } = MediaAvailability.Available();

    public MediaCueProfile EffectiveCue { get; init; } = new();

    /// <summary>Take-time retrigger decision (I96). Gap: C510 (the runtime does not read it yet).</summary>
    public bool RetriggersOnTake { get; init; }

    public bool IsPlayable =>
        Availability.IsPlayable
        && (AssetKind == MediaAssetKind.LiveVideoInput || !string.IsNullOrWhiteSpace(ResolvedPath));
}

/// <summary>
/// Audio-specific cue placement with the same override model as media cues.
/// The audio lane is independent of slide selection and Looks; Clear Slide never stops it (MED-023).
/// Gap: C512 (no <see cref="AudioCueCategory"/> field).
/// </summary>
public sealed record AudioCue
{
    public string CueId { get; init; } = string.Empty;

    public string AssetId { get; init; } = string.Empty;

    public string? DisplayName { get; init; }

    public string? OwnerReferenceId { get; init; }

    public MediaCueOverride Overrides { get; init; } = new()
    {
        Role = MediaCueRole.Foreground,
        Scaling = MediaScalingMode.ScaleToFit,
    };

    public ResolvedAudioCue Resolve(MediaAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if (!string.Equals(AssetId, asset.AssetId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Audio cue '{CueId}' targets asset '{AssetId}' but received '{asset.AssetId}'.");

        if (asset.Kind != MediaAssetKind.Audio)
            throw new InvalidOperationException($"Audio cue '{CueId}' requires an audio asset but received '{asset.Kind}'.");

        MediaCueProfile effectiveCue = asset.DefaultCue.Apply(Overrides);
        return new ResolvedAudioCue
        {
            CueId = CueId,
            AssetId = asset.AssetId,
            DisplayName = string.IsNullOrWhiteSpace(DisplayName) ? asset.DisplayName : DisplayName,
            OwnerReferenceId = OwnerReferenceId,
            ResolvedPath = asset.ResolvedPath,
            Availability = asset.Availability,
            EffectiveCue = effectiveCue,
            RetriggersOnTake = effectiveCue.ResolveRetriggerBehavior(),
        };
    }
}

/// <summary>
/// Fully resolved audio cue used by playback coordination and diagnostics.
/// </summary>
public sealed record ResolvedAudioCue
{
    public string CueId { get; init; } = string.Empty;

    public string AssetId { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public string? OwnerReferenceId { get; init; }

    public string? ResolvedPath { get; init; }

    public MediaAvailability Availability { get; init; } = MediaAvailability.Available();

    public MediaCueProfile EffectiveCue { get; init; } = new();

    public bool RetriggersOnTake { get; init; }

    public bool IsPlayable => Availability.IsPlayable && !string.IsNullOrWhiteSpace(ResolvedPath);
}