#nullable enable
namespace ChurchPresenter.Controls.Rendering.Engine;
/// <summary>How an in-slide live binding is realized in the Slide slot compositor.</summary>
public enum InSlideLiveSurfaceKind
{
    /// <summary>Looping or one-shot in-slide video via <see cref="Windows.Media.Playback.MediaPlayer"/>.</summary>
    Video,
    /// <summary>Local camera / capture device via <see cref="LiveInputSurfaceRenderer"/>.</summary>
    LiveInput,
    /// <summary>Operator-chosen web URI via constrained WebView2 (SEC-RND-001).</summary>
    Web,
    /// <summary>Background blur or invert sampling composed content below this object.</summary>
    BackgroundEffect,
    /// <summary>Reuses another live node's frame-server brush (object-ref fan-out).</summary>
    SharedBrush,
}

/// <summary>Where a background-effect fill samples composed content (REQ-OBJ-012).</summary>
public enum BackgroundEffectSampleSource
{
    /// <summary>Content already composed below the Slide layer.</summary>
    BelowSlide,

    /// <summary>Sibling objects behind this node inside the Slide slot.</summary>
    BehindObject,
}
