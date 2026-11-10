#nullable enable
using Microsoft.UI.Composition;
namespace ChurchPresenter.Controls.Rendering.Engine;
/// <summary>
/// Shares one <see cref="LiveInputSurfaceRenderer"/> per capture source inside a Slide slot so
/// multiple in-slide live-input nodes or fills do not open a second session for the same source id.
/// </summary>
internal sealed class InSlideLiveInputBinding : IDisposable
{
    private readonly LiveInputSurfaceRenderer _renderer;
    private int _referenceCount;
    public InSlideLiveInputBinding(Compositor compositor)
    {
        _renderer = new LiveInputSurfaceRenderer(compositor);
    }
    public LiveInputSurfaceRenderer Renderer => _renderer;
    public string? SourceId => _renderer.ConnectedSourceId;
    public void AddReference() => Interlocked.Increment(ref _referenceCount);
    public void ReleaseReference()
    {
        if (Interlocked.Decrement(ref _referenceCount) > 0)
            return;
        _ = _renderer.DisconnectAsync();
    }
    public void Dispose()
    {
        _renderer.Dispose();
    }
}
