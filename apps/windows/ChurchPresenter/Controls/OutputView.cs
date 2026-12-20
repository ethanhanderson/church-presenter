using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;

namespace ChurchPresenter.Controls;

/// <summary>
/// Draws one screen's output at 1920×1080 inside a Viewbox, so the large preview and the small
/// screen cards are the same picture at different sizes. One element per layer, so a cleared
/// layer disappears and a hovered clear button can fade only its layer.
/// </summary>
public sealed class OutputView : UserControl
{
    readonly LiveState _live = LiveState.Current;
    readonly Grid _canvas = new() { Width = 1920, Height = 1080 };
    readonly Viewbox _box = new() { Stretch = Stretch.Uniform };
    readonly Grid _root = new();
    readonly Grid _offPanel = new();
    readonly TextBlock _offText = new();

    public static readonly DependencyProperty ScreenProperty =
        DependencyProperty.Register(nameof(Screen), typeof(Screen), typeof(OutputView), new PropertyMetadata(null, (d, _) => ((OutputView)d).Render()));

    public Screen? Screen { get => (Screen?)GetValue(ScreenProperty); set => SetValue(ScreenProperty, value); }

    public static readonly DependencyProperty SnapshotProperty =
        DependencyProperty.Register(nameof(Snapshot), typeof(OutputSnapshot), typeof(OutputView), new PropertyMetadata(null, (d, _) => ((OutputView)d).Render()));

    /// <summary>
    /// A frozen output to draw instead of the live one: a macro's dry run or a moment in the history.
    /// Null draws the live output and follows it.
    /// </summary>
    public OutputSnapshot? Snapshot { get => (OutputSnapshot?)GetValue(SnapshotProperty); set => SetValue(SnapshotProperty, value); }

    /// <summary>True for the main preview: it shows the layer fade and a fuller off state.</summary>
    public bool IsMain { get; set; }

    OutputSnapshot _o = null!;

    public OutputView()
    {
        _box.Child = _canvas;
        _offPanel.Style = (Style)Application.Current.Resources["OutputOffPanelStyle"];
        _offText.HorizontalAlignment = HorizontalAlignment.Center;
        _offText.VerticalAlignment = VerticalAlignment.Center;
        _offPanel.Children.Add(_offText);
        _root.Children.Add(_box);
        _root.Children.Add(_offPanel);
        _root.Background = new SolidColorBrush(Colors.Black);
        Content = _root;
        Loaded += (_, _) => { _live.OutputChanged += Render; Render(); };
        Unloaded += (_, _) => _live.OutputChanged -= Render;
    }

    void Render()
    {
        var s = Screen;
        if (s is null) return;
        _o = Snapshot ?? _live.Snapshot();
        bool on = _o.Enabled.TryGetValue(s.Key, out var enabled) ? enabled : s.IsEnabled;
        _offPanel.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        _box.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _offText.Text = on ? "" : IsMain ? _live.OffReason(s) : !_live.IsGroupOn(s.Group) ? $"{s.Group} off" : "Off";
        _offText.Style = (Style)Application.Current.Resources[IsMain ? "OutputOffMainTextStyle" : "OutputOffTextStyle"];
        if (!on) return;

        if (s.Group == ScreenGroup.Stage) { _canvas.Children.Clear(); _hosts.Clear(); _stageDrawn = true; DrawStage(); }
        else DrawAudience(lowerThird: _o.LookOf(s) == "Lower third", s);
    }

    double Op(string key)
    {
        if (!_o.IsOn(key)) return 0;
        return _o.Layer(key).Opacity * (IsMain && Snapshot is null && _live.IsDimmed(key) ? 0.45 : 1);
    }

    void Add(UIElement e, string key)
    {
        e.Opacity = Op(key);
        _canvas.Children.Add(e);
    }

    // Each audience layer draws into a host that lives as long as this view. A host rebuilds its content only when
    // what it shows changes, so a fade can run across renders and a shader keeps its GPU resources.
    readonly Dictionary<string, (Grid Host, string Sig)> _hosts = [];
    readonly Dictionary<string, ShaderView> _shaders = [];
    bool _stageDrawn;

    void DrawAudience(bool lowerThird, Screen s)
    {
        if (_stageDrawn) { _canvas.Children.Clear(); _stageDrawn = false; }
        var look = LookCatalog.Find(_o.LookOf(s));
        var order = _o.Order.Count > 0 ? _o.Order : _live.Layers.Select(l => l.Key).ToList();
        var wanted = new List<Grid>();
        for (int i = order.Count - 1; i >= 0; i--) // Bottom of the stack first.
        {
            var key = order[i];
            if (_live.Layers.FirstOrDefault(l => l.Key == key) is not { IsVisual: true } layer) continue;
            var (sig, build) = Plan(layer, lowerThird);
            if (!_hosts.TryGetValue(key, out var h)) h = (new Grid(), "\0");
            if (h.Sig != sig) { h.Host.Children.Clear(); if (build() is { } e) h.Host.Children.Add(e); h.Sig = sig; }
            _hosts[key] = h;
            double fade = _o.Layer(key).Fade;
            h.Host.OpacityTransition = Snapshot is null ? new ScalarTransition { Duration = TimeSpan.FromSeconds(fade > 0 ? fade : 0.12) } : null;
            h.Host.Opacity = look.ShowsLayer(key) ? Op(key) : 0;
            wanted.Add(h.Host);
        }
        foreach (var gone in _hosts.Keys.Where(k => !order.Contains(k)).ToList()) _hosts.Remove(gone);
        if (!_canvas.Children.SequenceEqual(wanted))
        {
            _canvas.Children.Clear();
            foreach (var g in wanted) _canvas.Children.Add(g);
        }
    }

    ShaderView Shader(string slot, string name, Windows.UI.Color? a = null, Windows.UI.Color? b = null)
    {
        if (!_shaders.TryGetValue(slot, out var v)) _shaders[slot] = v = new ShaderView { Width = 640, Height = 360 };
        v.Shader = name; v.A = a; v.B = b;
        if (v.Parent is Viewbox old) old.Child = null;
        return v;
    }

    /// <summary>What a layer draws, and a signature that changes only when that drawing must change.</summary>
    (string Sig, Func<UIElement?> Build) Plan(Layer layer, bool lowerThird)
    {
        var st = _o.Layer(layer.Key);
        switch (layer.Kind)
        {
            case LayerKind.Media:
                return ($"{st.Cue?.Title}|{st.Cue?.Picture}", () => new Border { Background = MediaFill(st.Cue) });
            case LayerKind.Slide:
            {
                var slide = _live.SlideAt(_o.LiveSlide);
                return ($"{_o.LiveSlide}|{lowerThird}|{slide?.Text}|{slide?.Shader}|{slide?.Item.TextScale}|{ObjectsKey(slide)}", () => SlideLayer(slide, lowerThird));
            }
            case LayerKind.Announcements:
                return (st.Content, () => Bumper(st.Content));
            case LayerKind.Props:
                return ($"{st.Content}|{lowerThird}", () => PropLayer(st.Content, lowerThird));
            case LayerKind.Messages:
                return (st.Content, () => new Border
                {
                    VerticalAlignment = VerticalAlignment.Top,
                    Padding = new Thickness(56, 22, 56, 22),
                    Background = new SolidColorBrush(Color.FromArgb(0xB3, 0, 0, 0)),
                    Child = Text(st.Content, 42, Colors.White, TextAlignment.Left),
                });
            case LayerKind.Text:
                return (st.Content, () => new Border
                {
                    VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 64), Padding = new Thickness(40, 16, 40, 16), CornerRadius = new CornerRadius(10),
                    Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)),
                    Child = Text(st.Content, 48, Colors.White, TextAlignment.Center, FontWeights.SemiBold),
                });
            case LayerKind.Shader:
                return (st.Content, () => new Viewbox { Stretch = Stretch.Fill, Child = Shader(layer.Key, st.Content) });
            case LayerKind.Color:
                return (st.Content, () => new Border { Background = new SolidColorBrush(ParseColor(st.Content)) });
            case LayerKind.Video:
                // A picture-in-picture box, for example a sign language interpreter over the lyrics.
                return ($"{st.Cue?.Title}|{st.Cue?.Picture}", () => new Border
                {
                    Width = 560, Height = 315, Margin = new Thickness(0, 0, 64, 64), CornerRadius = new CornerRadius(16),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 255, 255, 255)), BorderThickness = new Thickness(3),
                    Background = MediaFill(st.Cue),
                });
            default:
                return ("", () => null);
        }
    }

    UIElement SlideLayer(Slide? slide, bool lowerThird)
    {
        var g = new Grid();
        if (lowerThird)
        {
            g.Children.Add(new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(120, 0, 120, 90),
                Padding = new Thickness(48, 28, 48, 28),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(0xCC, 0, 0, 0)),
                Child = Text(slide is { IsMedia: true } ? "" : slide?.Text.Replace('\n', ' ') ?? "", 56 * (slide?.Item.TextScale ?? 1), Colors.White, TextAlignment.Left),
            });
            return g;
        }
        // A slide's shader background draws behind its words, live on the GPU, and covers the media layer below.
        if (slide is { Shader.Length: > 0 }) g.Children.Add(new Viewbox { Stretch = Stretch.Fill, Child = Shader("slide", slide.Shader) });
        if (slide is not null) g.Children.Add(ObjectsCanvas(slide));
        return g;
    }

    /// <summary>Every value of the slide's objects, as one string, so an edit changes the render cache key.</summary>
    static string ObjectsKey(Slide? slide)
    {
        if (slide is null) return "";
        return string.Join(";", slide.Objects.Select(o =>
            $"{o.Kind},{o.X},{o.Y},{o.W},{o.H},{o.Rotation},{o.Opacity},{o.FontFamily},{o.FontSize},{o.Bold},{o.Align},{o.TextColor},{o.ShownText},{o.ScaleToFit},{o.Shadow},{o.StrokeWidth},{o.Fill},{o.CornerRadius}"));
    }

    /// <summary>The slide's objects in order, on a 1920×1080 canvas. Editor-only flags (hidden, locked) do not apply here.</summary>
    static Canvas ObjectsCanvas(Slide slide)
    {
        var canvas = new Canvas { Width = 1920, Height = 1080 };
        foreach (var o in slide.Objects)
        {
            var box = ObjectBox(o, slide);
            Canvas.SetLeft(box, o.X);
            Canvas.SetTop(box, o.Y);
            canvas.Children.Add(box);
        }
        return canvas;
    }

    static Border ObjectBox(CanvasObject o, Slide slide)
    {
        var box = new Border
        {
            Width = o.W, Height = o.H, Opacity = o.Opacity,
            CornerRadius = new CornerRadius(o.CornerRadius),
            Background = new SolidColorBrush(o.Fill),
            RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5),
            RenderTransform = new RotateTransform { Angle = o.Rotation },
        };
        if (o.Kind == CanvasKind.Shape && o.StrokeWidth > 0) { box.BorderThickness = new Thickness(o.StrokeWidth); box.BorderBrush = new SolidColorBrush(o.TextColor); }
        if (o.Kind == CanvasKind.Media) box.Background = new SolidColorBrush(Color.FromArgb(0x55, 0x80, 0x80, 0x80));
        if (o.Kind == CanvasKind.Text) box.Child = WordsView(o, slide is { IsMedia: true } && o.IsSlideText ? "" : o.ShownText);
        return box;
    }

    /// <summary>The words of a text object. With ScaleToFit, long text shrinks to the box instead of running off it.</summary>
    static UIElement WordsView(CanvasObject o, string words)
    {
        var weight = o.Bold ? FontWeights.SemiBold : FontWeights.Normal;
        var align = o.Align switch { TextAlign.Left => TextAlignment.Left, TextAlign.Right => TextAlignment.Right, _ => TextAlignment.Center };
        var text = Text(words, o.ShownSize, o.TextColor, align, weight);
        text.FontFamily = new FontFamily(o.FontFamily);
        text.Width = o.W;
        UIElement content = text;
        if (o.Shadow)
        {
            // A second copy under the words, shifted and dark, gives a shadow without a composition effect.
            var shade = Text(words, o.ShownSize, Color.FromArgb(0x99, 0, 0, 0), align, weight);
            shade.FontFamily = text.FontFamily;
            shade.Width = o.W;
            shade.RenderTransform = new TranslateTransform { X = o.ShownSize / 24, Y = o.ShownSize / 24 };
            content = new Grid { Children = { shade, text } };
        }
        if (!o.ScaleToFit) return new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { content } };
        return new Viewbox { StretchDirection = StretchDirection.DownOnly, Stretch = Stretch.Uniform, Child = content };
    }

    UIElement Bumper(string content)
    {
        var bumper = new Grid
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new(0, 0), EndPoint = new(1, 1),
                GradientStops = { new GradientStop { Color = Color.FromArgb(255, 0x0e, 0x3a, 0x5c), Offset = 0 }, new GradientStop { Color = Color.FromArgb(255, 0x2a, 0x1f, 0x4f), Offset = 1 } },
            },
        };
        var t = Text(content, 110, Colors.White, TextAlignment.Center, FontWeights.Bold);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.VerticalAlignment = VerticalAlignment.Center;
        bumper.Children.Add(t);
        return bumper;
    }

    UIElement? PropLayer(string content, bool lowerThird)
    {
        // Props: the prop that is on, at its own place and size (its card is a 160×90 picture of the frame).
        if (Pages.ShowPage.PropCatalog.FirstOrDefault(p => p.Name == content) is not { } prop) return null;
        const double k = 1920 / 160.0;
        return new Border
        {
            Width = prop.W * k, Height = prop.H * k,
            Margin = new Thickness(prop.Place.Left * k, prop.Place.Top * k, prop.Place.Right * k, prop.Place.Bottom * k + (lowerThird && prop.VAlign == VerticalAlignment.Bottom ? 200 : 0)),
            HorizontalAlignment = prop.HAlign, VerticalAlignment = prop.VAlign,
            CornerRadius = new CornerRadius(24),
            Background = prop.Fill,
            Child = Text(prop.Mark, Math.Min(prop.H * k * 0.5, 72), prop.MarkColor, TextAlignment.Center, FontWeights.Bold),
        };
    }

    internal static Color ParseColor(string hex)
    {
        hex = hex.TrimStart('#');
        return hex.Length == 6 && uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var v)
            ? Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v) : Colors.Black;
    }

    /// <summary>What the media layer plays: the cue's still, or its two tint colors.</summary>
    static Brush MediaFill(LayerCue? cue)
    {
        if (cue is { Picture.Length: > 0 })
            return new ImageBrush { ImageSource = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri($"ms-appx:///Assets/{cue.Picture}")), Stretch = Stretch.UniformToFill };
        var a = cue?.TintA ?? Color.FromArgb(255, 0x4a, 0x2a, 0x14);
        var b = cue?.TintB ?? Color.FromArgb(255, 0x21, 0x15, 0x2b);
        if (cue is { Kind: MediaKind.Video, TintA: null }) (a, b) = (Color.FromArgb(255, 0x1d, 0x2b, 0x53), Color.FromArgb(255, 0x3b, 0x1f, 0x4f));
        return new LinearGradientBrush
        {
            StartPoint = new(0, 0), EndPoint = new(1, 1),
            GradientStops = { new GradientStop { Color = a, Offset = 0 }, new GradientStop { Color = b, Offset = 1 } },
        };
    }


    void DrawStage()
    {
        _canvas.Background = new SolidColorBrush(Colors.Black);
        var slide = _live.SlideAt(_o.LiveSlide);
        var next = _live.SlideAt(_o.LiveSlide + 1);
        var clock = Text(DateTime.Now.ToString("h:mm"), 56, Color.FromArgb(255, 0xFF, 0xD8, 0x4D), TextAlignment.Left, FontWeights.SemiBold);
        clock.Margin = new Thickness(90, 60, 0, 0);
        _canvas.Children.Add(clock);

        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(90, 0, 90, 80), Spacing = 28 };
        var cur = Text(slide is { IsMedia: false } ? slide.Text : "", 96, Colors.White, TextAlignment.Left, FontWeights.SemiBold);
        body.Children.Add(cur);
        body.Children.Add(Text(NextText(slide, next), 50, Color.FromArgb(255, 0x9B, 0xE7, 0xA7), TextAlignment.Left));
        body.Opacity = Op("slide");
        _canvas.Children.Add(body);

        // Sermon timer on the stage, red once it passes its cue.
        if (_live.Timer("Sermon") is { IsRunning: true } sermon)
        {
            var t = Text(sermon.Text, 56, sermon.IsOverrun ? Color.FromArgb(255, 0xFF, 0x6B, 0x6B) : Colors.White, TextAlignment.Right, FontWeights.SemiBold);
            t.HorizontalAlignment = HorizontalAlignment.Right;
            t.Margin = new Thickness(0, 60, 90, 0);
            _canvas.Children.Add(t);
        }
        if (_o.StageMessage.Length > 0)
            _canvas.Children.Add(new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Padding = new Thickness(90, 20, 90, 20),
                Background = new SolidColorBrush(Color.FromArgb(255, 0x8A, 0x1F, 0x22)),
                Child = Text(_o.StageMessage, 46, Colors.White, TextAlignment.Left),
            });
    }

    /// <summary>The stage "Next" line crosses item boundaries and names the next item when it changes.</summary>
    static string NextText(Slide? cur, Slide? next)
    {
        if (next is null) return "End of service";
        var text = next.IsMedia ? $"{next.Item.Title} ({next.Group})" : next.Text.Replace('\n', ' ');
        return next.Item != cur?.Item ? $"Next item: {next.Item.Title}" + (next.IsMedia ? "" : $"\n{text}") : "Next: " + text;
    }

    static TextBlock Text(string s, double size, Color c, TextAlignment align, FontWeight? weight = null) => new()
    {
        Text = s,
        FontSize = size,
        FontWeight = weight ?? FontWeights.SemiBold,
        Foreground = new SolidColorBrush(c),
        TextAlignment = align,
        TextWrapping = TextWrapping.Wrap,
        LineHeight = size * 1.25,
        FontFamily = new FontFamily("Segoe UI Variable Display"),
    };
}
