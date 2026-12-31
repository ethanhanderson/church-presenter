using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace ChurchPresenter.Controls.Editor;

// Which part of the frame shows, and how large.
public sealed partial class EditorCanvas
{
    /// <summary>The room around the frame when all of it shows.</summary>
    const double Around = 32;
    const double SmallestZoom = 0.05, LargestZoom = 8;

    /// <summary>The units of the page for one pixel of the frame.</summary>
    double _zoom = 0.5;
    /// <summary>The point of the frame at the middle of the view.</summary>
    double _x = SlideSize.Normal.W / 2, _y = SlideSize.Normal.H / 2;
    /// <summary>All of the frame shows, also after the size of the view changes.</summary>
    bool _fits = true;
    PictureView? _drawn;
    DispatcherTimer _sharpen = null!;

    /// <summary>The size of the frame: the one of the slides of the presentation, and the normal one in the other editors.</summary>
    internal SlideSize FrameSize
    {
        get;
        set
        {
            if (field == value) return;
            // The picture that is there has the old size. Without it, the view waits for the new one and keeps nothing of it.
            (field, Selection.Size, _drawn, _frame) = (value, value, null, null);
            EndDrag();
            Fit();
            DrawLater();
        }
    } = SlideSize.Normal;

    /// <summary>The zoom changed. 1 is one pixel of the frame for one unit of the page.</summary>
    internal event Action? ZoomChanged;
    internal double Zoom => _zoom;

    void StartView()
    {
        // While the zoom moves, the picture that is there gets larger. Then it is drawn again, as sharp as the display.
        _sharpen = Ui.Pause(120, () => { _drawn = null; ShowPicture(); });
        View.SizeChanged += (_, e) =>
        {
            View.Clip = new RectangleGeometry { Rect = new(0, 0, e.NewSize.Width, e.NewSize.Height) };
            if (_fits) Fit(); else Place(_zoom, _x, _y);
        };
        // The picture draws the space around it in this color. A contrast theme changes the brush and not the theme.
        View.RegisterPropertyChangedCallback(Panel.BackgroundProperty, (_, _) => ShowPicture());
        ActualThemeChanged += (_, _) => ShowPicture();
        Picture.PixelScaleChanged += () => { _drawn = null; Moved(); };
    }

    double PixelScale => Picture.PixelScale;

    /// <summary>The place of the top left corner of the frame in the view, on a whole pixel of the display.</summary>
    Point Corner => new(Whole(View.ActualWidth / 2 - _x * _zoom), Whole(View.ActualHeight / 2 - _y * _zoom));
    double Whole(double at) => Math.Round(at * PixelScale) / PixelScale;

    Point ToView((double X, double Y) p) => Corner is var c ? new(c.X + p.X * _zoom, c.Y + p.Y * _zoom) : default;
    Point ToFrame(Point p) => Corner is var c ? new((p.X - c.X) / _zoom, (p.Y - c.Y) / _zoom) : default;

    void Place(double zoom, double x, double y)
    {
        zoom = Math.Clamp(zoom, SmallestZoom, LargestZoom);
        bool isNew = zoom != _zoom;
        // The middle of the view stays on the frame, so the frame cannot get lost.
        (_zoom, _x, _y) = (zoom, Math.Clamp(x, 0, FrameSize.W), Math.Clamp(y, 0, FrameSize.H));
        if (isNew) { _sharpen.Stop(); _sharpen.Start(); }
        Moved();
        if (isNew) ZoomChanged?.Invoke();
    }

    void Moved()
    {
        var c = Corner;
        (LayerPlace.TranslateX, LayerPlace.TranslateY, LayerPlace.ScaleX, LayerPlace.ScaleY) = (c.X, c.Y, _zoom, _zoom);
        var safe = ToView((FrameSize.W * 0.05, FrameSize.H * 0.05));
        Canvas.SetLeft(SafeArea, safe.X);
        Canvas.SetTop(SafeArea, safe.Y);
        (SafeArea.Width, SafeArea.Height) = (FrameSize.W * 0.9 * _zoom, FrameSize.H * 0.9 * _zoom);
        ShowPicture();
        DrawMarks();
    }

    void ShowPicture()
    {
        if (!_following || _frame is not { } frame || View.ActualWidth <= 0) return;
        var c = Corner;
        double s = PixelScale;
        var view = PictureView.Of(c.X * s, c.Y * s, _zoom * s, ((SolidColorBrush)View.Background).Color, new(frame.Width, frame.Height), _drawn);
        _drawn ??= view;
        Picture.Show(ItemPicture.Whole(frame) with { View = view });
    }

    /// <summary>Shows all of the frame, and goes on to do so when the view gets another size.</summary>
    internal void Fit()
    {
        _fits = true;
        if (View.ActualWidth <= 0) return;
        // A view that was hidden or had another size has nothing to enlarge.
        if (_drawn is { } d && Math.Abs(d.W - FrameSize.W * _zoom * PixelScale) > 1) _drawn = null;
        Place(Math.Min((View.ActualWidth - 2 * Around) / FrameSize.W, (View.ActualHeight - 2 * Around) / FrameSize.H), FrameSize.W / 2, FrameSize.H / 2);
    }

    /// <summary>Shows the selected objects as large as they can be.</summary>
    internal void FitSelection()
    {
        var boxes = Selection.All.Where(o => o.IsOnCanvas).Select(Selection.Tree.BoxOf).OfType<TurnedBox>().ToList();
        if (boxes.Count == 0) { Fit(); return; }
        var box = TurnedBox.Around(boxes);
        _fits = false;
        Place(Math.Min(Math.Min((View.ActualWidth - 2 * Around) / Math.Max(1, box.W), (View.ActualHeight - 2 * Around) / Math.Max(1, box.H)), 4), box.CenterX, box.CenterY);
    }

    internal void ZoomTo(double zoom) => ZoomAt(zoom, new(View.ActualWidth / 2, View.ActualHeight / 2));

    /// <summary>The steps of the keys and the menu.</summary>
    static readonly double[] ZoomSteps = [0.1, 0.25, 0.5, 0.75, 1, 1.5, 2, 3, 4, 6, 8];
    internal void ZoomIn() => ZoomTo(ZoomSteps.FirstOrDefault(z => z > _zoom * 1.01, LargestZoom));
    internal void ZoomOut() => ZoomTo(ZoomSteps.LastOrDefault(z => z < _zoom * 0.99, SmallestZoom));

    /// <summary>Changes the zoom. The point of the frame that is at this place of the view stays there.</summary>
    void ZoomAt(double zoom, Point at)
    {
        zoom = Math.Clamp(zoom, SmallestZoom, LargestZoom);
        var p = ToFrame(at);
        _fits = false;
        Place(zoom, p.X - (at.X - View.ActualWidth / 2) / zoom, p.Y - (at.Y - View.ActualHeight / 2) / zoom);
    }

    void Pan(double dx, double dy)
    {
        _fits = false;
        Place(_zoom, _x - dx / _zoom, _y - dy / _zoom);
    }
}
