#nullable enable

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;

using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Adapters.Rendering.Pipeline;

/// <summary>
/// App-lifetime owner of the single canonical render per logical output screen. Each screen is rendered
/// exactly once by a persistent <see cref="ChurchPresenter.Controls.Rendering.Engine.LayerStackHost"/>
/// parented to an always-composing shell anchor; audience windows, stage windows, and the operator
/// preview are thin <see cref="CompositionVisualSurface"/> mirrors of these renders rather than separate
/// composition trees.
/// </summary>
public interface IProgramRenderService : IScreenFramePublisher
{
    /// <summary>
    /// Binds the service to the persistent shell anchor that hosts every canonical render. Must be a
    /// present-and-composing element (full size, not collapsed/0x0/off-screen); it is kept visually
    /// hidden (opacity 0) so the operator never sees the raw canonical renders, while the compositor
    /// still ticks them so the mirror surfaces update continuously. Call once from the main window.
    /// </summary>
    void Initialize(Panel anchor);

    /// <summary>
    /// Applies runtime token values to dynamic glyph surfaces without rebuilding static batches or
    /// rebinding in-slide players (REQ-OBJ-054).
    /// Ensures: changes only DynamicGlyphs visuals; no static batch is rebuilt, no drawing surface is allocated at an unchanged size,
    /// and no player is rebound (I36). The frozen payload identity does not change.
    /// </summary>
    void ApplyDynamicGlyphs(string screenId, Backend.Layers.LayerId layer, IReadOnlyDictionary<string, string> tokens);
}
