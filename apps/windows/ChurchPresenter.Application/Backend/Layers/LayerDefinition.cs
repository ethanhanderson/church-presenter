using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Backend.Layers;

/// <summary>Kinds of content a layer can hold.</summary>
[Flags]
public enum LayerContentKinds
{
    /// <summary>No content.</summary>
    None = 0,

    /// <summary>Slide content.</summary>
    Slide = 1,

    /// <summary>Video or audio-visual media.</summary>
    Media = 2,

    /// <summary>Still image.</summary>
    Image = 4,

    /// <summary>Live camera or input.</summary>
    LiveVideo = 8,

    /// <summary>Prop.</summary>
    Prop = 16,

    /// <summary>Message.</summary>
    Message = 32,

    /// <summary>Mask.</summary>
    Mask = 64,

    /// <summary>Audio.</summary>
    Audio = 128,
}

/// <summary>How many items a layer holds at one time.</summary>
public enum LayerOccupancy
{
    /// <summary>A take replaces the one item on the layer.</summary>
    Single,

    /// <summary>Keyed items co-exist on the layer (see <see cref="LayerItemKey"/>).</summary>
    Multi,
}

/// <summary>How a layer composites over the layers below it.</summary>
public enum LayerBlendMode
{
    /// <summary>Normal alpha over.</summary>
    Normal,

    /// <summary>Additive.</summary>
    Add,

    /// <summary>Multiply.</summary>
    Multiply,

    /// <summary>Screen.</summary>
    Screen,
}

/// <summary>
/// One layer in the output stack. Immutable data. Validity is checked by
/// <see cref="LayerStackDefinition.TryCreate"/>, not by this record. See I152.
/// </summary>
public sealed record LayerDefinition
{
    /// <summary>Stable identity.</summary>
    public LayerId Id { get; init; }

    /// <summary>Operator-facing name. Requires: not empty for a valid stack.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Role of a built-in layer, or null for a custom layer.</summary>
    public OutputLayerKind? BuiltInKind { get; init; }

    /// <summary>Whether this is a built-in layer. Built-in layers are never deleted.</summary>
    public bool IsBuiltIn => BuiltInKind is not null;

    /// <summary>Whether the layer draws pixels. Only the Audio lane is non-visual.</summary>
    public bool IsVisual => BuiltInKind != OutputLayerKind.Audio;

    /// <summary>Content kinds the layer accepts. Fixed for built-in layers. See I152, I153.</summary>
    public LayerContentKinds Accepts { get; init; }

    /// <summary>Single or Multi occupancy. Fixed for built-in layers. See I152.</summary>
    public LayerOccupancy Occupancy { get; init; }

    /// <summary>Whether the layer is active. A disabled layer shows and accepts nothing. See I154, I155.</summary>
    public bool IsEnabled { get; init; } = true;

    /// <summary>Whether a new Look shows this layer. Audio is never part of a Look (I101).</summary>
    public bool VisibleByDefaultInLooks { get; init; } = true;

    /// <summary>Layer opacity from 0.0 to 1.0.</summary>
    public double Opacity { get; init; } = 1.0;

    /// <summary>Blend mode over lower layers.</summary>
    public LayerBlendMode BlendMode { get; init; }

    /// <summary>
    /// A TransitionCatalog id. Null means the global fallback.
    /// Precedence: cue, then presentation, then layer default, then global.
    /// </summary>
    public string? DefaultTransitionId { get; init; }

    /// <summary>
    /// For a layer that accepts Slide: the layer that receives the slide's background media.
    /// Null means the slide layer draws its own background media.
    /// A layer that does not accept Slide must have null here (I152).
    /// </summary>
    public LayerId? SlideMediaLayerId { get; init; }
}
