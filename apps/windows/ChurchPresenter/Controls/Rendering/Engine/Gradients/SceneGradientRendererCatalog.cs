#nullable enable

using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Controls.Rendering.Engine.Gradients;

/// <summary>
/// Resolves the host renderer for a compiled gradient kind (REQ-OBJ-013).
/// </summary>
internal static class SceneGradientRendererCatalog
{
    private static readonly ISceneGradientRenderer Linear = new LinearSceneGradientRenderer();
    private static readonly ISceneGradientRenderer Radial = new RadialSceneGradientRenderer();
    private static readonly ISceneGradientRenderer Angular = new AngularSceneGradientRenderer();
    private static readonly ISceneGradientRenderer Diamond = new DiamondSceneGradientRenderer();

    public static ISceneGradientRenderer Resolve(ObjectFillKind kind) => kind switch
    {
        ObjectFillKind.RadialGradient => Radial,
        ObjectFillKind.AngleGradient => Angular,
        ObjectFillKind.DiamondGradient => Diamond,
        _ => Linear,
    };
}
