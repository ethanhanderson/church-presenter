using System.ComponentModel;
using System.Numerics;

using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

using ChurchPresenter.Adapters.Rendering.Pipeline;
using ChurchPresenter.Hosting;
using ChurchPresenter.Services.Show;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;

namespace ChurchPresenter.Features.Show.Output;

/// <summary>
/// Operator preview card. Hosts an in-tree <see cref="ChurchPresenter.Controls.Rendering.Engine.MirrorSurfaceView"/> of the selected
/// output screen's canonical render so the feed participates in Show layout instead of overlaying it.
/// </summary>
public sealed partial class ProgramOutputSurface : UserControl
{
    private const int PreviewAttachRenderingPasses = 4;
    private const int MaxPreviewAttachAttempts = 120;
    private const float PreviewCornerRadius = 8f;

    private int _deferredAttachPassesRemaining;
    private int _deferredAttachAttempts;
    private Action? _deferredAttachCompleted;
    private RectangleClip? _paintHostClip;

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(OutputViewModel),
        typeof(ProgramOutputSurface),
        new PropertyMetadata(null, OnViewModelChanged));

    public ProgramOutputSurface()
    {
        InitializeComponent();
        Loaded += ProgramOutputSurface_Loaded;
        Unloaded += ProgramOutputSurface_Unloaded;
    }

    public OutputViewModel? ViewModel
    {
        get => (OutputViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    /// <summary>Called after <see cref="IShowRenderSession.OperatorPreviewAttachAllowed"/> — not from the control Loaded handler during navigation transitions.</summary>
    public void SchedulePreviewAttachWhenCompositorReady(Action? onAttached = null)
    {
        ShowNavigationDiagnostics.Log("Preview.ScheduleWhenReady", "explicit after OnFrameReady");
        ScheduleDeferredAttach(onAttached);
    }

    public void TeardownForNavigation()
    {
        CancelDeferredAttach();
        if (ShowRenderBisect.SuppressOperatorPreviewAttach)
        {
            ShowNavigationDiagnostics.Log("Preview.Teardown", "suppressed by bisect");
            return;
        }

        ShowNavigationDiagnostics.Log("Preview.Teardown", "detach card mirror");
        ViewModel?.DetachPreviewPage(PreviewMirror);
    }

    private void ProgramOutputSurface_Loaded(object sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        ApplyPreviewAspectSize();
        ApplyPaintHostClip();
        TryRefreshAttachedPreview();
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ProgramOutputSurface surface)
            return;

        if (e.OldValue is OutputViewModel oldViewModel)
            oldViewModel.PropertyChanged -= surface.ViewModel_PropertyChanged;

        if (e.NewValue is OutputViewModel newViewModel)
            newViewModel.PropertyChanged += surface.ViewModel_PropertyChanged;

        surface.ApplyPreviewAspectSize();
        surface.TryRefreshAttachedPreview();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        _ = sender;
        if (e.PropertyName is nameof(OutputViewModel.FrameWidth)
            or nameof(OutputViewModel.FrameHeight))
        {
            ApplyPreviewAspectSize();
            TryRefreshAttachedPreview();
        }
    }

    private void ProgramOutputSurface_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _ = sender;
        if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5)
            ApplyPreviewAspectSize();

        ApplyPaintHostClip();

        if (_deferredAttachPassesRemaining > 0 || _deferredAttachCompleted is not null)
            TryAttachPreview();
    }

    private void ApplyPreviewAspectSize()
    {
        double width = ActualWidth;
        if (width <= 0)
            return;

        double frameWidth = ViewModel?.FrameWidth ?? 1920;
        double frameHeight = ViewModel?.FrameHeight ?? 1080;
        double height = OutputPreviewCardLayout.HeightForWidth(width, frameWidth, frameHeight);
        if (height <= 0)
            return;

        if (double.IsNaN(Height) || Math.Abs(Height - height) > 0.5)
            Height = height;
    }

    private void ApplyPaintHostClip()
    {
        double width = PreviewPaintHost.ActualWidth;
        double height = PreviewPaintHost.ActualHeight;
        if (width <= 0 || height <= 0)
            return;

        Visual visual = ElementCompositionPreview.GetElementVisual(PreviewPaintHost);
        RectangleClip clip = _paintHostClip ??= visual.Compositor.CreateRectangleClip();
        clip.Left = 0;
        clip.Top = 0;
        clip.Right = (float)width;
        clip.Bottom = (float)height;
        Vector2 radius = new(PreviewCornerRadius, PreviewCornerRadius);
        clip.TopLeftRadius = radius;
        clip.TopRightRadius = radius;
        clip.BottomLeftRadius = radius;
        clip.BottomRightRadius = radius;
        visual.Clip = clip;
    }

    private void TryRefreshAttachedPreview()
    {
        if (ViewModel is null
            || !IsPreviewHostReady()
            || App.Services?.GetService<OperatorPreviewSession>()?.IsPreviewAttached != true)
            return;

        ViewModel.RepositionPreview(PreviewMirror);
    }

    private bool IsPreviewHostReady() =>
        PreviewPaintHost.ActualWidth > 0 && PreviewPaintHost.ActualHeight > 0;

    private void ScheduleDeferredAttach(Action? onAttached = null)
    {
        CancelDeferredAttach();
        _deferredAttachCompleted = onAttached;
        _deferredAttachPassesRemaining = PreviewAttachRenderingPasses;
        ShowNavigationDiagnostics.Log("Preview.ScheduleAttach", $"waitDispatcherPasses={PreviewAttachRenderingPasses}");
        EnqueueDeferredAttachPass();
    }

    private void EnqueueDeferredAttachPass()
    {
        if (_deferredAttachPassesRemaining <= 0)
            return;

        _deferredAttachPassesRemaining--;
        if (_deferredAttachPassesRemaining > 0)
        {
            DispatcherQueue? queue = DispatcherQueue.GetForCurrentThread() ?? App.MainWindow?.DispatcherQueue;
            if (queue is null)
            {
                TryAttachPreview();
                return;
            }

            queue.TryEnqueue(DispatcherQueuePriority.Low, EnqueueDeferredAttachPass);
            return;
        }

        _deferredAttachPassesRemaining = 0;
        TryAttachPreview();
    }

    private void CancelDeferredAttach()
    {
        _deferredAttachPassesRemaining = 0;
        _deferredAttachAttempts = 0;
        _deferredAttachCompleted = null;
    }

    private void TryAttachPreview()
    {
        if (ShowRenderBisect.SuppressOperatorPreviewAttach)
        {
            ShowNavigationDiagnostics.Log("Preview.Attach", "suppressed by bisect");
            CompleteDeferredAttach();
            return;
        }

        if (App.Services?.GetService<IShowRenderSession>() is { OperatorPreviewAttachAllowed: false } session)
        {
            if (_deferredAttachAttempts++ >= MaxPreviewAttachAttempts)
            {
                ShowNavigationDiagnostics.Log(
                    "Preview.Attach",
                    $"gave up waiting for OnFrameReady phase={session.ThumbnailRasterPhase}");
                CompleteDeferredAttach();
                return;
            }

            ShowNavigationDiagnostics.Log(
                "Preview.Attach",
                $"deferred phase={session.ThumbnailRasterPhase}");
            ScheduleDeferredAttach();
            return;
        }

        if (!IsRenderAnchorReady())
        {
            if (_deferredAttachAttempts++ >= MaxPreviewAttachAttempts)
            {
                ShowNavigationDiagnostics.Log("Preview.Attach", "gave up waiting for render anchor");
                CompleteDeferredAttach();
                return;
            }

            ShowNavigationDiagnostics.Log("Preview.Attach", "anchor not ready; retry next frame");
            ScheduleDeferredAttach();
            return;
        }

        ApplyPreviewAspectSize();
        if (!IsPreviewHostReady())
        {
            if (_deferredAttachAttempts++ >= MaxPreviewAttachAttempts)
            {
                ShowNavigationDiagnostics.Log("Preview.Attach", "gave up waiting for preview layout");
                CompleteDeferredAttach();
                return;
            }

            ShowNavigationDiagnostics.Log("Preview.Attach", "preview slot not laid out; retry next frame");
            ScheduleDeferredAttach();
            return;
        }

        _deferredAttachAttempts = 0;

        try
        {
            ShowNavigationDiagnostics.Log("Preview.Attach", "attach in-tree mirror");
            ViewModel?.AttachPreview(PreviewMirror);
            ApplyPaintHostClip();
            CompleteDeferredAttach();
        }
        catch (Exception ex)
        {
            ShowNavigationDiagnostics.Log("Preview.AttachFailed", ex.Message);
            CompleteDeferredAttach();
        }
    }

    private void CompleteDeferredAttach()
    {
        Action? onAttached = _deferredAttachCompleted;
        _deferredAttachCompleted = null;
        _deferredAttachAttempts = 0;
        if (onAttached is null)
            return;

        DispatcherQueue? queue = DispatcherQueue.GetForCurrentThread() ?? App.MainWindow?.DispatcherQueue;
        if (queue is null)
        {
            onAttached();
            return;
        }

        queue.TryEnqueue(DispatcherQueuePriority.Low, () => onAttached());
    }

    private static bool IsRenderAnchorReady()
    {
        if (App.MainWindow is not MainWindow mainWindow)
            return false;

        return ElementCompositionPreview.GetElementVisual(mainWindow.RenderAnchorPanel)?.Compositor is not null;
    }

    private void ProgramOutputSurface_Unloaded(object sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (ViewModel is not null)
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;

        CancelDeferredAttach();
    }
}
