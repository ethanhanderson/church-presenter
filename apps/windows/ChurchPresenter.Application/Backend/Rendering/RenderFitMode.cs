namespace ChurchPresenter.Backend.Rendering;

/// <summary>How scene content is fitted into a render target.</summary>
public enum RenderFitMode
{
    /// <summary>Uniform scale with letterboxing when aspect ratios differ.</summary>
    Uniform,

    /// <summary>Fill the entire target, cropping if needed.</summary>
    Fill,

    /// <summary>Uniform scale to fill the target, cropping overflow.</summary>
    UniformToFill,
}
