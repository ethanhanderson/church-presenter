using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering;

public enum PatternKind { Grid, Bars, Steps, Focus, Words, Solid }

/// <summary>
/// A picture to set up a projector with. Screen is the key of one screen; empty covers every screen. Text goes in the middle, or is
/// what the reading pattern shows; empty shows the name of the screen. Color is for the solid color.
/// </summary>
public sealed record TestPattern(PatternKind Kind, string Screen, string Text, string Color = "#FFFFFF")
{
    public static readonly (PatternKind Kind, string Name, string Use)[] All =
    [
        (PatternKind.Grid, "Grid", "Shape, edges and overlap"),
        (PatternKind.Bars, "Color bars", "Color"),
        (PatternKind.Steps, "Gray steps", "Brightness and gamma"),
        (PatternKind.Focus, "Focus", "Sharp lines and small text"),
        (PatternKind.Words, "Reading", "Text sizes from the last row"),
        (PatternKind.Solid, "Solid color", "Even light and dead pixels"),
    ];

    public bool Covers(Screen s) => Screen.Length == 0 || Screen == s.Key;

    static SolidColorBrush Gray(double v) => new(Windows.UI.Color.FromArgb(255, (byte)Math.Round(v * 255), (byte)Math.Round(v * 255), (byte)Math.Round(v * 255)));
    static TextBlock Label(string t, double size, Brush color) => new() { Text = t, FontSize = size, Foreground = color, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, FontFamily = new FontFamily("Segoe UI Variable Display") };

    /// <summary>The same picture as <see cref="Draw"/>, for the outputs. Words makes a text from the words, size, weight, color and area.</summary>
    internal Items<PlanItem> Plan(string screen, double w, double h, string size, Func<string, double, ushort, Color, Rect, TextItem> words)
    {
        static Color Tone(double v) => Windows.UI.Color.FromArgb(255, (byte)Math.Round(v * 255), (byte)Math.Round(v * 255), (byte)Math.Round(v * 255));
        var list = new List<PlanItem>();
        void Box(double x, double y, double wide, double high, Color fill) => list.Add(new BoxItem(new(x, y, wide, high), new(fill)));
        var text = Text.Trim();
        switch (Kind)
        {
            case PatternKind.Solid:
                Box(0, 0, w, h, OutputView.ParseColor(Color));
                return [.. list];
            case PatternKind.Bars:
                uint[] bars = [0xBFBFBF, 0xBFBF00, 0x00BFBF, 0x00BF00, 0xBF00BF, 0xBF0000, 0x0000BF];
                for (int i = 0; i < bars.Length; i++) Box(i * w / bars.Length, 0, w / bars.Length + 1, h, Windows.UI.Color.FromArgb(255, (byte)(bars[i] >> 16), (byte)(bars[i] >> 8), (byte)bars[i]));
                break;
            case PatternKind.Steps:
                for (int i = 0; i <= 10; i++) Box(i * w / 11, 0, w / 11 + 1, h, Tone(i / 10.0));
                break;
            case PatternKind.Grid:
            {
                const double cells = 9;
                double cell = h / cells, r = cell * 2, most = Math.Min(w, h) - 40;
                void Line(double x1, double y1, double x2, double y2, double thick, Color c) => list.Add(new LineItem(x1, y1, x2, y2, thick, c));
                void Ring(double d, double x, double y) => list.Add(new RingItem(new(x - d / 2, y - d / 2, d, d), 4, Tone(1)));
                for (double x = w / 2 % cell; x < w; x += cell) Line(x, 0, x, h, 2, Tone(0.6));
                for (double y = h / 2 % cell; y < h; y += cell) Line(0, y, w, y, 2, Tone(0.6));
                Line(w / 2, 0, w / 2, h, 4, Tone(1));
                Line(0, h / 2, w, h / 2, 4, Tone(1));
                Ring(most, w / 2, h / 2);
                foreach (var x in new[] { r / 2 + 8, w - r / 2 - 8 }) foreach (var y in new[] { r / 2 + 8, h - r / 2 - 8 }) Ring(r, x, y);
                list.Add(new BoxItem(new(0, 0, w, h), new(Colors.Transparent), 0, 4, Windows.UI.Color.FromArgb(255, 255, 60, 60)));
                break;
            }
            case PatternKind.Focus:
            {
                const double pw = 300, ph = 200, gap = 40;
                int columns = Math.Max(3, (int)Math.Round(w / 960) | 1);
                void Stripes(double x, double y, double line, bool down)
                {
                    for (double at = 0; at < (down ? pw : ph) / 2; at += line * 2) if (down) Box(x + at, y, line, ph / 2, Tone(1)); else Box(x, y + at, pw / 2, line, Tone(1));
                }
                foreach (var (x, y) in from i in Enumerable.Range(0, columns) from y in new[] { gap, h - ph - gap } select (gap + i * (w - pw - 2 * gap) / (columns - 1), y))
                {
                    Stripes(x, y, 2, true);
                    Stripes(x + pw / 2, y, 2, false);
                    Stripes(x, y + ph / 2, 5, true);
                    Stripes(x + pw / 2, y + ph / 2, 5, false);
                }
                double top = h / 2 - 180;
                foreach (var pt in new[] { 14.0, 18, 24, 32 })
                {
                    foreach (var x in new[] { gap, w - 480 - gap }) list.Add(words($"{pt:0}  In the beginning God created", pt, 400, Tone(1), new(x, top, 480, pt * 2)) with { VAlign = TextVAlign.Top });
                    top += pt * 2.6;
                }
                break;
            }
            case PatternKind.Words:
                foreach (var dark in new[] { true, false })
                {
                    double x = dark ? 0 : w / 2, y = 30;
                    Box(x, 0, w / 2, h, Tone(dark ? 0 : 1));
                    foreach (var pt in new[] { 30.0, 40, 50, 60, 80, 100, 120, 150 })
                    {
                        var line = words($"{pt:0}  {(text.Length > 0 ? text : "The LORD is my shepherd")}", pt, 600, Tone(dark ? 1 : 0), new(x + 40, y, w / 2 - 60, pt * 1.6)) with { VAlign = TextVAlign.Top, Align = TextAlign.Left, OneLine = true };
                        list.Add(line);
                        y += line.Pitch + 10;
                    }
                }
                return [.. list];
        }
        // The name on a black plate in the middle, not wider than the space between the marks.
        var name = text.Length > 0 ? text : screen;
        double two = size.Length > 0 ? 24 : 0;
        list.Add(words(name, 56, 600, Tone(1), new(w * 0.3, h / 2 - 60 - two, w * 0.4, 120)) with { Plate = Tone(0), PlateHugs = true, Margin = new(40, 16, 40, 20), OneLine = true });
        if (size.Length > 0) list.Add(words(size, 32, 600, Tone(1), new(w * 0.3, h / 2 + 20, w * 0.4, 60)) with { Plate = Tone(0), PlateHugs = true, Margin = new(40, 0, 40, 14), OneLine = true });
        return [.. list];
    }

    /// <summary>
    /// Fills a picture of this shape, to its real edges, because the edges are what a projector is set up by. Size is the pixels of
    /// the display, or empty.
    /// </summary>
    public FrameworkElement Draw(string screen, double shape, string size)
    {
        const double h = 1080;
        double w = h * shape;
        var c = new Canvas { Width = w, Height = h, Background = Kind == PatternKind.Solid ? new SolidColorBrush(OutputView.ParseColor(Color)) : Gray(0) };
        void Put(FrameworkElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }
        void Box(double x, double width, Brush fill) => Put(new Rectangle { Width = width + 1, Height = h, Fill = fill }, x, 0);
        var text = Text.Trim();
        switch (Kind)
        {
            case PatternKind.Bars:
                uint[] bars = [0xBFBFBF, 0xBFBF00, 0x00BFBF, 0x00BF00, 0xBF00BF, 0xBF0000, 0x0000BF];
                for (int i = 0; i < bars.Length; i++) Box(i * w / bars.Length, w / bars.Length, new SolidColorBrush(Windows.UI.Color.FromArgb(255, (byte)(bars[i] >> 16), (byte)(bars[i] >> 8), (byte)bars[i])));
                break;
            case PatternKind.Steps:
                for (int i = 0; i <= 10; i++) Box(i * w / 11, w / 11, Gray(i / 10.0));
                break;
            case PatternKind.Grid: Grid(); break;
            case PatternKind.Focus: Focus(); break;
            case PatternKind.Words: Words(); return Whole();
            case PatternKind.Solid: return Whole();
        }
        var words = new StackPanel { Padding = new Thickness(40, 16, 40, 20), Background = Gray(0) };
        words.Children.Add(Label(text.Length > 0 ? text : screen, 56, Gray(1)));
        if (size.Length > 0) words.Children.Add(Label(size, 32, Gray(1)));
        c.Children.Add(new Grid { Width = w, Height = h, Children = { new Viewbox { StretchDirection = StretchDirection.DownOnly, MaxWidth = w * 0.4, Child = words, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } } });
        return Whole();

        FrameworkElement Whole() => new Viewbox { Stretch = Stretch.Fill, Child = c };

        void Grid()
        {
            // Squares from the middle, so the pattern is the same on both sides.
            const double cell = h / 9;
            var line = Gray(0.6);
            void Line(double x1, double y1, double x2, double y2, double thick, Brush b) => c.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, StrokeThickness = thick, Stroke = b });
            for (double x = w / 2 % cell; x < w; x += cell) Line(x, 0, x, h, 2, line);
            for (double y = h / 2 % cell; y < h; y += cell) Line(0, y, w, y, 2, line);
            Line(w / 2, 0, w / 2, h, 4, Gray(1));
            Line(0, h / 2, w, h / 2, 4, Gray(1));
            void Ring(double d, double x, double y) => Put(new Ellipse { Width = d, Height = d, Stroke = Gray(1), StrokeThickness = 4 }, x - d / 2, y - d / 2);
            Ring(Math.Min(w, h) - 40, w / 2, h / 2);
            double r = cell * 2;
            foreach (var x in new[] { r / 2 + 8, w - r / 2 - 8 }) foreach (var y in new[] { r / 2 + 8, h - r / 2 - 8 }) Ring(r, x, y);
            // The last line of pixels: a side that is cut off is seen at once.
            Put(new Rectangle { Width = w, Height = h, Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 60, 60)), StrokeThickness = 4 }, 0, 0);
        }

        // Fine lines in the middle and in each corner, because a projector is often sharp in only one of them.
        void Focus()
        {
            const double pw = 300, ph = 200, gap = 40;
            // Three columns on one display, and more on a wall, so each projector gets some.
            int columns = Math.Max(3, (int)Math.Round(w / 960) | 1);
            var xs = Enumerable.Range(0, columns).Select(i => gap + i * (w - pw - 2 * gap) / (columns - 1)).ToArray();
            foreach (var (x, y) in from x in xs from y in new[] { gap, h - ph - gap } select (x, y))
            {
                Put(Stripes(pw / 2, ph / 2, 2, true), x, y);
                Put(Stripes(pw / 2, ph / 2, 2, false), x + pw / 2, y);
                Put(Stripes(pw / 2, ph / 2, 5, true), x, y + ph / 2);
                Put(Stripes(pw / 2, ph / 2, 5, false), x + pw / 2, y + ph / 2);
            }
            double at = h / 2 - 180;
            foreach (var pt in new[] { 14.0, 18, 24, 32 })
            {
                foreach (var x in new[] { gap, w - 480 - gap }) Put(new TextBlock { Text = $"{pt:0}  In the beginning God created", FontSize = pt, Foreground = Gray(1), Width = 480, TextAlignment = TextAlignment.Center }, x, at);
                at += pt * 2.6;
            }
        }

        // Shapes and not a repeating gradient: with that brush WinUI draws all that comes after it at half strength.
        static Microsoft.UI.Xaml.Shapes.Path Stripes(double wide, double high, double size, bool down)
        {
            var bars = new GeometryGroup();
            for (double at = 0; at < (down ? wide : high); at += size * 2) bars.Children.Add(new RectangleGeometry { Rect = down ? new(at, 0, size, high) : new(0, at, wide, size) });
            return new Microsoft.UI.Xaml.Shapes.Path { Data = bars, Fill = Gray(1) };
        }

        // The same words at the sizes that slides use, light on dark and dark on light.
        void Words()
        {
            var line = text.Length > 0 ? text : "The LORD is my shepherd";
            foreach (var dark in new[] { true, false })
            {
                var lines = new StackPanel { Width = w / 2, Height = h, Background = Gray(dark ? 0 : 1), Padding = new Thickness(40, 30, 20, 0), Spacing = 10 };
                foreach (var pt in new[] { 30.0, 40, 50, 60, 80, 100, 120, 150 })
                    lines.Children.Add(new TextBlock { Text = $"{pt:0}  {line}", FontSize = pt, Foreground = Gray(dark ? 1 : 0), FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display"), TextTrimming = TextTrimming.Clip });
                Put(lines, dark ? 0 : w / 2, 0);
            }
        }
    }
}
