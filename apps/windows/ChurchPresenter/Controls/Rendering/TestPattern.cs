using ChurchPresenter.Data;
using Microsoft.UI;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering;

public enum PatternKind { Grid, Bars, Steps, Focus, Words, Solid, Sync }

/// <summary>
/// A picture to set up a projector with. Screen is the key of one screen; empty covers every screen. Text goes in the middle, or is
/// what the reading pattern shows; empty shows the name of the screen. Color is for the solid color. Logo is the name of an image in the
/// library, over the text; empty for none.
/// </summary>
public sealed record TestPattern(PatternKind Kind, string Screen, string Text, string Color = "#FFFFFF", string Logo = "")
{
    public static readonly (PatternKind Kind, string Name, string Use)[] All =
    [
        (PatternKind.Grid, "Grid", "Shape, edges and overlap"),
        (PatternKind.Bars, "Color bars", "Color"),
        (PatternKind.Steps, "Gray steps", "Brightness and gamma"),
        (PatternKind.Focus, "Focus", "Sharp lines and small text"),
        (PatternKind.Words, "Reading", "Text sizes from the last row"),
        (PatternKind.Solid, "Solid color", "Even light and dead pixels"),
        (PatternKind.Sync, "Sync", "Sound and picture together"),
    ];

    /// <summary>These have no name in the middle, so they have no logo.</summary>
    public static bool HasLogo(PatternKind kind) => kind is not (PatternKind.Solid or PatternKind.Words or PatternKind.Sync);

    /// <summary>The name under which <see cref="VideoDeck"/> plays the clip of the sync pattern. No media can have it.</summary>
    internal const string SyncVideo = "\0sync";
    /// <summary>
    /// The clip: 60 pictures each second. Each 2 seconds a line crosses the picture from left to right. In the middle there is a flash of
    /// 4 pictures, and a beep starts with it. It goes the same way as each other video, so what it shows is true for them.
    /// </summary>
    internal static readonly BinItem SyncClip = new() { Name = SyncVideo, Kind = MediaKind.Video, AtEnd = Storage.EndAction.Loop, FileSeconds = 60, Width = 1280, Height = 720, File = Asset("Sync.mp4") };
    static string Asset(string file) => Path.Combine(AppContext.BaseDirectory, "Assets", file);

    public bool Covers(Screen s) => Screen.Length == 0 || Screen == s.Key;

    /// <summary>
    /// A picture of this size, to its real edges, because the edges are what a projector is set up by. Size is the pixels of the
    /// display, or empty. Words makes a text from the words, size, weight, color and area.
    /// </summary>
    internal Items<PlanItem> Plan(string screen, double w, double h, string size, Func<string, double, ushort, Color, Rect, TextItem> words)
    {
        static Color Tone(double v) => Windows.UI.Color.FromArgb(255, (byte)Math.Round(v * 255), (byte)Math.Round(v * 255), (byte)Math.Round(v * 255));
        var list = new List<PlanItem>();
        void Box(double x, double y, double wide, double high, Color fill) => list.Add(new BoxItem(new(x, y, wide, high), new(fill)));
        var text = Text.Trim();
        switch (Kind)
        {
            case PatternKind.Solid:
                Box(0, 0, w, h, Ui.ParseColor(Color));
                return [.. list];
            case PatternKind.Bars:
                uint[] bars = [0xBFBFBF, 0xBFBF00, 0x00BFBF, 0x00BF00, 0xBF00BF, 0xBF0000, 0x0000BF];
                for (int i = 0; i < bars.Length; i++) Box(i * w / bars.Length, 0, w / bars.Length + 1, h, Windows.UI.Color.FromArgb(255, (byte)(bars[i] >> 16), (byte)(bars[i] >> 8), (byte)bars[i]));
                break;
            case PatternKind.Sync:
            {
                double wide = Math.Min(w, h * 16 / 9), high = wide * 9 / 16, left = (w - wide) / 2, top = (h - high) / 2, k = high / 1080;
                list.Add(new VideoItem(new(left, top, wide, high), VideoDeck.Clip(SyncVideo), Asset("Sync.png"), new(Tone(0)), PictureScale.Fit));
                // The line needs 1 second for each half of the picture.
                for (int i = -4; i <= 4; i++)
                {
                    double x = w / 2 + i * wide / 10;
                    Box(x - 2 * k, top + high * 0.83, 4 * k, high * (i == 0 ? 0.05 : 0.025), Tone(1));
                    list.Add(words(i == 0 ? "0" : $"{i * 200:+0;−0}", 32 * k, i == 0 ? (ushort)700 : (ushort)400, Tone(1), new(x - 100 * k, top + high * 0.885, 200 * k, 50 * k)));
                }
                list.Add(words("The beep comes when the line is at 0. Where the line is when you hear it: how many milliseconds the sound is late (+) or early (−).", 28 * k, 400, Tone(0.75), new(left + 80 * k, top + high * 0.935, wide - 160 * k, 60 * k)));
                return [.. list];
            }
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
        if (Logo.Length > 0 && MediaBin.Find(Logo) is { Kind: MediaKind.Image, IsMissing: false, File.Length: > 0 } logo)
        {
            // Over the name, on the same black plate, and not over the marks at the top.
            double lh = h * 0.2, lw = Math.Min(w * 0.4, lh * (logo is { Width: > 0, Height: > 0 } ? (double)logo.Width / logo.Height : 16 / 9.0)), y = h / 2 - 60 - two - lh - 24;
            Box(w / 2 - lw / 2 - 16, y - 16, lw + 32, lh + 32, Tone(0));
            list.Add(new PictureItem(new(w / 2 - lw / 2, y, lw, lh), logo.File, PictureScale.Fit));
        }
        list.Add(words(name, 56, 600, Tone(1), new(w * 0.3, h / 2 - 60 - two, w * 0.4, 120)) with { Plate = Tone(0), PlateHugs = true, Margin = new(40, 16, 40, 20), OneLine = true });
        if (size.Length > 0) list.Add(words(size, 32, 600, Tone(1), new(w * 0.3, h / 2 + 20, w * 0.4, 60)) with { Plate = Tone(0), PlateHugs = true, Margin = new(40, 0, 40, 14), OneLine = true });
        return [.. list];
    }
}
