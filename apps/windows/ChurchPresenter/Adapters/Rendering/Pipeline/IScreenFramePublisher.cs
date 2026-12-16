using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Adapters.Rendering.Pipeline;

/// <summary>
/// Publishes canonical screen frames to passive consumers (output windows, preview, future transports).
/// </summary>
public interface IScreenFramePublisher
{
    /// <summary>
    /// Mirror surface for a logical screen at native <c>RenderSize</c>.
    /// Ensures: <c>SourceSize</c> = the screen <c>RenderSize</c>, never the operator preview DIP size (REQ-RND-023); every caller gets the same canonical surface (I34).
    /// </summary>
    Microsoft.UI.Composition.CompositionVisualSurface? GetScreenSurface(string screenId);

    /// <summary>Configured render size for a logical screen when available.</summary>
    PixelSize GetScreenRenderSize(string screenId);

    /// <summary>Read-only slide scene when the slide layer is live (preview sharpen path).</summary>
    bool TryGetVisibleSlideScene(string screenId, out SlideScene scene, out Controls.Rendering.Engine.ISceneImageSource? images);

    /// <summary>True when media, still image, or live video layers are visible on the screen.</summary>
    bool HasActiveNonSlideVisualLayer(string screenId);

    /// <summary>Raised on the UI thread after a screen's canonical layers are updated.</summary>
    event EventHandler<string>? ScreenContentChanged;

    /// <summary>Raised on the UI thread whenever the set of canonical screen surfaces changes.</summary>
    event EventHandler? ScreensChanged;

    /// <summary>
    /// Future transport hook (Stream/Lobby/NDI). Initial implementation is a no-op; callers must
    /// use <see cref="GetScreenSurface"/> for passive mirrors at native <c>RenderSize</c>.
    /// Requires (target): <c>profile.TargetPixelSize == GetScreenRenderSize(screenId)</c>.
    /// Ensures (target): the callback gets the canonical surface at <c>RenderSize</c> and shares player identity; no second
    /// compositor tree is built (AC-RND-010, I34). Gap: C213 (no-op today).
    /// </summary>
    void Subscribe(string screenId, RenderProfile profile, Action<Microsoft.UI.Composition.CompositionVisualSurface> callback);
}
