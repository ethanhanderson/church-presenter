#nullable enable
using ChurchPresenter.Backend.Rendering;
using Microsoft.UI.Composition;
using Windows.Media.Playback;
namespace ChurchPresenter.Controls.Rendering.Engine;
/// <summary>
/// One live surface composited inside the Slide output slot, distinct from the Media output layer
/// player (REQ-OBJ-043). Supports video, live input, web, background effects, and shared brushes.
/// </summary>
public sealed record InSlideLiveSurfaceBinding
{
    /// <summary>Stable node or background key within the slide scene.</summary>
    public required string NodeKey { get; init; }
    /// <summary>Scene z-order for compositing.</summary>
    public required int ZOrder { get; init; }
    /// <summary>Node bounds and transforms in scene coordinates.</summary>
    public required SceneNodeTransform Transform { get; init; }
    /// <summary>How this binding is realized in the Slide slot.</summary>
    public InSlideLiveSurfaceKind Kind { get; init; } = InSlideLiveSurfaceKind.Video;
    /// <summary>Media player owned by the Slide slot (video fills and in-slide media nodes).</summary>
    public MediaPlayer? Player { get; init; }
    /// <summary>Pre-built composition brush (live input, web, shared object-ref fan-out).</summary>
    public CompositionSurfaceBrush? Brush { get; init; }
    /// <summary>Fit/crop/stretch policy.</summary>
    public string? Fit { get; init; }
    /// <summary>True when this binding paints the slide background behind all objects.</summary>
    public bool IsBackground { get; init; }
    /// <summary>When set, reuses the brush from another live node instead of opening a second player.</summary>
    public string? SharedBrushNodeKey { get; init; }
    /// <summary>Live-input source id (live-input nodes and fills).</summary>
    public string? LiveInputSourceId { get; init; }
    /// <summary>Web URI (web nodes and fills).</summary>
    public string? WebUrl { get; init; }
    /// <summary>Background effect sample source (REQ-OBJ-012).</summary>
    public BackgroundEffectSampleSource BackgroundSampleSource { get; init; } =
        BackgroundEffectSampleSource.BelowSlide;
    /// <summary>When true, invert sampled content instead of blurring.</summary>
    public bool BackgroundInvert { get; init; }
    /// <summary>Gaussian blur radius for background blur fills.</summary>
    public double BackgroundBlurRadius { get; init; } = 24;
}
