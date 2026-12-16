#nullable enable

using ChurchPresenter.Adapters.Rendering.Pipeline;
using ChurchPresenter.Services.Output.Screens;

using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

using System.Numerics;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// A passive, full-bleed mirror of one logical screen's canonical render. Hosts a
/// <see cref="ScreenMirrorBrush"/> on a layout-sized rectangle (XamlCompositionBrushBase) so the
/// feed participates in XAML layout instead of a shell overlay.
/// </summary>
public sealed class MirrorSurfaceView : Grid
{
    private readonly Rectangle _surface;
    private IScreenFramePublisher? _publisher;
    private ScreenMirrorBrush? _brush;
    private bool _usesExternalBrush;
    private RectangleClip? _surfaceBoundsClip;
    private ScreenViewport _viewport = ScreenViewport.Full;

    /// <summary>Initializes the mirror surface view.</summary>
    public MirrorSurfaceView()
    {
        Background = new SolidColorBrush(Colors.Transparent);
        _surface = new Rectangle
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        Children.Add(_surface);
        Loaded += (_, _) => UpdateBoundsClip();
        SizeChanged += (_, _) => UpdateBoundsClip();
        Unloaded += OnUnloaded;
    }

    /// <summary>Keeps the composition mirror brush inside this element's layout bounds.</summary>
    private void UpdateBoundsClip()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            Clip = null;
            ElementCompositionPreview.GetElementVisual(_surface).Clip = null;
            return;
        }

        Clip = new RectangleGeometry
        {
            Rect = new Rect(0, 0, ActualWidth, ActualHeight),
        };

        var visual = ElementCompositionPreview.GetElementVisual(_surface);
        RectangleClip clip = _surfaceBoundsClip ??= visual.Compositor.CreateRectangleClip();
        clip.Left = 0;
        clip.Top = 0;
        clip.Right = (float)ActualWidth;
        clip.Bottom = (float)ActualHeight;
        clip.TopLeftRadius = Vector2.Zero;
        clip.TopRightRadius = Vector2.Zero;
        clip.BottomLeftRadius = Vector2.Zero;
        clip.BottomRightRadius = Vector2.Zero;
        visual.Clip = clip;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        if (_usesExternalBrush)
        {
            // TeardownForNavigation already cleared the page fill; session brush stays on OperatorPreviewSession.
            return;
        }

        Unbind();
    }

    /// <summary>True when the mirror rectangle currently has a fill brush assigned.</summary>
    public bool HasBrushAttached => _surface.Fill is not null;

    /// <summary>Disconnects the mirror from the rectangle without destroying an app-owned brush.</summary>
    public void DetachFromSurface()
    {
        _surface.Fill = null;
        if (!_usesExternalBrush)
            _brush = null;
        _publisher = null;
    }

    /// <summary>Legacy unbind — also drops external brush ownership.</summary>
    public void Unbind()
    {
        _usesExternalBrush = false;
        DetachFromSurface();
        _brush = null;
    }

    /// <summary>Attaches a persistent brush owned by <see cref="ViewModels.OutputViewModel"/>.</summary>
    public void AttachBrush(ScreenMirrorBrush brush)
    {
        ArgumentNullException.ThrowIfNull(brush);
        _usesExternalBrush = true;
        _brush = brush;
        _surface.Fill = brush;
    }

    /// <summary>Shows only one viewport of the screen surface (I151); survives later <see cref="Bind"/> calls.</summary>
    public void SetViewport(ScreenViewport viewport)
    {
        ArgumentNullException.ThrowIfNull(viewport);
        _viewport = viewport;
        _brush?.SetViewport(viewport);
    }

    /// <summary>Points this mirror at a logical screen's canonical render (instant brush swap).</summary>
    public void Bind(IScreenFramePublisher publisher, string screenId)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentException.ThrowIfNullOrWhiteSpace(screenId);

        _publisher = publisher;
        _usesExternalBrush = false;
        if (_brush is null)
        {
            _brush = new ScreenMirrorBrush(publisher, screenId);
            _brush.SetViewport(_viewport);
            _surface.Fill = _brush;
        }
        else
        {
            _brush.SetScreen(screenId);
        }
    }
}
