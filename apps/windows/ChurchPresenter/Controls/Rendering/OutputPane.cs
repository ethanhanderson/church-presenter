using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// The picture of one output: the part of the screen that belongs to this display, the fades to its neighbors, the corners and the
/// color. The output windows show it, and the page of an output shows the same control smaller, so both are always equal.
/// </summary>
sealed class OutputPane : Grid
{
    // From the inside to the outside: the picture, cut to this display with its fades, moved to the corners, then the color.
    readonly OutputView _view = new();
    readonly Grid _whole = new();
    readonly Canvas _cut = new() { Background = new SolidColorBrush(Colors.Black) };
    readonly Rectangle _fadeLeft = new(), _fadeRight = new();
    readonly Border _color = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    readonly GammaBrush _gamma = new();
    Screen? _screen;
    ScreenOutput? _output;
    TestPattern? _pattern;
    string _shown = "";

    public OutputPane()
    {
        Background = new SolidColorBrush(Colors.Black);
        RequestedTheme = ElementTheme.Dark;
        _whole.Children.Add(_view);
        _cut.Children.Add(_whole);
        _cut.Children.Add(_fadeLeft);
        _cut.Children.Add(_fadeRight);
        _color.Background = _gamma;
        Children.Add(_cut);
        Children.Add(_color);
        SizeChanged += (_, _) => Lay();
    }

    /// <summary>Shows this output of the screen, and the test pattern in place of the show when one covers it.</summary>
    public void Show(Screen screen, ScreenOutput output, TestPattern? pattern)
    {
        (_screen, _output, _pattern) = (screen, output, pattern is { } p && p.Covers(screen) ? pattern : null);
        Lay();
    }

    void Lay()
    {
        double w = ActualWidth, h = ActualHeight;
        if (_screen is not { } s || _output is not { } o || w < 1 || h < 1) return;
        var slice = s.Slice(o);
        // A rehearsal window has its own shape. It shows the whole picture, so a wall gets bars above and below it.
        bool window = o.Kind == OutputKind.Window;
        double shape = window && !s.IsWall ? w / h : window ? s.Shape : slice.Shape;
        var now = $"{w} {h} {shape} {slice} {o.Corners} {o.Color} {s.Key} {s.Name} {s.Arrangement} {_pattern}";
        if (now == _shown) return;
        _shown = now;

        double high = window ? Math.Min(h, w / shape) : h;
        (_whole.Width, _whole.Height) = (high * shape, high);
        Canvas.SetLeft(_whole, window ? (w - _whole.Width) / 2 : -slice.X * h);
        Canvas.SetTop(_whole, (h - high) / 2);
        (_cut.Width, _cut.Height) = (w, h);
        _cut.Clip = new RectangleGeometry { Rect = new(0, 0, w, h) };
        _cut.TransformMatrix = (o.Corners ?? new()).Matrix(w, h);
        Fade(_fadeLeft, slice.FadeLeft * h, h, 0, toRight: true, s.Arrangement.Curve);
        Fade(_fadeRight, slice.FadeRight * h, h, w - slice.FadeRight * h, toRight: false, s.Arrangement.Curve);
        _color.Visibility = Ui.Vis(o.Color is { } c && c != OutputColor.None);
        _gamma.Set(o.Color ?? OutputColor.None);

        _view.Screen = s;
        _view.Shape = shape;
        while (_whole.Children.Count > 1) _whole.Children.RemoveAt(1);
        _view.Visibility = Ui.Vis(_pattern is null);
        if (_pattern is { } p) _whole.Children.Add(p.Draw(s.Name, shape, s.IsWall ? "" : o.Connected?.Size ?? ""));
    }

    /// <summary>
    /// Half of the light at the middle of an overlap comes from each projector. The eye and the projector do not work in light but
    /// in a curve, so the fade follows that curve, or the overlap would be a dark band.
    /// </summary>
    static void Fade(Rectangle r, double w, double h, double x, bool toRight, double curve)
    {
        r.Visibility = Ui.Vis(w > 0);
        if (w <= 0) return;
        (r.Width, r.Height) = (w, h);
        Canvas.SetLeft(r, x);
        var brush = new LinearGradientBrush { StartPoint = new(toRight ? 0 : 1, 0), EndPoint = new(toRight ? 1 : 0, 0) };
        const int steps = 24;
        for (int i = 0; i <= steps; i++)
            brush.GradientStops.Add(new GradientStop { Offset = i / (double)steps, Color = Windows.UI.Color.FromArgb((byte)Math.Round(255 * (1 - Math.Pow(i / (double)steps, 1 / curve))), 0, 0, 0) });
        r.Fill = brush;
    }

    /// <summary>Changes the color of all that is behind it in the window. The system compositor does the work, not the UI thread.</summary>
    sealed partial class GammaBrush : XamlCompositionBrushBase
    {
        OutputColor _color = OutputColor.None;

        public void Set(OutputColor c)
        {
            _color = c;
            if (CompositionBrush is not CompositionEffectBrush brush) return;
            // out = black + (1 - black) × gain × in^(1/gamma), so white stays white when only black changes.
            foreach (var (name, gain) in new[] { ("Red", c.Red), ("Green", c.Green), ("Blue", c.Blue) })
            {
                brush.Properties.InsertScalar($"Color.{name}Amplitude", (float)(gain * (1 - c.Black)));
                brush.Properties.InsertScalar($"Color.{name}Exponent", (float)(1 / c.Gamma));
                brush.Properties.InsertScalar($"Color.{name}Offset", (float)c.Black);
            }
        }

        protected override void OnConnected()
        {
            if (CompositionBrush is not null) return;
            var compositor = CompositionTarget.GetCompositorForCurrentThread();
            string[] live = [.. from c in new[] { "Red", "Green", "Blue" } from p in new[] { "Amplitude", "Exponent", "Offset" } select $"Color.{c}{p}"];
            using var effect = new GammaTransferEffect { Name = "Color", Source = new CompositionEffectSourceParameter("Behind") };
            var brush = compositor.CreateEffectFactory(effect, live).CreateBrush();
            brush.SetSourceParameter("Behind", compositor.CreateBackdropBrush());
            CompositionBrush = brush;
            Set(_color);
        }

        protected override void OnDisconnected()
        {
            CompositionBrush?.Dispose();
            CompositionBrush = null;
        }
    }
}
