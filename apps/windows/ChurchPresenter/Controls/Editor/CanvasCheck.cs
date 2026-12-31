using System.Buffers;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>Something on a canvas that the room may not read or see well.</summary>
public sealed partial class CanvasProblem(CanvasObject on, Look? set, string line)
{
    public CanvasObject On => on;
    /// <summary>The screens that have it; null for all screens.</summary>
    public Look? Set => set;
    public string Name => set is null ? on.Name : $"{on.Name} on {set.Name}";
    public string Line => line;
    // List rows and UI Automation read the name from ToString.
    public override string ToString() => $"{Name}: {line}";
}

/// <summary>Looks for problems on a canvas. Requires: the UI thread.</summary>
static class CanvasCheck
{
    /// <summary>Words that got smaller than this part of their size are a surprise.</summary>
    const double Small = 0.6;
    /// <summary>The contrast that large words need, and with a shadow.</summary>
    const double Contrast = 3, WithShadow = 2;

    static PlanBuilder Builder => new(XamlFonts.Measure, _ => 0);
    static bool HasWords(CanvasObject o) => o is { Kind: CanvasKind.Text, IsOnCanvas: true, Opacity: > 0.05 };

    /// <summary>Where the letters of an object are, and how they fit in its box; null without letters.</summary>
    static (TurnedBox Ink, bool IsOver, double Scale)? InkOf(PlanBuilder builder, CanvasObject o)
    {
        var words = builder.Said(o);
        if (string.IsNullOrWhiteSpace(words)) return null;
        using var layout = new WordsLayout(CanvasDevice.GetSharedDevice(), builder.Letters(o, words, new(o.X, o.Y, o.W, o.H)));
        var (b, m) = (layout.Bounds, layout.Place);
        var ink = new TurnedBox(m.M31 + b.X * m.M11, m.M32 + b.Y * m.M22, b.Width * m.M11, b.Height * m.M22);
        if (o.Rotation != 0)
        {
            var box = TurnedBox.Of(o);
            var (cx, cy) = box.Out(ink.CenterX - o.X, ink.CenterY - o.Y);
            ink = new TurnedBox(cx - ink.W / 2, cy - ink.H / 2, ink.W, ink.H, o.Rotation).Outer;
        }
        return (ink, layout.IsOver, m.M11);
    }

    /// <summary>What does not fit: words in their box, words in the safe area, and objects in the picture.</summary>
    /// <param name="set">The layer set that these versions are for. Then only what is not as on all screens counts.</param>
    public static List<CanvasProblem> Places(IReadOnlyList<CanvasObject> objects, Look? set, bool safeArea, PlanBuilder? builder = null, SlideSize? size = null)
    {
        var frame = size ?? SlideSize.Normal;
        var found = new List<CanvasProblem>();
        builder ??= Builder;
        foreach (var o in objects.Where(o => o.IsOnCanvas && o.Kind is not (CanvasKind.Group or CanvasKind.Filter) && (set is null || o.Differs)))
        {
            void Add(string line) => found.Add(new(o, set, line));
            if (!TurnedBox.Of(o).Outer.Meets(frame.Box)) { Add("All of it is outside the picture"); continue; }
            if (!HasWords(o) || InkOf(builder, o) is not { } words) continue;
            if (words.IsOver) Add("The words are higher than their box");
            else if (words.Scale < Small) Add($"The words shrink to {words.Scale * 100:0}% to fit");
            // A little is no problem: a font can have a letter that is wider than its place.
            else if (safeArea && (words.Ink.X < frame.W * 0.05 - 4 || words.Ink.Right > frame.W * 0.95 + 4 || words.Ink.Y < frame.H * 0.05 - 4 || words.Ink.Bottom > frame.H * 0.95 + 4)) Add("The words go out of the safe area");
        }
        return found;
    }

    /// <summary>Measures the words against what is behind them in the picture. Done gets the words that are hard to read, on another thread.</summary>
    /// <param name="behind">Null when the canvas does not know what is behind. Then only words with a fill of their own count.</param>
    public static void Colors(IReadOnlyList<CanvasObject> objects, Look? set, Items<PlanItem>? behind, SlideSize size, Action<List<CanvasProblem>> done)
    {
        var builder = Builder;
        var words = new List<(CanvasObject On, TurnedBox Ink, Color[] Colors, double Least)>();
        foreach (var o in objects.Where(o => HasWords(o) && (behind is not null || o.Paints(PaintPart.Box).Count > 0)))
        {
            var fills = o.Paints(PaintPart.Words);
            // Only the highest fill that is a color or a gradient can be measured.
            if (fills.Count == 0 || fills[^1] is not { Opacity: > 0 } top || !top.IsGradient && top.Color is null) continue;
            var colors = (top.IsGradient ? top.Stops.Select(s => s.Color) : new[] { top.Color!.Value }).Select(c => Color.FromArgb((byte)(c.A * top.Opacity * o.Opacity), c.R, c.G, c.B)).ToArray();
            // Words with an outline of another color read on everything.
            if (o.StrokeWidth >= 3 && o.StrokeColor.A > 128 && Ratio(Light(o.StrokeColor), colors.Average(Light)) >= Contrast) continue;
            if (InkOf(builder, o) is { } ink) words.Add((o, ink.Ink, colors, o.Shadow && (o.ShadowDistance > 0 || o.ShadowBlur > 0) ? WithShadow : Contrast));
        }
        if (words.Count == 0) { done([]); return; }
        // The picture without the words. Their boxes stay, because a plate is behind the words too.
        var bare = objects.Select(o => { if (o.Kind != CanvasKind.Text) return o; var c = o.Clone(); (c.Text, c.PreviewText) = ("", null); return c; }).ToList();
        double scale = 384 / Math.Max(size.W, size.H);
        int w = (int)Math.Round(size.W * scale), h = (int)Math.Round(size.H * scale);
        StillPictures.Ask(new(ItemPicture.Whole(builder.Canvas(behind ?? [], bare, [], size)), w, h, pixels =>
        {
            var found = new List<CanvasProblem>();
            if (pixels is not null)
            {
                foreach (var t in words) if (Reads(pixels, w, h, t.Ink, t.Colors, t.Least, scale) is { } ratio) found.Add(new(t.On, set, $"The words are hard to read here (contrast {ratio:0.0} to 1)"));
                ArrayPool<byte>.Shared.Return(pixels);
            }
            done(found);
        }));
    }

    /// <summary>The contrast of words where they read worst; null when it is enough almost everywhere.</summary>
    /// <param name="pixels">Blue, green, red and alpha for each pixel of the picture.</param>
    /// <param name="scale">The pixels for one unit of the frame; null for a picture of a normal one.</param>
    internal static double? Reads(byte[] pixels, int w, int h, TurnedBox ink, Color[] colors, double least, double? scale = null)
    {
        double k = scale ?? w / SlideSize.Normal.W;
        int x1 = Math.Clamp((int)(ink.X * k), 0, w), x2 = Math.Clamp((int)Math.Ceiling(ink.Right * k), 0, w), y1 = Math.Clamp((int)(ink.Y * k), 0, h), y2 = Math.Clamp((int)Math.Ceiling(ink.Bottom * k), 0, h);
        var bad = new List<double>();
        int all = 0;
        for (int y = y1; y < y2; y++)
            for (int x = x1; x < x2; x++, all++)
            {
                int i = (y * w + x) * 4;
                double ratio = 0, back = Light(pixels[i + 2], pixels[i + 1], pixels[i]);
                foreach (var c in colors)
                {
                    double a = c.A / 255.0;
                    ratio += Ratio(back, Light(c.R * a + pixels[i + 2] * (1 - a), c.G * a + pixels[i + 1] * (1 - a), c.B * a + pixels[i] * (1 - a))) / colors.Length;
                }
                if (ratio < least) bad.Add(ratio);
            }
        if (all == 0 || bad.Count < all * 0.25) return null;
        bad.Sort();
        return bad[bad.Count / 2];
    }

    static double Ratio(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    static double Light(Color c) => Light(c.R, c.G, c.B);
    /// <summary>The relative luminance of WCAG.</summary>
    static double Light(double r, double g, double b)
    {
        static double Part(double v) => (v /= 255) <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * Part(r) + 0.7152 * Part(g) + 0.0722 * Part(b);
    }
}
