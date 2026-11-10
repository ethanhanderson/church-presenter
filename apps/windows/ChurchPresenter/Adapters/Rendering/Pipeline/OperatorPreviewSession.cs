#nullable enable

using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Hosting;
using ChurchPresenter.Models.Output;

namespace ChurchPresenter.Adapters.Rendering.Pipeline;

/// <summary>
/// App-lifetime operator preview binder. Paints the same passive
/// <see cref="IScreenFramePublisher.GetScreenSurface"/> mirror as audience/stage
/// output windows into the Show preview card — no second compositor and no shell overlay.
/// </summary>
public sealed class OperatorPreviewSession
{
    private readonly IScreenFramePublisher _publisher;
    private ScreenMirrorBrush? _brush;
    private MirrorSurfaceView? _cardMirror;
    private string _targetScreenId = OutputScreenIds.Main;

    /// <summary>Initializes the session.</summary>
    public OperatorPreviewSession(IScreenFramePublisher publisher)
    {
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _publisher.ScreensChanged += OnRenderServiceChanged;
        ShowNavigationDiagnostics.Log("PreviewSession.Create", $"screen={_targetScreenId}");
    }

    /// <summary>True when the preview card currently has the session brush attached.</summary>
    public bool IsPreviewAttached => _cardMirror?.HasBrushAttached == true;

    /// <summary>Re-targets the mirror at another logical screen (brush swap, not re-compose).</summary>
    public void SetTargetScreen(string screenId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(screenId);
        _targetScreenId = screenId;
        EnsureBrush().SetScreen(screenId);
        if (_cardMirror is not null)
            _cardMirror.AttachBrush(_brush!);

        ShowNavigationDiagnostics.Log("PreviewSession.SetScreen", $"screen={screenId}");
    }

    /// <summary>Nudges the canonical render for the selected screen so the mirror surface exists.</summary>
    public void NudgeCanonicalRender(string screenId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(screenId);
        _targetScreenId = screenId;
        EnsureBrush().SetScreen(screenId);
        _brush!.RefreshSurface();
    }

    /// <summary>Attaches the session-owned brush to the in-tree preview card mirror.</summary>
    public void AttachToCard(MirrorSurfaceView mirror)
    {
        ArgumentNullException.ThrowIfNull(mirror);
        if (!ReferenceEquals(_cardMirror, mirror))
        {
            _cardMirror?.DetachFromSurface();
            _cardMirror = mirror;
        }

        ScreenMirrorBrush brush = EnsureBrush();
        brush.SetScreen(_targetScreenId);
        mirror.AttachBrush(brush);
        brush.RefreshSurface();
        ShowNavigationDiagnostics.Log("PreviewSession.AttachCard", $"screen={_targetScreenId}");
    }

    /// <summary>Clears the card fill when Show leaves the frame; the session brush stays alive.</summary>
    public void DetachFromCard()
    {
        _cardMirror?.DetachFromSurface();
        _cardMirror = null;
        ShowNavigationDiagnostics.Log("PreviewSession.DetachCard", $"screen={_targetScreenId}");
    }

    /// <summary>Re-binds the mirror after the canonical render surface is created or resized.</summary>
    internal void NotifyPreviewSurfaceReady()
    {
        if (_brush is null)
            return;

        _brush.SetScreen(_targetScreenId);
        _brush.RefreshSurface();
        if (_cardMirror is not null)
            _cardMirror.AttachBrush(_brush);
    }

    private ScreenMirrorBrush EnsureBrush() =>
        _brush ??= new ScreenMirrorBrush(_publisher, _targetScreenId);

    private void OnRenderServiceChanged(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        _brush?.RefreshSurface();
        if (_cardMirror is not null && _brush is not null)
            _cardMirror.AttachBrush(_brush);
    }
}
