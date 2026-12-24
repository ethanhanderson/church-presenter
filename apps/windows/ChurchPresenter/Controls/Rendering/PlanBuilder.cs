using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Makes the plan of one screen from a snapshot. It follows the same rules as <see cref="OutputView"/>, which draws the previews.
/// Requires: the thread of the live state. Ensures: a layer that did not change has the same Items object as in the plan before.
/// </summary>
/// <param name="metrics">Measures a font; see <see cref="XamlFonts"/>.</param>
/// <param name="video">The number of the video that plays on a layer, or 0; see <see cref="VideoDeck"/>.</param>
sealed class PlanBuilder(Func<FontFace, FontMetrics> metrics, Func<string, int> video)
{
    const double SlideWidth = 1920, SlideHeight = 1080;
    const string Display = "Segoe UI Variable Display";
    /// <summary>The seconds of a fade when nobody asked for a time. A sudden change looks like a mistake.</summary>
    const double QuickFade = 0.12;

    FramePlan? _last;

    /// <summary>What a screen shows in this snapshot, for a display of this shape (width divided by height).</summary>
    public FramePlan Build(OutputSnapshot o, Screen s, double shape)
    {
        bool wide = shape >= PictureSlice.Normal;
        double fw = wide ? SlideHeight * shape : SlideWidth, fh = wide ? SlideHeight : SlideWidth / shape;
        var (w, h) = s.Arrangement.Fit == PictureFit.Fill ? (fw, fh) : (SlideWidth, SlideHeight);
        return Keep(new(w, h, fw, fh, s.Arrangement.Fit, s.Group == ScreenGroup.Stage ? Colors.Black : OutputView.ParseColor(s.Background),
            s.Group == ScreenGroup.Stage ? Stage(o, s, w, h) : Audience(o, s, w, h), FrameClock.Now));
    }

    /// <summary>A test pattern in place of the show.</summary>
    public FramePlan Build(TestPattern pattern, string screen, double shape, string size)
    {
        double w = SlideHeight * shape;
        return Keep(new(w, SlideHeight, w, SlideHeight, PictureFit.Fill, Colors.Black, [new("pattern", 1, 0, pattern.Plan(screen, w, SlideHeight, size, Words))], FrameClock.Now));
    }

    FramePlan Keep(FramePlan next)
    {
        var last = _last;
        if (last is not null)
        {
            next = next with { Layers = [.. next.Layers.Select(l => last.Layers.FirstOrDefault(x => x.Key == l.Key) is { } old && old.Items.Equals(l.Items) ? l with { Items = old.Items } : l)] };
            if (next with { Time = last.Time } == last) return last;
        }
        return _last = next;
    }

    // ---- Audience ----

    Items<PlanLayer> Audience(OutputSnapshot o, Screen s, double w, double h)
    {
        var live = LiveState.Current;
        var look = LookCatalog.Find(o.LookOf(s));
        bool lowerThird = o.LookOf(s) == "Lower third";
        var order = o.Order.Count > 0 ? o.Order : live.Layers.Select(l => l.Key).ToList();
        var layers = new List<PlanLayer>();
        for (int i = order.Count - 1; i >= 0; i--) // Bottom of the stack first.
        {
            if (live.Layers.FirstOrDefault(l => l.Key == order[i]) is not { IsVisual: true } layer) continue;
            var st = o.Layer(layer.Key);
            layers.Add(new(layer.Key, st.On && look.ShowsLayer(layer.Key) ? st.Opacity : 0, st.Fade > 0 ? st.Fade : QuickFade, Layer(o, layer, st, lowerThird, w, h)));
        }
        return [.. layers];
    }

    Items<PlanItem> Layer(OutputSnapshot o, Layer layer, LayerState st, bool lowerThird, double w, double h)
    {
        var all = new Rect(0, 0, w, h);
        switch (layer.Kind)
        {
            case LayerKind.Media:
                return [Media(layer.Key, st.Cue, all, 0)];
            case LayerKind.Slide:
                return Slide(o.Carried ?? LiveState.Current.SlideAt(o.LiveSlide), lowerThird, w, h);
            case LayerKind.Announcements:
                return [new BoxItem(all, new(Rgb(0x0e3a5c), Rgb(0x2a1f4f))), Words(st.Content, 110, 700, Colors.White, all)];
            case LayerKind.Props:
                return Prop(st.Content, lowerThird, w, h);
            case LayerKind.Messages:
                return [Words(st.Content, 42, 600, Colors.White, all) with { Align = TextAlign.Left, VAlign = TextVAlign.Top, Margin = new(56, 22, 56, 22), Plate = Color.FromArgb(0xB3, 0, 0, 0) }];
            case LayerKind.Text:
                return [Words(st.Content, 48, 600, Colors.White, new(0, 0, w, Math.Max(0, h - 64))) with
                {
                    VAlign = TextVAlign.Bottom, Margin = new(40, 16, 40, 16), Plate = Color.FromArgb(0x99, 0, 0, 0), PlateRadius = 10, PlateHugs = true,
                }];
            case LayerKind.Shader:
                return Shader(st.Content, all);
            case LayerKind.Color:
                return [new BoxItem(all, new(OutputView.ParseColor(st.Content)))];
            case LayerKind.Video:
                var box = new Rect(w - 64 - 560, h - 64 - 315, 560, 315);
                return [Media(layer.Key, st.Cue, new(box.X + 3, box.Y + 3, box.Width - 6, box.Height - 6), 14.5), new BoxItem(box, new(Colors.Transparent), 16, 3, Color.FromArgb(0x66, 255, 255, 255))];
            default:
                return [];
        }
    }

    PlanItem Media(string layer, LayerCue? cue, Rect area, double radius)
    {
        var (a, b) = OutputView.Tints(cue);
        var scale = cue?.Scale switch { "Fit" => PictureScale.Fit, "Stretch" => PictureScale.Stretch, _ => PictureScale.Fill };
        var still = cue is { Picture.Length: > 0 } ? Pictures.PathOf(cue.Picture) : "";
        if (cue is { Kind: MediaKind.Video } && video(layer) is > 0 and var n) return new VideoItem(area, n, still, new(a, b), scale, radius);
        return still.Length > 0 ? new PictureItem(area, still, scale, radius) : new BoxItem(area, new(a, b), radius);
    }

    static Items<PlanItem> Shader(string name, Rect area) => ShaderCatalog.Find(name) is { } s ? [new ShaderItem(area, s.File, s.A, s.B)] : [];

    Items<PlanItem> Slide(Slide? slide, bool lowerThird, double w, double h)
    {
        if (lowerThird)
            return [Words(slide is { IsMedia: true } ? "" : slide?.Text.Replace('\n', ' ') ?? "", 56 * (slide?.Item.TextScale ?? 1), 600, Colors.White, new(120, 0, Math.Max(1, w - 240), Math.Max(0, h - 90))) with
            {
                Align = TextAlign.Left, VAlign = TextVAlign.Bottom, Margin = new(48, 28, 48, 28), Plate = Color.FromArgb(0xCC, 0, 0, 0), PlateRadius = 12,
            }];
        if (slide is null) return [];
        // A slide keeps its size and its place in the middle, also when the frame is larger. Its shader covers the frame.
        double dx = (w - SlideWidth) / 2, dy = (h - SlideHeight) / 2;
        return [.. slide.Shader.Length > 0 ? Shader(slide.Shader, new(0, 0, w, h)) : [], .. slide.Objects.Select(o => Object(o, slide.IsMedia && o.IsSlideText ? "" : o.ShownText, dx, dy))];
    }

    /// <summary>One object of a slide; see <see cref="ObjectVisual"/>.</summary>
    PlanItem Object(CanvasObject o, string words, double dx, double dy)
    {
        var area = new Rect(o.X + dx, o.Y + dy, o.W, o.H);
        var picture = o.Kind == CanvasKind.Media ? ObjectVisual.PictureOf(o) : "";
        var parts = new List<PlanItem>();
        if (picture.Length > 0) parts.Add(new PictureItem(area, Pictures.PathOf(picture), PictureScale.Fill, o.CornerRadius));
        else if (o.Kind == CanvasKind.Shape && o.StrokeWidth > 0) parts.Add(new BoxItem(area, new(o.Fill), o.CornerRadius, o.StrokeWidth, o.StrokeColor));
        else if (o.Fill.A > 0) parts.Add(new BoxItem(area, new(o.Fill), o.CornerRadius));
        if (o.Kind == CanvasKind.Text && words.Length > 0)
        {
            double k = o.ShownSize / 96, a = o.ShadowAngle * Math.PI / 180, d = o.Shadow ? o.ShadowDistance * k : 0;
            parts.Add(Words(words, o.ShownSize, o.Bold ? (ushort)600 : (ushort)400, o.TextColor, area, o.FontFamily, o.Italic) with
            {
                Align = o.Align, VAlign = o.VAlign, Shrink = o.ScaleToFit, Cut = !o.ScaleToFit,
                ShadowX = d * Math.Cos(a), ShadowY = d * Math.Sin(a), Shadow = d > 0 ? o.ShadowColor : default,
                Outline = o.StrokeWidth * k, OutlineColor = o.StrokeWidth > 0 ? o.StrokeColor : default,
            });
        }
        return parts.Count == 1 && o.Opacity == 1 && o.Rotation == 0 ? parts[0] : new GroupItem(area, o.Rotation, o.Opacity, [.. parts]);
    }

    Items<PlanItem> Prop(string name, bool lowerThird, double w, double h)
    {
        if (PropCatalog.Find(name) is not { } p) return [];
        // A prop's place is written for a picture of 160×90.
        const double k = SlideWidth / 160;
        double left = p.Place.Left * k, top = p.Place.Top * k, right = p.Place.Right * k, bottom = p.Place.Bottom * k + (lowerThird && p.VAlign == VerticalAlignment.Bottom ? 200 : 0);
        double pw = p.W * k, ph = p.H * k, freeX = w - left - right - pw, freeY = h - top - bottom - ph;
        double x = left + p.HAlign switch { HorizontalAlignment.Left => 0, HorizontalAlignment.Right => freeX, _ => freeX / 2 };
        double y = top + p.VAlign switch { VerticalAlignment.Top => 0, VerticalAlignment.Bottom => freeY, _ => freeY / 2 };
        var area = new Rect(x, y, pw, ph);
        return [new BoxItem(area, new(p.FillColor), 24), Words(p.Mark, Math.Min(ph * 0.5, 72), 700, p.MarkColor, area) with { VAlign = TextVAlign.Top, Cut = true }];
    }

    // ---- Stage ----

    /// <summary>Each region is a layer, so a timer that moves does not draw the words of the slide again. See <see cref="StageSchematic"/>.</summary>
    Items<PlanLayer> Stage(OutputSnapshot o, Screen s, double w, double h)
    {
        var layout = StageLayout.All.FirstOrDefault(l => l.Name == o.LookOf(s)) ?? StageLayout.All.FirstOrDefault();
        return layout is null ? [] : Stage(layout, StageContent.Of(o, o.IsOn("slide") ? o.Layer("slide").Opacity : 0), w, h);
    }

    Items<PlanLayer> Stage(StageLayout layout, StageContent c, double w, double h)
    {
        double kx = w / SlideWidth, ky = h / SlideHeight;
        return [.. layout.Regions.Select((r, i) => new PlanLayer($"{i} {r.Kind}", r.Kind is RegionKind.Current or RegionKind.Next or RegionKind.Notes ? c.SlideOpacity : 1, 0,
            Region(r with { X = r.X * kx, Y = r.Y * ky, W = r.W * kx, H = r.H * ky }, c)))];
    }

    /// <summary>A stage layout with the words that the galleries show in it.</summary>
    public FramePlan Sample(StageLayout layout) => Keep(new(SlideWidth, SlideHeight, SlideWidth, SlideHeight, PictureFit.Fill, Colors.Black, Stage(layout, StageContent.Sample, SlideWidth, SlideHeight), FrameClock.Now));

    Items<PlanItem> Region(StageRegion r, StageContent c)
    {
        var area = new Rect(r.X, r.Y, r.W, r.H);
        double fit = Math.Min(r.H * 0.42, r.W * 0.12);
        Color gray = Rgb(0xA1A1AA);
        // These words have no line height of their own, so the font decides.
        TextItem Fit(string text, double size, Color color, ushort weight, Rect? place = null)
        {
            var m = metrics(new(Display, weight));
            return Words(text, size, weight, color, place ?? area) with { Pitch = m.High * size, Margin = new(24, 0, 24, 0), Shrink = true };
        }
        switch (r.Kind)
        {
            case RegionKind.Current: return c.Current.Length == 0 ? [] : [Fit(c.Current, Math.Min(r.H * 0.2, 110), Colors.White, 600)];
            case RegionKind.Next: return c.Next.Length == 0 ? [] : [Fit(c.Next, Math.Min(r.H * 0.2, 60), gray, 400)];
            case RegionKind.Clock: return c.Clock.Length == 0 ? [] : [Fit(c.Clock, fit * 1.3, Colors.White, 600)];
            case RegionKind.Message: return c.Message.Length == 0 ? [] : [new BoxItem(area, new(Rgb(0xC42B1C))), Fit(c.Message, 48, Colors.White, 600)];
            case RegionKind.Timer:
                if (c.Timer.Length == 0) return [];
                var color = c.TimerIsOver ? Rgb(0xFF6B6B) : StageLayout.RegionAccent(RegionKind.Timer);
                if (c.TimerName.Length == 0) return [Fit(c.Timer, fit * 1.3, color, 600)];
                return [Fit(c.Timer, fit * 1.1, color, 600, new(r.X, r.Y, r.W, r.H * 0.88)), Fit(c.TimerName, Math.Clamp(r.H * 0.14, 20, 40), gray, 400) with { VAlign = TextVAlign.Bottom, Shrink = false, OneLine = true }];
            default:
                if (c.Notes.Length == 0) return [];
                double size = Math.Min(r.H * 0.07, 56);
                var font = metrics(new("Segoe UI Variable Text", 400));
                return [Words(c.Notes, size, 400, Colors.White, area, "Segoe UI Variable Text") with
                {
                    Pitch = Math.Max(font.High * size, Math.Min(r.H * 0.11, 86)), Margin = new(32, 72, 32, 32), Align = TextAlign.Left, VAlign = TextVAlign.Top, Shrink = true,
                }];
        }
    }

    // ---- Words ----

    /// <summary>Words in the middle of an area. A line is 1.25 times the size high, or higher when the font needs it.</summary>
    TextItem Words(string text, double size, ushort weight, Color color, Rect area, string font = Display, bool italic = false)
    {
        var face = new FontFace(font, weight, italic);
        var m = metrics(face);
        return new(text, face, size, Math.Max(size * 1.25, size * m.High), size * m.Baseline, color, area);
    }

    TextItem Words(string text, double size, ushort weight, Color color, Rect area) => Words(text, size, weight, color, area, Display);

    static Color Rgb(uint v) => Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
}

/// <summary>
/// The line height and the baseline of a font as the XAML controls have them. For some fonts Win2D has other numbers, and then the
/// words on a display would not stand where the preview shows them. Requires: the UI thread.
/// </summary>
static class XamlFonts
{
    static readonly Dictionary<FontFace, FontMetrics> Known = [];

    public static FontMetrics Measure(FontFace f)
    {
        if (Known.TryGetValue(f, out var m)) return m;
        var b = new TextBlock
        {
            Text = "Hg", FontFamily = new FontFamily(f.Family), FontSize = 100, FontWeight = new(f.Weight), UseLayoutRounding = false,
            FontStyle = f.Italic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal,
        };
        b.Measure(new Size(5000, 5000));
        return Known[f] = new(b.DesiredSize.Height / 100, b.BaselineOffset / 100);
    }
}
