using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;

namespace ChurchPresenter.Controls;

/// <summary>What a stage layout shows at one moment. An empty text leaves its place empty.</summary>
public sealed record StageContent(string Current, string Next, string Clock, string TimerName, string Timer, bool TimerIsOver, string Message, string Notes, double SlideOpacity = 1)
{
    public static readonly StageContent Sample = new("I once was lost\nBut now am found", "Was blind, but now I see", "9:41", "", "12:04", false, "Repeat chorus ×2, then bridge",
        "• Welcome first-time guests\n• John 3:16 — grace is a gift\n• Baptism video after point 2\n• Close with Doxology");

    /// <summary>What a stage screen shows now, with the slides of this snapshot. SlideOpacity 0 means that the slide layer does not show.</summary>
    internal static StageContent Of(OutputSnapshot o, double slideOpacity)
    {
        var live = LiveState.Current;
        var slide = o.Carried ?? live.SlideAt(o.LiveSlide);
        bool shown = slideOpacity > 0;
        // The first timer that runs. A layout has one place for a timer.
        var timer = live.Timers.FirstOrDefault(t => t.IsRunning);
        return new(!shown || slide is null or { IsMedia: true } ? "" : slide.Text, shown ? NextText(slide, live.SlideAt(o.LiveSlide + 1)) : "", DateTime.Now.ToString("h:mm"),
            timer?.Name ?? "", timer?.Text ?? "", timer?.IsOverrun ?? false, o.StageMessage, shown ? slide?.Notes ?? "" : "", slideOpacity);
    }

    /// <summary>The stage "Next" text crosses item boundaries and names the next item when it changes.</summary>
    static string NextText(Slide? cur, Slide? next)
    {
        if (next is null) return "End of service";
        var text = next.IsMedia ? $"{next.Item.Title} ({next.Group})" : next.Text.Replace('\n', ' ');
        return next.Item != cur?.Item ? $"Next item: {next.Item.Title}" + (next.IsMedia ? "" : $"\n{text}") : text;
    }
}

/// <summary>
/// Draws a stage layout: with sample content in the galleries and the editor, and with the live content on a stage screen. It draws
/// at 1920×1080 inside a Viewbox, so every place shows the same picture. The control builds its
/// own visuals, so item containers can recycle it.
/// </summary>
public sealed class StageSchematic : UserControl
{
    readonly Grid _canvas = new() { Width = 1920, Height = 1080, Background = new SolidColorBrush(Colors.Black) };

    public static readonly DependencyProperty LayoutProperty =
        DependencyProperty.Register(nameof(Layout), typeof(StageLayout), typeof(StageSchematic), new PropertyMetadata(null, (d, _) => ((StageSchematic)d).Render()));

    public StageLayout? Layout { get => (StageLayout?)GetValue(LayoutProperty); set => SetValue(LayoutProperty, value); }

    StageContent _content = StageContent.Sample;

    /// <summary>Draws this content. Nothing happens when it is what shows now, so a caller can do this each second.</summary>
    public void Show(StageLayout? layout, StageContent content)
    {
        // The editor changes the regions of a layout in place, so they count and not only the layout.
        var sig = layout is null ? "" : string.Join(";", layout.Regions);
        if (ReferenceEquals(layout, Layout) && content == _content && sig == _sig) return;
        (_content, _sig) = (content, sig);
        if (ReferenceEquals(layout, Layout)) Render(); else Layout = layout;
    }
    string _sig = "";

    /// <summary>
    /// Gives the picture another size than 1920×1080. Each region keeps its part of the frame, so a layout fills a display of any
    /// shape and its text is not pulled wide.
    /// </summary>
    public void Frame(double w, double h)
    {
        if (_canvas.Width == w && _canvas.Height == h) return;
        (_canvas.Width, _canvas.Height) = (w, h);
        Render();
    }

    /// <summary>True in the editor: each element shows its bounds and a name chip.</summary>
    public bool ShowBounds { get; set; }

    int _selected = -1;
    public int SelectedIndex { get => _selected; set { _selected = value; Render(); } }

    public StageSchematic()
    {
        Content = new Viewbox { Stretch = Stretch.Uniform, Child = _canvas };
    }

    void Render()
    {
        _canvas.Children.Clear();
        if (Layout is null) return;
        double kx = _canvas.Width / 1920, ky = _canvas.Height / 1080;
        for (int i = 0; i < Layout.Regions.Count; i++) _canvas.Children.Add(Region(Layout.Regions[i] with { X = Layout.Regions[i].X * kx, Y = Layout.Regions[i].Y * ky, W = Layout.Regions[i].W * kx, H = Layout.Regions[i].H * ky }, i == _selected));
    }

    UIElement Region(StageRegion r, bool selected)
    {
        var accent = StageLayout.RegionAccent(r.Kind);
        var host = new Grid
        {
            Width = r.W, Height = r.H,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(r.X, r.Y, 0, 0),
        };
        if (Picture(r, _content) is { } picture) host.Children.Add(picture);
        if (ShowBounds)
        {
            host.Children.Add(new Border
            {
                BorderThickness = new Thickness(selected ? 6 : 3),
                BorderBrush = new SolidColorBrush(selected ? (Color)Application.Current.Resources["SystemAccentColorLight2"] : Color.FromArgb(110, accent.R, accent.G, accent.B)),
                CornerRadius = new CornerRadius(8),
            });
            host.Children.Add(new Border
            {
                Background = new SolidColorBrush(accent), CornerRadius = new CornerRadius(0, 0, 8, 0),
                Padding = new Thickness(14, 4, 14, 6),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = r.Label, FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Colors.Black) },
            });
        }
        return host;
    }

    static UIElement? Picture(StageRegion r, StageContent c)
    {
        var white = new SolidColorBrush(Colors.White);
        TextBlock T(string text, double size, Brush fg, FontWeight w) => new()
        {
            Text = text, FontSize = size, Foreground = fg, FontWeight = w, TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(24, 0, 24, 0), FontFamily = new FontFamily("Segoe UI Variable Display"),
        };
        // Words that are too long for their place get smaller, and are never cut off.
        UIElement Fit(TextBlock t)
        {
            t.MaxWidth = Math.Max(1, r.W - t.Margin.Left - t.Margin.Right);
            return new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = t, HorizontalAlignment = t.HorizontalAlignment, VerticalAlignment = t.VerticalAlignment };
        }
        double fit = Math.Min(r.H * 0.42, r.W * 0.12);
        var text = r.Kind switch { RegionKind.Current => c.Current, RegionKind.Next => c.Next, RegionKind.Clock => c.Clock, RegionKind.Timer => c.Timer, RegionKind.Message => c.Message, _ => c.Notes };
        if (text.Length == 0) return null;
        var picture = r.Kind switch
        {
            RegionKind.Current => Fit(T(text, Math.Min(r.H * 0.2, 110), white, FontWeights.SemiBold)),
            RegionKind.Next => Fit(T(text, Math.Min(r.H * 0.2, 60), new SolidColorBrush(Color.FromArgb(255, 0xA1, 0xA1, 0xAA)), FontWeights.Normal)),
            RegionKind.Clock => Fit(T(text, fit * 1.3, white, FontWeights.SemiBold)),
            RegionKind.Timer => Timer(),
            RegionKind.Message => new Grid
            {
                Background = new SolidColorBrush(Color.FromArgb(255, 0xC4, 0x2B, 0x1C)),
                Children = { Fit(T(text, 48, white, FontWeights.SemiBold)) },
            },
            _ => Fit(new TextBlock
            {
                Text = text, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                FontSize = Math.Min(r.H * 0.07, 56), Foreground = white, Margin = new Thickness(32, 72, 32, 32), LineHeight = Math.Min(r.H * 0.11, 86),
                FontFamily = new FontFamily("Segoe UI Variable Text"),
            }),
        };
        if (r.Kind is RegionKind.Current or RegionKind.Next or RegionKind.Notes) picture.Opacity = c.SlideOpacity;
        return picture;

        // The name tells which timer this is. The time turns red when it is over.
        UIElement Timer()
        {
            var accent = new SolidColorBrush(c.TimerIsOver ? Color.FromArgb(255, 0xFF, 0x6B, 0x6B) : StageLayout.RegionAccent(RegionKind.Timer));
            var g = new Grid { Children = { Fit(T(text, fit * (c.TimerName.Length > 0 ? 1.1 : 1.3), accent, FontWeights.SemiBold)) } };
            if (c.TimerName.Length == 0) return g;
            var name = T(c.TimerName, Math.Clamp(r.H * 0.14, 20, 40), new SolidColorBrush(Color.FromArgb(255, 0xA1, 0xA1, 0xAA)), FontWeights.Normal);
            (name.VerticalAlignment, name.TextWrapping, name.TextTrimming) = (VerticalAlignment.Bottom, TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
            g.Children.Add(name);
            ((FrameworkElement)g.Children[0]).Margin = new Thickness(0, 0, 0, r.H * 0.12);
            return g;
        }
    }
}
