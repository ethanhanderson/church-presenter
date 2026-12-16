namespace ChurchPresenter.Models.Media;

/// <summary>What the operator picks for "When it ends". It maps onto <see cref="MediaCueDefaults.Loop"/>, <see cref="MediaCueDefaults.PlayNext"/>, and <see cref="MediaCueDefaults.EndBehavior"/>.</summary>
public enum MediaEndChoice
{
    /// <summary>Keep the last frame.</summary>
    HoldLastFrame,

    /// <summary>Clear the layer after the last frame.</summary>
    Clear,

    /// <summary>Fade the layer to clear after the last frame.</summary>
    FadeToClear,

    /// <summary>Play the same media again.</summary>
    Loop,

    /// <summary>Play the next item.</summary>
    PlayNext,
}

/// <summary>Labels and mapping for the "When it ends" and "Play as" choices of a library media item (C737).</summary>
public static class MediaEndChoices
{
    /// <summary>The choices in menu order, with plain labels.</summary>
    public static IReadOnlyList<(MediaEndChoice Choice, string Label)> All { get; } =
    [
        (MediaEndChoice.HoldLastFrame, "Hold last frame"),
        (MediaEndChoice.Clear, "Clear"),
        (MediaEndChoice.FadeToClear, "Fade to clear"),
        (MediaEndChoice.Loop, "Loop"),
        (MediaEndChoice.PlayNext, "Play next"),
    ];

    /// <summary>
    /// Gets the choice that the defaults express.
    /// Ensures: Loop wins, then PlayNext, then the end behavior (the same order as <c>MediaEndPolicy.Decide</c>).
    /// </summary>
    public static MediaEndChoice Of(MediaCueDefaults defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        if (defaults.Loop)
            return MediaEndChoice.Loop;

        if (defaults.PlayNext)
            return MediaEndChoice.PlayNext;

        return defaults.ResolveEndBehavior() switch
        {
            Backend.Media.MediaEndBehavior.ClearAfterLastFrame => MediaEndChoice.Clear,
            Backend.Media.MediaEndBehavior.FadeToClear => MediaEndChoice.FadeToClear,
            _ => MediaEndChoice.HoldLastFrame,
        };
    }

    /// <summary>
    /// Writes the choice into the defaults.
    /// Ensures: Loop sets Loop and clears PlayNext; every other choice clears Loop; PlayNext keeps the end behavior as its fallback.
    /// </summary>
    public static void Apply(MediaCueDefaults defaults, MediaEndChoice choice)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        defaults.Loop = choice == MediaEndChoice.Loop;
        defaults.PlayNext = choice == MediaEndChoice.PlayNext;
        switch (choice)
        {
            case MediaEndChoice.Clear:
                defaults.EndBehavior = "clearAfterLastFrame";
                break;
            case MediaEndChoice.FadeToClear:
                defaults.EndBehavior = "fadeToClear";
                break;
            case MediaEndChoice.HoldLastFrame:
                defaults.EndBehavior = null;
                break;
        }
    }
}
