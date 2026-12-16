namespace ChurchPresenter.Backend.Media;

/// <summary>What a Stop-mode media layer does after the last frame.</summary>
public enum MediaEndBehavior
{
    /// <summary>Keep the last frame on screen.</summary>
    HoldLastFrame,

    /// <summary>Clear the layer after the last frame.</summary>
    ClearAfterLastFrame,

    /// <summary>Fade the layer to clear after the last frame.</summary>
    FadeToClear,
}

/// <summary>The action the runtime takes when media ends.</summary>
public enum MediaEndAction
{
    /// <summary>Hold the last frame.</summary>
    Hold,

    /// <summary>Clear the layer.</summary>
    Clear,

    /// <summary>Fade the layer to clear.</summary>
    FadeToClear,

    /// <summary>Play the same media again.</summary>
    Restart,

    /// <summary>Play the next item.</summary>
    Next,
}

/// <summary>Chooses the action at the end of media.</summary>
public static class MediaEndPolicy
{
    /// <summary>
    /// Decides the end action.
    /// Ensures: Loop gives Restart. PlayNext with <paramref name="hasNext"/> true gives Next; with false it falls back
    /// to the Stop mapping. Stop maps HoldLastFrame to Hold, ClearAfterLastFrame to Clear, and FadeToClear to
    /// FadeToClear.
    /// </summary>
    public static MediaEndAction Decide(MediaPlaybackMode mode, MediaEndBehavior behavior, bool hasNext)
    {
        if (mode == MediaPlaybackMode.Loop)
            return MediaEndAction.Restart;

        if (mode == MediaPlaybackMode.PlayNext && hasNext)
            return MediaEndAction.Next;

        return behavior switch
        {
            MediaEndBehavior.HoldLastFrame => MediaEndAction.Hold,
            MediaEndBehavior.ClearAfterLastFrame => MediaEndAction.Clear,
            MediaEndBehavior.FadeToClear => MediaEndAction.FadeToClear,
            _ => throw new ArgumentOutOfRangeException(nameof(behavior), behavior, "Unknown end behavior."),
        };
    }
}
