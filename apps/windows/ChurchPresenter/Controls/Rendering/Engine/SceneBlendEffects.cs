#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;

using System.Numerics;

using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Maps <see cref="BlendModeKind"/> to Win2D <see cref="BlendEffect"/> (REQ-OBJ-016).
/// </summary>
internal static class SceneBlendEffects
{
    public static void DrawWithBlend(
        CanvasDrawingSession session,
        Rect bounds,
        BlendModeKind blend,
        Action<CanvasDrawingSession> drawContent)
    {
        _ = bounds;
        _ = blend;
        drawContent(session);
    }

    public static bool TryMapBlendMode(BlendModeKind blend, out BlendEffectMode mode)
    {
        switch (blend)
        {
            case BlendModeKind.Multiply:
                mode = BlendEffectMode.Multiply;
                return true;
            case BlendModeKind.Screen:
                mode = BlendEffectMode.Screen;
                return true;
            case BlendModeKind.Overlay:
                mode = BlendEffectMode.Overlay;
                return true;
            case BlendModeKind.Darken:
                mode = BlendEffectMode.Darken;
                return true;
            case BlendModeKind.Lighten:
                mode = BlendEffectMode.Lighten;
                return true;
            case BlendModeKind.PlusLighter:
                mode = BlendEffectMode.LinearDodge;
                return true;
            default:
                mode = BlendEffectMode.Multiply;
                return false;
        }
    }
}
