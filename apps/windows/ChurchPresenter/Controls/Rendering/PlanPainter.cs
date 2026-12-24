using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.UI;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Draws plans with one graphics device. What stands still becomes one texture for each layer, so a frame only puts textures over
/// each other. Shaders and videos draw in every frame. Requires: one thread at a time. Ensures: a layer keeps its old picture until
/// the new one has loaded (at most <see cref="LongestWait"/>), so a change never shows an empty moment; an item that cannot be drawn
/// is left out, and the others stay; only a lost device throws.
/// </summary>
sealed partial class PlanPainter(CanvasDevice device) : IDisposable
{
    /// <summary>Seconds. A picture that takes longer comes in when it is ready.</summary>
    const double LongestWait = 0.5;

    readonly List<Shown> _layers = [];
    readonly Dictionary<(string File, int W, int H, PictureScale Scale), Loading> _pictures = [];
    readonly Dictionary<string, byte[]?> _code = [];
    OutputPlan? _plan;
    Place _place;
    CanvasRenderTarget? _scene;

    /// <summary>Where the picture is on the output, in pixels, and how large one unit of it is.</summary>
    readonly record struct Place(int W, int H, double X, double Y, double ScaleX, double ScaleY, Rect Frame);

    /// <summary>True while something moves or loads, so the next frame differs from this one.</summary>
    public bool Moves { get; private set; } = true;
    /// <summary>True when the last frame had every picture of the plan.</summary>
    public bool IsReady => _layers.TrueForAll(l => l is { Next: null, Now: null or { Late: false } }) && _pictures.Values.All(p => p.Load.IsCompleted);

    /// <summary>Takes a plan for an output of this size in pixels.</summary>
    public void Set(OutputPlan plan, int w, int h)
    {
        var place = PlaceOf(plan, w, h);
        bool moved = place != _place;
        (_plan, _place) = (plan, place);
        var next = new List<Shown>(plan.Frame.Layers.Count);
        foreach (var l in plan.Frame.Layers)
        {
            var s = _layers.Find(x => x.Key == l.Key) ?? new Shown(l.Key);
            _layers.Remove(s);
            next.Add(s);
            if (moved || !ReferenceEquals((s.Next ?? s.Now)?.Items, l.Items))
            {
                s.Next?.Dispose();
                s.Next = new Content(l.Items, FrameClock.Now);
            }
            s.Want = (l.Opacity, l.Fade, plan.Frame.Time);
        }
        foreach (var gone in _layers) gone.Dispose();
        _layers.Clear();
        _layers.AddRange(next);
        Moves = true;
    }

    static Place PlaceOf(OutputPlan p, int w, int h)
    {
        var f = p.Frame;
        double shape = f.FrameWidth / f.FrameHeight;
        double high = p.IsWindow ? Math.Min(h, w / shape) : h, wide = high * shape;
        double left = p.IsWindow ? (w - wide) / 2 : -p.Slice.X * h, top = (h - high) / 2;
        // The picture on the frame: the same size, in the middle with bars, or pulled to fill it.
        double sx = wide / f.Width, sy = high / f.Height;
        if (f.Fit == PictureFit.Bars) sx = sy = Math.Min(sx, sy);
        return new(w, h, left + (wide - f.Width * sx) / 2, top + (high - f.Height * sy) / 2, sx, sy, new(left, top, wide, high));
    }

    /// <summary>Draws the frame that shows at this time. Requires: Set came first; the session is in pixels.</summary>
    public void Paint(CanvasDrawingSession ds, double time)
    {
        if (_plan is not { } plan) { ds.Clear(Colors.Black); return; }
        Moves = false;
        Advance(time);
        var color = plan.Color is { } c && c != OutputColor.None ? plan.Color : null;
        var corners = plan.Corners is { IsStraight: false } ? plan.Corners : null;
        if (color is null && corners is null) { ds.Clear(Colors.Black); Picture(ds, plan, time); return; }

        // The whole picture first, then moved to its corners, then the color of all that the display shows, also outside the corners.
        if (_scene is null || _scene.SizeInPixels.Width != _place.W || _scene.SizeInPixels.Height != _place.H) { _scene?.Dispose(); _scene = Target(_place.W, _place.H); }
        using (var into = _scene.CreateDrawingSession()) { into.Clear(Colors.Black); Picture(into, plan, time); }
        byte black = (byte)Math.Round(255 * (color?.Black ?? 0));
        ds.Clear(Color.FromArgb(255, black, black, black));
        using var moved = corners is null ? null : new Transform3DEffect { Source = _scene, TransformMatrix = corners.Matrix(_place.W, _place.H), InterpolationMode = CanvasImageInterpolation.Linear };
        ICanvasImage image = moved is null ? _scene : moved;
        using var effect = color is null ? null : Transfer(image, color);
        ds.DrawImage(effect is null ? image : effect);
    }

    // out = black + (1 - black) × gain × in^(1/gamma), so white stays white when only black changes.
    static GammaTransferEffect Transfer(ICanvasImage source, OutputColor c) => new()
    {
        Source = source, ClampOutput = true,
        RedAmplitude = (float)(c.Red * (1 - c.Black)), RedExponent = (float)(1 / c.Gamma), RedOffset = (float)c.Black,
        GreenAmplitude = (float)(c.Green * (1 - c.Black)), GreenExponent = (float)(1 / c.Gamma), GreenOffset = (float)c.Black,
        BlueAmplitude = (float)(c.Blue * (1 - c.Black)), BlueExponent = (float)(1 / c.Gamma), BlueOffset = (float)c.Black,
    };

    /// <summary>The background, the layers, and the fades to the displays beside this one.</summary>
    void Picture(CanvasDrawingSession ds, OutputPlan plan, double time)
    {
        var f = plan.Frame;
        var area = new Rect(_place.X, _place.Y, f.Width * _place.ScaleX, f.Height * _place.ScaleY);
        ds.FillRectangle(area, f.Background);
        // Nothing goes outside the picture, or a layer would draw on the bars.
        bool cut = area.X > 0.5 || area.Y > 0.5;
        using (cut ? ds.CreateLayer(1, area) : null)
            foreach (var l in _layers)
            {
                if (l.Now is not { } now || l.Opacity <= 0) continue;
                using (l.Opacity < 1 && now.Parts.Count > 1 ? ds.CreateLayer((float)l.Opacity) : null)
                    foreach (var part in now.Parts)
                        try { Draw(ds, part, now.Parts.Count > 1 ? 1 : (float)l.Opacity, time); } catch (Exception e) when (CanSkip(part.Moving, e)) { part.Moving = null; }
            }
        if (plan.IsWindow) return;
        Fade(ds, plan.Slice.FadeLeft * _place.H, 0, true, plan.Curve);
        Fade(ds, plan.Slice.FadeRight * _place.H, _place.W - plan.Slice.FadeRight * _place.H, false, plan.Curve);
    }

    /// <summary>
    /// Half of the light at the middle of an overlap comes from each projector. The eye and the projector do not work in light but
    /// in a curve, so the fade follows that curve, or the overlap would be a dark band.
    /// </summary>
    void Fade(CanvasDrawingSession ds, double wide, double x, bool toRight, double curve)
    {
        if (wide <= 0) return;
        const int steps = 24;
        var stops = new CanvasGradientStop[steps + 1];
        for (int i = 0; i <= steps; i++) stops[i] = new((float)i / steps, Color.FromArgb((byte)Math.Round(255 * (1 - Math.Pow(i / (double)steps, 1 / curve))), 0, 0, 0));
        using var brush = new CanvasLinearGradientBrush(device, stops) { StartPoint = new((float)(toRight ? x : x + wide), 0), EndPoint = new((float)(toRight ? x + wide : x), 0) };
        ds.FillRectangle(new Rect(x, 0, wide, _place.H), brush);
    }

    /// <summary>One bad item, such as a font that Windows cannot read, must not take the picture off the display.</summary>
    bool CanSkip(PlanItem? item, Exception e)
    {
        if (item is null || e is OutOfMemoryException || device.IsDeviceLost(e.HResult)) return false;
        App.LogCrash($"An output cannot draw {item}", e);
        return true;
    }

    // ---- What each layer shows ----

    sealed partial class Shown(string key) : IDisposable
    {
        public readonly string Key = key;
        /// <summary>What shows, and what comes after it as soon as it has loaded.</summary>
        public Content? Now, Next;
        public (double Opacity, double Fade, double Since) Want;
        public double Opacity;
        /// <summary>Content that came while the layer did not show. It loads when the layer is needed.</summary>
        public Items<PlanItem>? Skipped;
        double _from, _to = -1, _start, _length;

        /// <summary>Moves the opacity to where it is at this time. Returns true while it still moves.</summary>
        public bool Fade(double time)
        {
            if (_to != Want.Opacity)
            {
                // The first plan of an output shows as it is. Later changes fade from what shows now.
                bool first = _to < 0;
                (_from, _to, _length) = (first ? Want.Opacity : Opacity, Want.Opacity, Want.Fade);
                // On every display the fade starts when the plan did. A layer that had to load first starts when it is there.
                _start = Math.Max(Want.Since, time - 0.05);
            }
            double t = _length <= 0 ? 1 : Math.Clamp((time - _start) / _length, 0, 1);
            Opacity = _from + (_to - _from) * t;
            return t < 1;
        }

        public void Dispose() { Now?.Dispose(); Next?.Dispose(); }
    }

    sealed partial class Content(Items<PlanItem> items, double since) : IDisposable
    {
        public readonly Items<PlanItem> Items = items;
        public readonly double Since = since;
        public List<Part> Parts = [];
        /// <summary>A picture came too late, so the textures must be made again when it is there.</summary>
        public bool Late;
        public void Dispose() { foreach (var p in Parts) p.Dispose(); Parts = []; }
    }

    /// <summary>Items that stand still, in one texture at X and Y; or one item that moves.</summary>
    sealed partial class Part : IDisposable
    {
        public CanvasRenderTarget? Still;
        public float X, Y;
        public PlanItem? Moving;
        public PixelShaderEffect? Shader;
        public CanvasRenderTarget? ShaderPicture;
        public VideoFrames? Video;
        public void Dispose() { Still?.Dispose(); Shader?.Dispose(); ShaderPicture?.Dispose(); Video?.Dispose(); }
    }

    void Advance(double time)
    {
        bool changed = false;
        foreach (var l in _layers)
        {
            if (l.Next is { } next)
            {
                // A layer that does not show and will not show costs nothing.
                if (l.Want.Opacity <= 0 && l.Opacity <= 0) { l.Now?.Dispose(); (l.Now, l.Next) = (null, null); next.Dispose(); l.Skipped = next.Items; }
                else
                {
                    bool ready = Prepare(next);
                    if (ready || time - next.Since > LongestWait || l.Now is null && !HasVideo(next.Items)) { Make(next, !ready); l.Now?.Dispose(); (l.Now, l.Next) = (next, null); changed = true; }
                    else Moves = true;
                }
            }
            else if (l.Now is null && l.Skipped is { } items && l.Want.Opacity > 0) { l.Next = new Content(items, time); l.Skipped = null; Moves = true; }
            else if (l.Now is { Late: true } late)
            {
                if (Prepare(late)) { late.Dispose(); Make(late, false); changed = true; } else Moves = true;
            }
            // While new content loads, the layer stays as it is, unless it must go away.
            if (l.Next is null || l.Want.Opacity < l.Opacity) Moves |= l.Fade(time);
            Moves |= l.Opacity > 0 && l.Now is { } now && now.Parts.Exists(p => p.Moving is not null);
        }
        if (changed) Forget();
    }

    static bool HasVideo(Items<PlanItem> items) { foreach (var i in items.Span) if (i is VideoItem) return true; return false; }

    /// <summary>Starts to load what these items need. Returns true when all of it is there.</summary>
    bool Prepare(Content c)
    {
        bool ready = true;
        foreach (var i in c.Items.Span) ready &= Prepare(i);
        return ready;
    }

    bool Prepare(PlanItem item)
    {
        switch (item)
        {
            case PictureItem p: return Find(p.File, p.Area, p.Scale).Load.IsCompleted;
            case VideoItem v: return VideoDeck.HasFrame(v.Video) && (v.Still.Length == 0 || Find(v.Still, v.Area, v.Scale).Load.IsCompleted);
            case GroupItem g: { bool ready = true; foreach (var i in g.Items.Span) ready &= Prepare(i); return ready; }
            default: return true;
        }
    }

    /// <summary>Makes the textures. Items that stand still and are beside each other in the order share one.</summary>
    void Make(Content c, bool late)
    {
        var still = new List<PlanItem>();
        void Flush() { if (still.Count > 0 && Texture(still) is { } part) c.Parts.Add(part); still.Clear(); }
        foreach (var item in c.Items)
        {
            if (item is ShaderItem or VideoItem)
            {
                Flush();
                var part = new Part { Moving = item };
                if (item is ShaderItem s && Code(s.File) is { } code)
                    try { part.Shader = new PixelShaderEffect(code); } catch (Exception e) when (CanSkip(item, e)) { }
                c.Parts.Add(part);
            }
            else still.Add(item);
        }
        Flush();
        c.Late = late && c.Items.Any(i => i is not VideoItem && !Prepare(i));
    }

    byte[]? Code(string file)
    {
        if (_code.TryGetValue(file, out var known)) return known;
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Shaders", file);
        return _code[file] = File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    // ---- Items that stand still ----

    /// <summary>One texture, only as large as what it holds and what this output shows of it.</summary>
    Part? Texture(List<PlanItem> items)
    {
        using var list = new CanvasCommandList(device);
        using (var ds = list.CreateDrawingSession())
        {
            // Colored edges on the letters are for a screen near the eye, and they do not work on a clear texture.
            ds.TextAntialiasing = CanvasTextAntialiasing.Grayscale;
            var m = Matrix3x2.CreateScale((float)_place.ScaleX, (float)_place.ScaleY) * Matrix3x2.CreateTranslation((float)_place.X, (float)_place.Y);
            foreach (var i in items)
                try { Draw(ds, i, m); } catch (Exception e) when (CanSkip(i, e)) { }
        }
        var b = list.GetBounds(device);
        double left = Math.Max(0, Math.Floor(b.Left) - 1), top = Math.Max(0, Math.Floor(b.Top) - 1), right = Math.Min(_place.W, Math.Ceiling(b.Right) + 1), bottom = Math.Min(_place.H, Math.Ceiling(b.Bottom) + 1);
        if (!(right > left && bottom > top)) return null;
        var part = new Part { Still = Target((int)(right - left), (int)(bottom - top)), X = (float)left, Y = (float)top };
        using (var ds = part.Still.CreateDrawingSession()) { ds.Clear(Colors.Transparent); ds.DrawImage(list, -part.X, -part.Y); }
        return part;
    }

    CanvasRenderTarget Target(int w, int h) => new(device, w, h, 96, DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Premultiplied);

    void Draw(CanvasDrawingSession ds, PlanItem item, Matrix3x2 m)
    {
        ds.Transform = m;
        switch (item)
        {
            case BoxItem b: Box(ds, b); break;
            case LineItem l: ds.DrawLine((float)l.X1, (float)l.Y1, (float)l.X2, (float)l.Y2, l.Color, (float)l.Thick); break;
            case RingItem r:
                ds.DrawEllipse((float)(r.Area.X + r.Area.Width / 2), (float)(r.Area.Y + r.Area.Height / 2), (float)((r.Area.Width - r.Thick) / 2), (float)((r.Area.Height - r.Thick) / 2), r.Color, (float)r.Thick);
                break;
            case TextItem t: Words(ds, t, m); break;
            case PictureItem p: if (Find(p.File, p.Area, p.Scale) is { Load: { IsCompletedSuccessfully: true, Result: { } image } }) Image(ds, image, p.Area, p.Scale, p.Radius, 1); break;
            case GroupItem g:
                var middle = new Vector2((float)(g.Area.X + g.Area.Width / 2), (float)(g.Area.Y + g.Area.Height / 2));
                var turned = Matrix3x2.CreateRotation((float)(g.Angle * Math.PI / 180), middle) * m;
                // The layer keeps the transform that is set when it starts.
                ds.Transform = Matrix3x2.Identity;
                using (g.Opacity < 1 ? ds.CreateLayer((float)g.Opacity) : null) foreach (var i in g.Items) Draw(ds, i, turned);
                break;
        }
    }

    ICanvasBrush Brush(Paint p, Rect area) => p.B is { } b
        ? new CanvasLinearGradientBrush(device, p.A, b) { StartPoint = new((float)area.X, (float)area.Y), EndPoint = new((float)area.Right, (float)area.Bottom) }
        : new CanvasSolidColorBrush(device, p.A);

    void Box(CanvasDrawingSession ds, BoxItem b)
    {
        var inside = Inset(b.Area, b.Border);
        // As in XAML, the radius is the one in the middle of the border.
        float r = (float)Math.Max(0, b.Radius - b.Border / 2);
        if (b.Fill.A.A > 0 || b.Fill.B is not null)
            using (var brush = Brush(b.Fill, inside)) { if (r > 0) ds.FillRoundedRectangle(inside, r, r, brush); else ds.FillRectangle(inside, brush); }
        if (b.Border <= 0) return;
        var line = Inset(b.Area, b.Border / 2);
        float lr = (float)b.Radius;
        if (lr > 0) ds.DrawRoundedRectangle(line, lr, lr, b.BorderColor, (float)b.Border); else ds.DrawRectangle(line, b.BorderColor, (float)b.Border);
    }

    static Rect Inset(Rect r, double by) => new(r.X + by, r.Y + by, Math.Max(0, r.Width - 2 * by), Math.Max(0, r.Height - 2 * by));

    /// <summary>Puts an image in an area, in the way that the scale says.</summary>
    static void Image(CanvasDrawingSession ds, CanvasBitmap image, Rect area, PictureScale scale, double radius, float opacity)
    {
        double iw = image.SizeInPixels.Width, ih = image.SizeInPixels.Height;
        Rect from = new(0, 0, iw, ih), to = area;
        if (scale == PictureScale.Fill)
        {
            double k = Math.Max(area.Width / iw, area.Height / ih), w = area.Width / k, h = area.Height / k;
            from = new((iw - w) / 2, (ih - h) / 2, w, h);
        }
        else if (scale == PictureScale.Fit)
        {
            double k = Math.Min(area.Width / iw, area.Height / ih);
            to = new(area.X + (area.Width - iw * k) / 2, area.Y + (area.Height - ih * k) / 2, iw * k, ih * k);
        }
        if (radius <= 0) { ds.DrawImage(image, to, from, opacity, CanvasImageInterpolation.Linear); return; }
        using var round = CanvasGeometry.CreateRoundedRectangle(ds, area, (float)radius, (float)radius);
        using (ds.CreateLayer(opacity, round)) ds.DrawImage(image, to, from, 1, CanvasImageInterpolation.Linear);
    }

    static readonly (int X, int Y)[] Around = [(-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1)];

    void Words(CanvasDrawingSession ds, TextItem t, Matrix3x2 m)
    {
        using var format = new CanvasTextFormat
        {
            FontFamily = t.Face.Family, FontSize = (float)t.Size, FontWeight = new(t.Face.Weight), FontStyle = t.Face.Italic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal,
            HorizontalAlignment = t.Align switch { TextAlign.Left => CanvasHorizontalAlignment.Left, TextAlign.Right => CanvasHorizontalAlignment.Right, _ => CanvasHorizontalAlignment.Center },
            WordWrapping = t.OneLine ? CanvasWordWrapping.NoWrap : CanvasWordWrapping.Wrap, LineSpacingMode = CanvasLineSpacingMode.Uniform, LineSpacing = (float)t.Pitch, LineSpacingBaseline = (float)t.Baseline,
        };
        if (t.OneLine) (format.TrimmingGranularity, format.TrimmingSign) = (CanvasTextTrimmingGranularity.Character, CanvasTrimmingSign.Ellipsis);
        double mw = t.Margin.Left + t.Margin.Right, mh = t.Margin.Top + t.Margin.Bottom;
        using var layout = new CanvasTextLayout(device, t.Words, format, (float)Math.Max(1, t.Area.Width - mw), 0);
        // The block is the words and the margin around them. It gets smaller as one piece.
        double wide = t.Area.Width, high = Math.Max(1, layout.LineCount) * t.Pitch + mh, fit = t.Shrink ? Math.Min(1, t.Area.Height / high) : 1;
        bool over = !t.Shrink && high > t.Area.Height;
        double left = t.Area.X + wide * (1 - fit) * (t.Align == TextAlign.Left && t.VAlign == TextVAlign.Top && t.Margin != default ? 0 : 0.5);
        double top = t.Area.Y + (over && t.Cut ? TextVAlign.Top : t.VAlign) switch { TextVAlign.Top => 0, TextVAlign.Bottom => t.Area.Height - high * fit, _ => (t.Area.Height - high * fit) / 2 };
        ds.Transform = Matrix3x2.CreateScale((float)fit) * Matrix3x2.CreateTranslation((float)left, (float)top) * m;
        if (t.Plate.A > 0)
        {
            var bounds = layout.LayoutBounds;
            Rect plate = t.PlateHugs ? new(bounds.X, 0, bounds.Width + mw, high) : new(0, 0, wide, high);
            ds.FillRoundedRectangle(plate, (float)t.PlateRadius, (float)t.PlateRadius, t.Plate);
        }
        if (t.Words.Length == 0) return;
        float x = (float)t.Margin.Left, y = (float)t.Margin.Top;
        using (over && t.Cut ? ds.CreateLayer(1, new Rect(0, 0, wide, t.Area.Height)) : null)
        {
            if (t.Shadow.A > 0) ds.DrawTextLayout(layout, x + (float)t.ShadowX, y + (float)t.ShadowY, t.Shadow);
            if (t.Outline > 0) foreach (var (dx, dy) in Around) ds.DrawTextLayout(layout, x + (float)(dx * t.Outline), y + (float)(dy * t.Outline), t.OutlineColor);
            ds.DrawTextLayout(layout, x, y, t.Color);
        }
    }

    // ---- Items that move ----

    void Draw(CanvasDrawingSession ds, Part p, float opacity, double time)
    {
        if (p.Still is not null) { ds.DrawImage(p.Still, p.X, p.Y, p.Still.Bounds, opacity, CanvasImageInterpolation.NearestNeighbor); return; }
        Rect Pixels(Rect a) => new(_place.X + a.X * _place.ScaleX, _place.Y + a.Y * _place.ScaleY, a.Width * _place.ScaleX, a.Height * _place.ScaleY);
        if (p.Moving is ShaderItem s && p.Shader is { } effect)
        {
            var area = Pixels(s.Area);
            // The shaders draw soft light, so more than 1080 lines cost time on the graphics card and show nothing more.
            double k = Math.Min(1, 1080 / area.Height);
            int w = Math.Max(1, (int)Math.Round(area.Width * k)), h = Math.Max(1, (int)Math.Round(area.Height * k));
            if (p.ShaderPicture is null)
            {
                p.ShaderPicture = Target(w, h);
                effect.Properties["size"] = new Vector2(w, h);
                effect.Properties["colorA"] = Tone(s.A);
                effect.Properties["colorB"] = Tone(s.B);
                effect.Properties["intensity"] = 0.6f;
            }
            effect.Properties["time"] = (float)time;
            var all = new Rect(0, 0, w, h);
            using (var into = p.ShaderPicture.CreateDrawingSession()) into.DrawImage(effect, all, all);
            ds.DrawImage(p.ShaderPicture, area, all, opacity, CanvasImageInterpolation.Linear);
        }
        else if (p.Moving is VideoItem v)
        {
            var area = Pixels(v.Area);
            double radius = v.Radius * _place.ScaleX;
            if (p.Video is null && VideoDeck.HasFrame(v.Video)) p.Video = VideoDeck.Open(v.Video, device);
            if (p.Video?.At(time) is { } frame) Image(ds, frame, area, v.Scale, radius, opacity);
            else if (v.Still.Length > 0 && Find(v.Still, v.Area, v.Scale) is { Load: { IsCompletedSuccessfully: true, Result: { } still } }) Image(ds, still, area, v.Scale, radius, opacity);
            else
                using (ds.CreateLayer(opacity)) Box(ds, new(area, v.Paint, radius));
        }
    }

    static Vector4 Tone(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f, 1);

    // ---- Pictures ----

    sealed record Loading(Task<CanvasBitmap?> Load);

    /// <summary>The picture of a file for an area. It loads on another thread, in the size that this output needs.</summary>
    Loading Find(string file, Rect area, PictureScale scale)
    {
        var key = (file, (int)Math.Ceiling(area.Width * _place.ScaleX), (int)Math.Ceiling(area.Height * _place.ScaleY), scale);
        if (!_pictures.TryGetValue(key, out var p)) _pictures[key] = p = new(Task.Run(() => Load(key.file, key.Item2, key.Item3, scale)));
        return p;
    }

    async Task<CanvasBitmap?> Load(string file, int w, int h, PictureScale scale)
    {
        try
        {
            using var stream = await (await StorageFile.GetFileFromPathAsync(file)).OpenReadAsync();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            // An image that lies on its side has its two lengths the other way round until it is turned.
            double iw = decoder.OrientedPixelWidth, ih = decoder.OrientedPixelHeight;
            double k = Math.Min(1, scale == PictureScale.Fit ? Math.Min(w / iw, h / ih) : Math.Max(w / iw, h / ih));
            var size = new BitmapTransform { ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * k)), ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * k)), InterpolationMode = BitmapInterpolationMode.Fant };
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, size, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
            bool turned = (iw > ih) != (decoder.PixelWidth > decoder.PixelHeight);
            // The decode is done before the graphics card is asked, because the frames need the device too.
            return CanvasBitmap.CreateFromBytes(device, data.DetachPixelData(), (int)(turned ? size.ScaledHeight : size.ScaledWidth), (int)(turned ? size.ScaledWidth : size.ScaledHeight), DirectXPixelFormat.B8G8R8A8UIntNormalized);
        }
        // No such file, or Windows cannot read it. The layer then shows without it, as in the previews.
        catch (Exception e) when (e is not OutOfMemoryException) { return null; }
    }

    /// <summary>Lets go of the pictures that no layer uses now.</summary>
    void Forget()
    {
        var used = new HashSet<string>();
        void Use(PlanItem i)
        {
            if (i is PictureItem p) used.Add(p.File);
            else if (i is VideoItem v) used.Add(v.Still);
            else if (i is GroupItem g) foreach (var x in g.Items) Use(x);
        }
        foreach (var c in _layers.SelectMany(l => new[] { l.Now, l.Next })) if (c is not null) foreach (var i in c.Items) Use(i);
        foreach (var key in _pictures.Keys.Where(k => !used.Contains(k.File)).ToList()) { _pictures.Remove(key, out var gone); Free(gone!); }
    }

    static void Free(Loading p) => p.Load.ContinueWith(t => t.Result?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);

    public void Dispose()
    {
        foreach (var l in _layers) l.Dispose();
        _layers.Clear();
        foreach (var p in _pictures.Values) Free(p);
        _pictures.Clear();
        _scene?.Dispose();
    }
}
