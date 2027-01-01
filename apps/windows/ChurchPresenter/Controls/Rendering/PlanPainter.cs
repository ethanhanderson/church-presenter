using System.Diagnostics.CodeAnalysis;
using System.Numerics;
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
/// each other. What moves draws in every frame: videos, and shaders that use the time. When a layer gets something else, the old and
/// the new picture mix with the shader of the transition. Requires: one thread at a time. Ensures: a layer keeps its old picture until
/// the new one has loaded (at most <see cref="LongestWait"/>), so a change never shows an empty moment; an item that cannot be drawn
/// is left out, and the others stay; only a lost device throws.
/// </summary>
/// <param name="shared">The pictures of files that several painters of this device use. Without it the painter keeps its own.</param>
/// <param name="isPreview">The pictures are for the operator, so a video must not make the outputs late for them.</param>
/// <param name="leaves">Hears the code of each shader that the painter leaves out, because it is too slow for this graphics card.</param>
sealed partial class PlanPainter(CanvasDevice device, PictureStore? shared = null, Action<string>? leaves = null, bool isPreview = false) : IDisposable
{
    /// <summary>The output shows 10 bits of each color, so new textures have 16. What is there already keeps its 8.</summary>
    public bool IsDeep { get; set; }

    /// <summary>Something new still loads, so a layer shows what was there before.</summary>
    public bool IsLoading => _layers.Exists(l => l.Next is not null && l.Want.Opacity > 0);

    /// <summary>Seconds. A picture that takes longer comes in when it is ready.</summary>
    const double LongestWait = 0.5;

    readonly List<Shown> _layers = [];
    readonly PictureStore _pictures = shared ?? new(device);
    OutputPlan? _plan;
    Place _place;
    Space _space;
    CanvasRenderTarget? _scene;
    /// <summary>The layers so far, when one of them shows what is behind it, such as glass.</summary>
    CanvasRenderTarget? _whole;

    /// <summary>Where the picture is on the output, in pixels, and how large one unit of it is.</summary>
    readonly record struct Place(int W, int H, double X, double Y, double ScaleX, double ScaleY, Rect Frame)
    {
        /// <summary>The whole pixel of the output where the pictures of the layers start.</summary>
        public (int X, int Y) At => ((int)Math.Floor(X), (int)Math.Floor(Y));
        /// <summary>The whole picture, also what another display of a wall shows of it, because a transition works on all of it.</summary>
        public Space Whole(FramePlan f) => new(Size(X - At.X + f.Width * ScaleX), Size(Y - At.Y + f.Height * ScaleY), Matrix3x2.CreateScale((float)ScaleX, (float)ScaleY) * Matrix3x2.CreateTranslation((float)(X - At.X), (float)(Y - At.Y)));
    }

    /// <summary>A picture that is made on the graphics card: its size in pixels, and the way from the units of its items to them.</summary>
    readonly record struct Space(int W, int H, Matrix3x2 M)
    {
        public Rect Of(Rect a) => new(a.X * M.M11 + M.M31, a.Y * M.M22 + M.M32, a.Width * M.M11, a.Height * M.M22);
    }

    /// <summary>A size that every graphics card takes.</summary>
    static int Size(double pixels) => (int)Math.Clamp(Math.Ceiling(pixels - 0.01), 1, 16384);

    /// <summary>True while something moves or loads, so the next frame differs from this one.</summary>
    public bool Moves { get; private set; } = true;
    /// <summary>The time of the frame that is drawn now, for the parts that move only for a while.</summary>
    sealed class Frame { public double Time; }
    readonly Frame _now = new();
    /// <summary>True when the last frame had every picture of the plan.</summary>
    public bool IsReady => _layers.TrueForAll(l => l is { Next: null, Now: null or { Late: false }, Mask: null or { Late: false } }) && _inner.Values.All(i => i.Painter.IsReady);

    /// <summary>Takes a plan for an output of this size in pixels.</summary>
    public void Set(OutputPlan plan, int w, int h)
    {
        var place = plan.View is { } v ? PlaceOf(plan, v.W, v.H) : PlaceOf(plan, w, h);
        (_plan, _place, _space) = (plan, place, place.Whole(plan.Frame));
        var next = new List<Shown>(plan.Frame.Layers.Count);
        double now = FrameClock.Now;
        // A layer that comes into a picture that stays, such as a prop, enters. All the layers of another kind of picture show at once.
        bool stays = plan.Frame.Layers.Any(l => _layers.Exists(x => x.Key == l.Key));
        foreach (var l in plan.Frame.Layers)
        {
            var s = _layers.Find(x => x.Key == l.Key) ?? new Shown(l.Key, comes: stays);
            _layers.Remove(s);
            next.Add(s);
            (s.X, s.Y, s.Space) = RoomOf(l);
            if ((s.Next ?? s.Now) is not { } last || !ReferenceEquals(last.Items, l.Items) || last.Space != s.Space)
            {
                s.Next?.Dispose();
                s.Next = new Content(l.Items, l.Id, s.Space, now);
            }
            s.Want = (l.Opacity, l.Fade, plan.Frame.Time);
            s.Plan = l;
            if (l.Mask is null && s.Mask is not null) { s.Mask.Dispose(); (s.Mask, s.CutOf) = (null, null); Release(ref s.Cut); }
        }
        foreach (var gone in _layers) gone.Dispose();
        _layers.Clear();
        _layers.AddRange(next);
        Moves = true;
    }

    /// <summary>Where the pictures of a layer start, and their space. A layer with a place has its own pixels, so its words are sharp.</summary>
    (int X, int Y, Space Space) RoomOf(PlanLayer l)
    {
        if (l.Place is not { } place) return (0, 0, _space);
        var to = _space.Of(place);
        return ((int)Math.Round(to.X), (int)Math.Round(to.Y), new(Size(to.Width), Size(to.Height), Matrix3x2.CreateScale((float)(to.Width / l.Width), (float)(to.Height / l.Height))));
    }

    /// <summary>The pixels of the pictures of the layers, for an output of this size. A wall has the whole wall in them.</summary>
    public static (int W, int H) SizeOf(OutputPlan plan, int w, int h)
    {
        var space = PlaceOf(plan, w, h).Whole(plan.Frame);
        return (space.W, space.H);
    }

    static Place PlaceOf(OutputPlan p, int w, int h)
    {
        var f = p.Frame;
        double shape = f.FrameWidth / f.FrameHeight;
        double high = p.IsWindow ? Math.Min(h, w / shape) : h * p.Slice.High, wide = high * shape;
        double left = p.IsWindow ? (w - wide) / 2 : -p.Slice.X * h, top = p.IsWindow ? (h - high) / 2 : -p.Slice.Y * h;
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
        _now.Time = time;
        Advance(time);
        try { Paint(ds, plan, time); } finally { Tidy(); }
    }

    void Paint(CanvasDrawingSession ds, OutputPlan plan, double time)
    {
        var color = plan.Color is { } c && c != OutputColor.None ? plan.Color : null;
        var corners = plan.Corners is { IsStraight: false } ? plan.Corners : null;
        if (color is null && corners is null && plan.View is null) { ds.Clear(Colors.Black); Picture(ds, plan, time); return; }

        // The whole picture first, then moved to its corners, then the color of all that the display shows, also outside the corners.
        if (_scene is null || _scene.SizeInPixels.Width != _place.W || _scene.SizeInPixels.Height != _place.H) { _scene?.Dispose(); _scene = Target(_place.W, _place.H); }
        using (var into = _scene.CreateDrawingSession()) { into.Clear(Colors.Black); Picture(into, plan, time); }
        if (plan.View is { } v)
        {
            ds.Clear(v.Around);
            ds.DrawImage(_scene, new Rect(v.X, v.Y, v.W * v.Scale, v.H * v.Scale), _scene.Bounds, 1, v.Scale == 1 ? CanvasImageInterpolation.NearestNeighbor : CanvasImageInterpolation.Linear);
            return;
        }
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
        // A fill and a key are the layers alone. The mixer that puts them together has the background.
        var background = plan.Key == OutputKey.None ? f.Background : Colors.Black;
        ds.FillRectangle(area, background);
        // Nothing goes outside the picture, or a layer would draw on the bars.
        bool cut = area.X > 0.5 || area.Y > 0.5;
        using (cut ? ds.CreateLayer(1, area) : null)
        {
            var layers = _layers.FindAll(l => l.Opacity > 0 && (l.Now is not null || l.Turn is not null));
            ds.Transform = Matrix3x2.CreateTranslation(_place.At.X, _place.At.Y);
            if (plan.Key == OutputKey.Key)
            {
                Stack(layers, Colors.Transparent, time);
                using var white = new ColorMatrixEffect { Source = _whole, ColorMatrix = new() { M41 = 1, M42 = 1, M43 = 1, M54 = 1 } };
                ds.DrawImage(white);
            }
            else if (layers.Exists(l => l.Sees || l.Plan!.Blend != PictureBlend.Normal)) { Stack(layers, background, time); ds.DrawImage(_whole); }
            else
            {
                Release(ref _whole);
                foreach (var l in layers)
                {
                    if (l.Plan!.Mask is not null) { var alone = Alone(l, time, []); ds.DrawImage(alone, l.X, l.Y, alone.Bounds, (float)l.Opacity, CanvasImageInterpolation.NearestNeighbor); Give(alone); continue; }
                    var was = ds.Transform;
                    ds.Transform = Matrix3x2.CreateTranslation(l.X, l.Y) * was;
                    if (l.Turn is { } turn) Mix(ds, l, turn, time, [], (float)l.Opacity);
                    else
                        // An object that is partly outside the place of its layer does not show there.
                        using (l.Plan.Place is null ? null : ds.CreateLayer(1, new Rect(0, 0, l.Now!.Space.W, l.Now.Space.H))) Draw(ds, l.Now!.Parts, (float)l.Opacity, l.Now.Space, time);
                    ds.Transform = was;
                }
            }
            ds.Transform = Matrix3x2.Identity;
        }
        if (plan.IsWindow) return;
        var s = plan.Slice;
        double w = _place.W, h = _place.H;
        Fade(ds, new(0, 0, s.FadeLeft * h, h), new(0, 0), new(1, 0), plan.Curve);
        Fade(ds, new(w - s.FadeRight * h, 0, s.FadeRight * h, h), new(1, 0), new(0, 0), plan.Curve);
        // In a corner the two fades multiply, so the four displays that meet there still give the full light.
        Fade(ds, new(0, 0, w, s.FadeTop * h), new(0, 0), new(0, 1), plan.Curve);
        Fade(ds, new(0, h - s.FadeBottom * h, w, s.FadeBottom * h), new(0, 1), new(0, 0), plan.Curve);
    }

    /// <summary>Puts the layers on one picture, one after the other, so each one can read what is below it.</summary>
    void Stack(List<Shown> layers, Color background, double time)
    {
        if (_whole is null || _whole.SizeInPixels.Width != _space.W || _whole.SizeInPixels.Height != _space.H) { Release(ref _whole); _whole = Target(_space.W, _space.H); }
        using (var ds = _whole.CreateDrawingSession()) ds.Clear(background);
        foreach (var l in layers)
        {
            Behind[] below = [new(_whole!, Matrix3x2.CreateTranslation(l.X, l.Y))];
            if (l.Plan is { Place: null, Mask: null, Blend: PictureBlend.Normal })
            {
                if (l.Turn is { } turn) { Fill(l, turn, time, below); using var ds = _whole!.CreateDrawingSession(); Mix(ds, l, turn, time, below, (float)l.Opacity); continue; }
                if (l.Opacity >= 1 || !l.Now!.Sees) { Onto(_whole!, l.Now!.Parts, (float)l.Opacity, l.Now.Space, time, []); continue; }
            }
            var alone = Alone(l, time, below);
            Lay(ref _whole, alone, new(l.X, l.Y, alone.Bounds.Width, alone.Bounds.Height), (float)l.Opacity, l.Plan!.Blend);
            Give(alone);
        }
    }

    /// <summary>A layer as a picture of its own, cut by its mask, before its opacity. The caller gives the picture back.</summary>
    /// <param name="below">What is behind the layer.</param>
    CanvasRenderTarget Alone(Shown l, double time, Behind[] below)
    {
        var space = l.Turn?.Space ?? l.Now!.Space;
        if (l.Turn is { } moving) Fill(l, moving, time, below);
        var alone = Take(space.W, space.H);
        using (var ds = alone.CreateDrawingSession())
        {
            ds.Clear(Colors.Transparent);
            if (l.Turn is { } turn) Mix(ds, l, turn, time, below.Length > 0 ? below : [new(alone, Matrix3x2.Identity)], 1);
        }
        if (l.Turn is null) Onto(alone, l.Now!.Parts, 1, space, time, below);
        if (l.Plan!.Mask is not { } mask) return alone;
        var room = new Space(space.W, space.H, Matrix3x2.CreateScale(space.W / 1920f, space.H / 1080f));
        if (l.Mask is not { } now || !ReferenceEquals(now.Items, mask) || now.Space != room || now.Late && Prepare(mask))
        {
            l.Mask?.Dispose();
            Release(ref l.Cut);
            l.Mask = new Content(mask, "", room, time);
            Make(l.Mask, !Prepare(mask));
        }
        Fill(ref l.Cut, ref l.CutOf, l.Mask, room, time, []);
        Moves |= l.Mask is { Late: true } or { Moves: true };
        using (var ds = alone.CreateDrawingSession())
            ds.DrawImage(l.Cut!, Vector2.Zero, l.Cut!.Bounds, 1, CanvasImageInterpolation.NearestNeighbor, l.Plan.IsInverted ? CanvasComposite.DestinationOut : CanvasComposite.DestinationIn);
        return alone;
    }

    static void Release(ref CanvasRenderTarget? picture) { picture?.Dispose(); picture = null; }

    /// <summary>
    /// Half of the light at the middle of an overlap comes from each projector. The eye and the projector do not work in light but
    /// in a curve, so the fade follows that curve, or the overlap would be a dark band.
    /// </summary>
    /// <param name="from">The dark side of the area, as a part of its size, and "to" is the side where all of the picture shows.</param>
    void Fade(CanvasDrawingSession ds, Rect area, Vector2 from, Vector2 to, double curve)
    {
        if (area.Width <= 0 || area.Height <= 0) return;
        Vector2 At(Vector2 v) => new((float)(area.X + v.X * area.Width), (float)(area.Y + v.Y * area.Height));
        const int steps = 24;
        var stops = new CanvasGradientStop[steps + 1];
        for (int i = 0; i <= steps; i++) stops[i] = new((float)i / steps, Color.FromArgb((byte)Math.Round(255 * (1 - Math.Pow(i / (double)steps, 1 / curve))), 0, 0, 0));
        using var brush = new CanvasLinearGradientBrush(device, stops) { StartPoint = At(from), EndPoint = At(to) };
        ds.FillRectangle(area, brush);
    }

    /// <summary>One bad item, such as a font that Windows cannot read, must not take the picture off the display.</summary>
    bool CanSkip(PlanItem? item, Exception e)
    {
        if (item is null || e is OutOfMemoryException || device.IsDeviceLost(e.HResult)) return false;
        App.LogCrash($"An output cannot draw {item}", e);
        return true;
    }

    // ---- What each layer shows ----

    /// <param name="comes">The picture was there before this layer, so the layer comes on and does not start with it.</param>
    sealed partial class Shown(string key, bool comes = false) : IDisposable
    {
        public readonly string Key = key;
        /// <summary>What shows, and what comes after it as soon as it has loaded.</summary>
        public Content? Now, Next;
        /// <summary>Next can come in this frame.</summary>
        public bool Goes;
        /// <summary>The transition that brings Now, while it runs.</summary>
        public Turn? Turn;
        public PlanLayer? Plan;
        /// <summary>Where the layer starts in the picture, in pixels, and the space of what comes next on it.</summary>
        public int X, Y;
        public Space Space;
        /// <summary>What cuts the layer, and its picture.</summary>
        public Content? Mask, CutOf;
        public CanvasRenderTarget? Cut;
        public bool Sees => Now is { Sees: true } || Turn?.From is { Sees: true };
        public (double Opacity, double Fade, double Since) Want;
        public double Opacity;
        /// <summary>Content that came while the layer did not show. It loads when the layer is needed.</summary>
        public (Items<PlanItem> Items, string Id)? Skipped;
        double _from, _to = comes ? 0 : -1, _start, _length;

        /// <summary>The first plan of an output shows as it is.</summary>
        public bool IsNew => _to < 0;
        /// <summary>The layer comes on now, and its transition brings it.</summary>
        public bool Enters => !IsNew && Opacity <= 0 && Want.Opacity > 0 && Plan is { Enter: not null };
        /// <summary>When a change that comes now started, so it runs at the same time on every display. Something that had to load first starts when it is there.</summary>
        public double Start(double time) => Math.Max(Want.Since, time - 0.05);

        /// <summary>Moves the opacity to where it is at this time. Returns true while it still moves.</summary>
        public bool Fade(double time)
        {
            if (_to != Want.Opacity)
            {
                bool jumps = IsNew || Enters;
                (_from, _to, _length) = (jumps ? Want.Opacity : Opacity, Want.Opacity, Want.Fade);
                _start = Start(time);
            }
            double t = _length <= 0 ? 1 : Math.Clamp((time - _start) / _length, 0, 1);
            Opacity = _from + (_to - _from) * t;
            return t < 1;
        }

        public void Dispose() { Now?.Dispose(); Next?.Dispose(); Turn?.Dispose(); Mask?.Dispose(); Cut?.Dispose(); }
    }

    sealed partial class Content(Items<PlanItem> items, string id, Space space, double since) : IDisposable
    {
        public readonly Items<PlanItem> Items = items;
        public readonly string Id = id;
        public readonly double Since = since;
        /// <summary>The parts are for this space. Another size of the output or of the layer needs the same content again.</summary>
        public readonly Space Space = space;
        public List<Part> Parts = [];
        /// <summary>A picture came too late, so the textures must be made again when it is there.</summary>
        public bool Late;
        public bool Moves => Parts.Exists(p => p.Moves);
        /// <summary>It moved when it was drawn last, so a picture of it is not its last one.</summary>
        public bool Moved;
        public bool Sees => Parts.Exists(p => p.Sees);
        public void Dispose() { foreach (var p in Parts) p.Dispose(); Parts = []; }
    }

    /// <summary>A transition that runs. From is what showed before, or null for nothing.</summary>
    sealed partial class Turn(Content? from, Runner runner, Space space, double start, double seconds) : IDisposable
    {
        public readonly Space Space = space;
        public readonly Content? From = from;
        public readonly Runner Runner = runner;
        public CanvasRenderTarget? Old, New, Made;
        /// <summary>The pictures with their blurred sizes, for code that reads them.</summary>
        public CanvasRenderTarget? SoftOld, SoftNew;
        /// <summary>The content that Old and New hold, when it does not move.</summary>
        public Content? OldOf, NewOf;
        public double At(double time) => Math.Clamp((time - start) / seconds, 0, 1);
        public void Dispose() { From?.Dispose(); Runner.Dispose(); Old?.Dispose(); New?.Dispose(); Made?.Dispose(); SoftOld?.Dispose(); SoftNew?.Dispose(); }
    }

    /// <summary>One thing that a frame draws. Its place is in the pixels of its space.</summary>
    abstract partial class Part : IDisposable
    {
        public PlanItem? Item;
        /// <summary>It could not be drawn once, so it is left out.</summary>
        public bool IsBroken;
        public virtual bool Moves => false;
        /// <summary>It shows what is behind it, so it is ready only when that is drawn.</summary>
        public virtual bool Sees => false;
        public abstract void Dispose();
    }

    /// <summary>Items that stand still, in one texture at X and Y.</summary>
    sealed partial class StillPart(CanvasRenderTarget picture, float x, float y) : Part
    {
        public CanvasRenderTarget Picture => picture;
        public float X => x;
        public float Y => y;
        public override void Dispose() => picture.Dispose();
    }

    /// <summary>A picture in the picture, with a painter of its own. All parts with the same key and size share it, so a change goes on where the last one was.</summary>
    sealed partial class Inner(PlanPainter painter, CanvasRenderTarget picture) : IDisposable
    {
        public PlanPainter Painter => painter;
        public CanvasRenderTarget Picture => picture;
        /// <summary>The time of the frame that Picture is for.</summary>
        public double At = double.NaN;
        public int Users;
        public void Dispose() { painter.Dispose(); picture.Dispose(); }
    }
    readonly Dictionary<(string Key, int W, int H), Inner> _inner = [];

    sealed partial class FramePart(FrameItem frame, Inner inner, Action ends) : Part
    {
        public FrameItem Frame => frame;
        public Inner Inner => inner;
        public override bool Moves => inner.Painter.Moves;
        public override void Dispose() => ends();
    }

    FramePart FrameOf(FrameItem f, Space space)
    {
        var to = Whole(space.Of(f.Area));
        var key = (f.Key, Size(to.Width), Size(to.Height));
        if (!_inner.TryGetValue(key, out var inner)) _inner[key] = inner = new(new PlanPainter(device, shared, leaves, isPreview) { IsDeep = IsDeep }, Target(key.Item2, key.Item3));
        inner.Users++;
        inner.Painter.Set(new(f.Frame, new(f.Area.Width / f.Area.Height), true, 1, null, null), key.Item2, key.Item3);
        inner.At = double.NaN;
        // The new content of a layer is made before the old one goes, so the painter stays while the picture does.
        return new(f, inner, () => { if (--inner.Users == 0) { _inner.Remove(key); inner.Dispose(); } });
    }

    sealed partial class VideoPart(VideoItem video) : Part
    {
        public VideoItem Video => video;
        public VideoFrames? Frames;
        public override bool Moves => true;
        public override void Dispose() => Frames?.Dispose();
    }

    /// <summary>A group with something that moves in it.</summary>
    sealed partial class GroupPart(GroupItem group, List<Part> parts) : Part
    {
        public GroupItem Group => group;
        public List<Part> Parts => parts;
        public override bool Moves => parts.Exists(p => p.Moves);
        public override bool Sees => parts.Exists(p => p.Sees);
        public override void Dispose() { foreach (var p in parts) p.Dispose(); }
    }

    /// <summary>A part of a slide that comes and leaves. A transition that is not ready is a fade.</summary>
    sealed partial class StayPart(StayItem stay, List<Part> parts, Frame now, Func<PlanMove, Runner?> run) : Part
    {
        public Stay Stay => stay.Stay;
        public Rect Area => stay.Area;
        public List<Part> Parts => parts;
        Runner? _in, _out;
        /// <summary>The code of a transition, which is made only for a build that runs.</summary>
        public Runner? Of(bool goes) => goes ? _out ??= run(Stay.Out) : _in ??= run(Stay.In);
        public override bool Moves => Stay.Moves(now.Time) || Stay.Shows(now.Time) && parts.Exists(p => p.Moves);
        public override bool Sees => parts.Exists(p => p.Sees);
        public override void Dispose() { foreach (var p in parts) p.Dispose(); _in?.Dispose(); _out?.Dispose(); }
    }

    /// <summary>A picture from steps. It is made again in each frame only when a step moves.</summary>
    sealed partial class EffectPart(EffectItem effect, Space inside, List<Step> steps, Frame now) : Part
    {
        public EffectItem Effect => effect;
        public Space Inside => inside;
        public List<Step> Steps => steps;
        public CanvasRenderTarget? Picture;
        /// <summary>The time of the frame that Picture is for.</summary>
        public double At = double.NaN;
        public override bool Sees => effect.Sees;
        /// <summary>It moved when Picture was made.</summary>
        public bool Moved;
        public override bool Moves => steps.Exists(s => s.Parts?.Exists(p => p.Moves) == true || s.Runner?.Moves == true || s.Plan.Stay?.Moves(now.Time) == true);
        public override void Dispose() { foreach (var s in steps) s.Dispose(); Picture?.Dispose(); }
    }

    /// <summary>A step has parts or code.</summary>
    /// <param name="w">The pixels of the picture that the code makes. It can have fewer lines than its place.</param>
    sealed partial class Step(EffectStep plan, List<Part>? parts, Runner? runner, int w = 0, int h = 0) : IDisposable
    {
        public int W => w;
        public int H => h;
        public EffectStep Plan => plan;
        public List<Part>? Parts => parts;
        public Runner? Runner => runner;
        /// <summary>What the step made for the last frame, and when, for code that reads it.</summary>
        public CanvasRenderTarget? Past;
        /// <summary>The picture of a step that cuts. It stands still, so it is made once.</summary>
        public CanvasRenderTarget? Form;
        public double PastAt;
        public void Dispose() { foreach (var p in parts ?? []) p.Dispose(); runner?.Dispose(); Past?.Dispose(); Form?.Dispose(); }
    }

    sealed partial class MixPart(MixItem mix, Space inside, Content from, Content to, Runner? runner) : Part
    {
        public MixItem Mix => mix;
        public Space Inside => inside;
        public Content From => from;
        public Content To => to;
        public Runner? Runner => runner;
        public CanvasRenderTarget? Old, New, Made;
        public override bool Moves => mix.Progress is null;
        public override void Dispose() { from.Dispose(); to.Dispose(); runner?.Dispose(); Old?.Dispose(); New?.Dispose(); Made?.Dispose(); }
    }

    /// <summary>Shader code with its values, ready to run on this device.</summary>
    sealed partial class Runner : IDisposable
    {
        readonly PixelShaderEffect _effect;
        readonly ShaderCode.Program _program;
        readonly bool _hasTime, _hasProgress, _hasPassed;
        /// <summary>The numbers that change by themselves.</summary>
        readonly List<(ShaderInput Input, Follow Follow)> _follows = [];
        /// <summary>The picture changes with the time.</summary>
        public readonly bool Moves;
        /// <summary>The code that changes the picture before it is blurred.</summary>
        public Runner? First { get; }
        public bool Has(ShaderCode.Reads picture) => _program.Has(picture);
        /// <summary>The code before the blur mixes the two pictures of a transition, so the blurred picture is new in each frame.</summary>
        public bool Mixes => First is { } f && (f._hasProgress || f.Has(ShaderCode.Reads.Second));
        /// <summary>It reads the picture itself, or a blurred one of it.</summary>
        public bool Reads => Has(ShaderCode.Reads.Picture) || Has(ShaderCode.Reads.Soft);

        /// <param name="box">The object in the picture, from 0 to 1.</param>
        /// <param name="unit">The pixels of one line of a picture that has 1080 of them.</param>
        public Runner(ShaderCode.Program program, string code, ShaderValues values, int w, int h, Rect box, double unit, bool holds = false, StepShape? shape = null)
        {
            _effect = new PixelShaderEffect(program.Code!);
            (_program, Moves) = (program, program.Moves);
            if (program.First is { } first) First = new(first, code, values, w, h, box, unit, holds, shape);
            // The compiler leaves out what the code does not use, and setting that is an error.
            void Give(string name, object value) { if (_effect.Properties.ContainsKey(name)) _effect.Properties[name] = value; }
            Give("Size", new Vector2(w, h));
            Give("Unit", new Vector2((float)(unit / w), (float)(unit / h)));
            Give("Box", new Vector4((float)box.Left, (float)box.Top, (float)box.Right, (float)box.Bottom));
            Give("Hold", holds ? 1f : 0f);
            if (shape is not null)
            {
                Give("_shape", new Vector4((int)shape.Form, shape.Points, (float)shape.Depth, (float)shape.Corner));
                Give("_angle", (float)(shape.Angle * Math.PI / 180));
            }
            Give("_level", Array.ConvertAll(SoftSizes.Of(w, h).Levels, l => new Vector4((float)l.X, (float)l.Y, (float)l.Width, (float)l.Height)));
            foreach (var input in ShaderCode.InputsOf(code))
            {
                var (x, y, z, a) = input.Read(values[input.Name]);
                Give(input.Name, input.Kind == InputKind.Color ? new Vector4(x, y, z, a) : x);
                if (input.Kind == InputKind.Number && Follow.Of(values[input.Name]) is { } follow && _effect.Properties.ContainsKey(input.Name)) _follows.Add((input, follow));
            }
            Moves |= _follows.Count > 0 || First?.Moves == true;
            (_hasTime, _hasProgress, _hasPassed) = (_effect.Properties.ContainsKey("Time"), _effect.Properties.ContainsKey("Progress"), _effect.Properties.ContainsKey("_passed"));
        }

        public void Run(CanvasRenderTarget into, Inputs inputs, double time, double progress = 0)
        {
            for (int i = 0; i < (_program.Pictures?.Count ?? 0); i++) Source(i, inputs.Of(_program.Pictures![i]));
            if (_hasPassed) _effect.Properties["_passed"] = (float)inputs.Passed;
            if (_hasTime) _effect.Properties["Time"] = (float)time;
            if (_hasProgress) _effect.Properties["Progress"] = (float)progress;
            foreach (var (input, follow) in _follows) _effect.Properties[input.Name] = (float)Math.Clamp(follow.At(time), input.Min, input.Max);
            using var ds = into.CreateDrawingSession();
            ds.Clear(Colors.Transparent);
            ds.DrawImage(_effect, into.Bounds, into.Bounds);
        }

        void Source(int i, CanvasBitmap? picture)
        {
            switch (i)
            {
                case 0: _effect.Source1 = picture; break;
                case 1: _effect.Source2 = picture; break;
                case 2: _effect.Source3 = picture; break;
                case 3: _effect.Source4 = picture; break;
                case 4: _effect.Source5 = picture; break;
            }
        }

        public void Dispose() { for (int i = 0; i < 5; i++) Source(i, null); _effect.Dispose(); First?.Dispose(); }
    }

    /// <summary>The pictures that code reads. Passed is the seconds since the frame that Past is from.</summary>
    readonly record struct Inputs(CanvasBitmap? Picture, CanvasBitmap? Second = null, CanvasBitmap? Soft = null, CanvasBitmap? SoftSecond = null, CanvasBitmap? Past = null, double Passed = 1000)
    {
        public CanvasBitmap? Of(ShaderCode.Reads r) => r switch { ShaderCode.Reads.Picture => Picture, ShaderCode.Reads.Second => Second, ShaderCode.Reads.Soft => Soft, ShaderCode.Reads.SoftSecond => SoftSecond, _ => Past };
    }

    /// <summary>Where the blurred sizes of a picture are in their one texture: the half at the top, and the smaller ones in a row below it.</summary>
    readonly record struct SoftSizes(int W, int H, Rect[] Levels)
    {
        public static SoftSizes Of(int w, int h)
        {
            const int gap = 2;
            var levels = new Rect[7];
            int right = 0, x = 0;
            for (int i = 0; i < 7; i++)
            {
                (w, h) = (Math.Max(1, (w + 1) / 2), Math.Max(1, (h + 1) / 2));
                levels[i] = i == 0 ? new(0, 0, w, h) : new(x, levels[0].Height + gap, w, h);
                if (i > 0) x += w + gap;
                right = Math.Max(right, i == 0 ? w : x);
            }
            return new(right, (int)(levels[1].Bottom), levels);
        }
    }

    // ---- Pictures for one moment ----

    readonly record struct Spare(CanvasRenderTarget Picture, bool Fine, long Used);
    /// <summary>Pictures that nobody uses now. Most steps of all effects have the same few sizes, so they share these.</summary>
    readonly List<Spare> _spare = [];
    long _frame;

    /// <summary>A picture to work with until Give. What is in it is old.</summary>
    /// <param name="fine">With 16 bits for each color, so that a soft change has no steps.</param>
    CanvasRenderTarget Take(int w, int h, bool fine = false)
    {
        int at = _spare.FindIndex(s => s.Fine == fine && s.Picture.SizeInPixels.Width == w && s.Picture.SizeInPixels.Height == h);
        if (at < 0) return Target(w, h, fine);
        var picture = _spare[at].Picture;
        _spare.RemoveAt(at);
        return picture;
    }

    void Give(CanvasRenderTarget? picture)
    {
        if (picture is not null) _spare.Add(new(picture, picture.Format == DirectXPixelFormat.R16G16B16A16Float, _frame));
    }

    /// <summary>Lets go of the pictures that the last second did not use.</summary>
    void Tidy()
    {
        _frame++;
        _spare.RemoveAll(s => { if (Moves && _frame - s.Used < 60) return false; s.Picture.Dispose(); return true; });
    }

    /// <summary>The blurred sizes of a picture. Each one comes from the one before, so all of them together cost less than one normal draw.</summary>
    /// <param name="second">The other picture of a transition, for the code that runs before the blur.</param>
    void Soften(CanvasRenderTarget into, CanvasRenderTarget picture, Runner? first, double time, CanvasRenderTarget? second = null, double progress = 0)
    {
        var levels = SoftSizes.Of((int)picture.SizeInPixels.Width, (int)picture.SizeInPixels.Height).Levels;
        var made = new CanvasRenderTarget[levels.Length];
        for (int i = 0; i < levels.Length; i++)
        {
            made[i] = Take((int)levels[i].Width, (int)levels[i].Height, true);
            if (i == 0 && first is not null) { first.Run(made[0], new(picture, second), time, progress); continue; }
            using var ds = made[i].CreateDrawingSession();
            ds.Blend = CanvasBlend.Copy;
            var last = i == 0 ? picture : made[i - 1];
            ds.DrawImage(last, new Rect(0, 0, levels[i].Width, levels[i].Height), last.Bounds, 1, CanvasImageInterpolation.Linear);
        }
        using (var ds = into.CreateDrawingSession())
        {
            ds.Clear(Colors.Transparent);
            for (int i = 0; i < levels.Length; i++) ds.DrawImage(made[i], (float)levels[i].X, (float)levels[i].Y);
        }
        foreach (var level in made) Give(level);
    }

    CanvasRenderTarget? SoftFor(Runner runner, ShaderCode.Reads which, CanvasRenderTarget picture, double time, CanvasRenderTarget? second = null, double progress = 0)
    {
        if (!runner.Has(which)) return null;
        var sizes = SoftSizes.Of((int)picture.SizeInPixels.Width, (int)picture.SizeInPixels.Height);
        var soft = Take(sizes.W, sizes.H, true);
        Soften(soft, picture, runner.First, time, second, progress);
        return soft;
    }

    void Advance(double time)
    {
        bool changed = false;
        foreach (var l in _layers)
            if (l.Next is { } next && (l.Want.Opacity > 0 || l.IsNew))
                l.Goes = Prepare(next.Items) & (l.Plan!.Mask is not { } mask || Prepare(mask)) || time - next.Since > LongestWait || l.Now is null && !Waits(next.Items);
        foreach (var l in _layers)
        {
            if (l.Turn is { } turn && turn.At(time) >= 1) { turn.Dispose(); l.Turn = null; changed = true; }
            if (l.Next is { } next)
            {
                if (l.Want.Opacity <= 0 && !l.IsNew)
                {
                    // What showed goes away as it is. A layer that does not show and will not show costs nothing.
                    if (l.Opacity <= 0) { l.Now?.Dispose(); l.Turn?.Dispose(); (l.Now, l.Next, l.Turn) = (null, null, null); next.Dispose(); l.Skipped = (next.Items, next.Id); }
                }
                else
                {
                    if (l.Goes && !Holds(l, next)) { Make(next, !Prepare(next.Items)); Swap(l, next, time); changed = true; }
                    else Moves = true;
                }
            }
            else if (l.Now is null && l.Skipped is { } skipped && l.Want.Opacity > 0) { l.Next = new Content(skipped.Items, skipped.Id, l.Space, time); l.Skipped = null; Moves = true; }
            else if (l.Now is { Late: true } late)
            {
                if (Prepare(late.Items)) { var was = late.Parts; Make(late, false); foreach (var p in was) p.Dispose(); if (l.Turn is { } t) t.NewOf = null; changed = true; } else Moves = true;
            }
            else if (l.Enters && l.Now is not null) Begin(l, null, l.Plan!.Enter!, time);
            // While new content loads, the layer stays as it is, unless it must go away.
            if (l.Next is null || l.Want.Opacity < l.Opacity) Moves |= l.Fade(time);
            Moves |= l.Turn is not null || l.Opacity > 0 && l.Now is { Moves: true };
        }
        if (changed) Forget();
    }

    /// <summary>
    /// A slide and its media that change with one transition start together, or the words would leave before the picture behind them.
    /// A cut does not wait, and nothing waits longer than <see cref="LongestWait"/>.
    /// </summary>
    bool Holds(Shown l, Content next) => !l.IsNew && l.Plan is { Enter: { Seconds: > 0 } move } && _layers.Exists(o =>
        !o.Goes && o.Next is { } other && other.Since == next.Since && other.Id != o.Now?.Id && o.Want.Opacity > 0 && move.Equals(o.Plan?.Enter));

    /// <summary>Puts new content on a layer, with its transition when the layer shows something else now.</summary>
    void Swap(Shown l, Content next, double time)
    {
        var old = l.Now;
        (l.Now, l.Next) = (next, null);
        var plan = l.Plan!;
        bool shows = l.Opacity > 0 && old is not null, other = old?.Id != next.Id, resized = old is not null && old.Space != next.Space;
        var move = l.IsNew || resized ? null : l.Enters ? plan.Enter : !shows ? null : other ? plan.Enter : l.Turn is null && plan.Refresh > 0 ? PlanMove.Dissolve(plan.Refresh) : null;
        if (move is { Seconds: > 0 }) { Begin(l, shows ? old : null, move, time); if (!shows) old?.Dispose(); return; }
        // A cut also ends what runs. An edit of what comes on goes on with the transition.
        if (l.Turn is { } turn) { if (other || resized) { turn.Dispose(); l.Turn = null; } else turn.NewOf = null; }
        old?.Dispose();
    }

    void Begin(Shown l, Content? from, PlanMove move, double time)
    {
        if (move.Seconds <= 0 || Ready(move, l.Now!.Space) is not { } ready) { from?.Dispose(); l.Turn?.Dispose(); l.Turn = null; return; }
        if (l.Turn is { } running)
        {
            // A change in the middle of a transition goes on from the picture that shows now.
            if (running.Made is { } picture)
            {
                from?.Dispose();
                from = new Content([], "", l.Now.Space, time) { Parts = [new StillPart(picture, 0, 0)] };
                running.Made = null;
            }
            running.Dispose();
        }
        l.Turn = new Turn(from, RunnerOf(ready.Program, ready.Move, l.Now.Space), l.Now.Space, l.Start(time), move.Seconds);
    }

    /// <summary>The transition, or a dissolve while its code compiles, when it has an error, or when it is too slow. A slide never waits for that.</summary>
    (PlanMove Move, ShaderCode.Program Program)? Ready(PlanMove move, Space space)
    {
        foreach (var m in new[] { move, PlanMove.Dissolve(move.Seconds) }) if (Runs(m.Code, m.Values, space.W, space.H) is { } program) return (m, program);
        return null;
    }

    /// <summary>The program of a code, or null when it cannot run on a picture of this size: it is not ready, has an error, or would stop the graphics card.</summary>
    ShaderCode.Program? Runs(string code, ShaderValues values, int w, int h)
    {
        if (ShaderCode.Compile(code) is not { IsCompletedSuccessfully: true, Result: { Code: not null } program }) return null;
        var pace = ShaderSpeed.Of(code, values, w, h);
        if (pace == ShaderPace.Stops) leaves?.Invoke(code);
        return pace == ShaderPace.Runs ? program : null;
    }

    static Runner RunnerOf(ShaderCode.Program program, PlanMove move, Space space) => new(program, move.Code, move.Values, space.W, space.H, new(0, 0, 1, 1), space.H / 1080.0);

    /// <summary>One frame of a transition.</summary>
    /// <param name="below">Not empty when the picture of this frame is made already.</param>
    void Mix(CanvasDrawingSession ds, Shown l, Turn turn, double time, Behind[] below, float opacity)
    {
        if (below.Length == 0) Fill(l, turn, time, below);
        ds.DrawImage(turn.Made!, 0, 0, turn.Made!.Bounds, opacity, CanvasImageInterpolation.NearestNeighbor);
    }

    /// <summary>Makes the picture of a transition for this frame.</summary>
    void Fill(Shown l, Turn turn, double time, Behind[] below)
    {
        var space = turn.Space;
        bool old = Fill(ref turn.Old, ref turn.OldOf, turn.From, space, time, below), now = Fill(ref turn.New, ref turn.NewOf, l.Now, space, time, below);
        turn.Made ??= Target(space.W, space.H);
        Keep(ref turn.SoftOld, ShaderCode.Reads.Soft, turn.Old!, turn.New!, old);
        Keep(ref turn.SoftNew, ShaderCode.Reads.SoftSecond, turn.New!, turn.Old!, now);
        turn.Runner.Run(turn.Made, new(turn.Old, turn.New, turn.SoftOld, turn.SoftNew), time, turn.At(time));

        void Keep(ref CanvasRenderTarget? soft, ShaderCode.Reads which, CanvasRenderTarget picture, CanvasRenderTarget other, bool changed)
        {
            if (!turn.Runner.Has(which) || soft is not null && !changed && !turn.Runner.Mixes) return;
            var sizes = SoftSizes.Of(space.W, space.H);
            Soften(soft ??= Target(sizes.W, sizes.H, true), picture, turn.Runner.First, time, other, turn.At(time));
        }
    }

    /// <summary>Draws content on a picture of its own. Content that stands still draws once. Returns whether it drew.</summary>
    bool Fill(ref CanvasRenderTarget? picture, ref Content? holds, Content? content, Space space, double time, Behind[] below)
    {
        if (picture is not null && ReferenceEquals(holds, content) && content is not ({ Moves: true } or { Moved: true } or { Sees: true })) return false;
        picture ??= Target(space.W, space.H);
        using (var ds = picture.CreateDrawingSession()) ds.Clear(Colors.Transparent);
        if (content is not null) { Onto(picture, content.Parts, 1, space, time, below); content.Moved = content.Moves; }
        holds = content;
        return true;
    }

    /// <summary>Something that a layer waits for also when it shows nothing yet, because without it there is only an empty box.</summary>
    static bool Waits(Items<PlanItem> items) { foreach (var i in items.Span) if (i is VideoItem or EffectItem or FrameItem || i is GroupItem g && Waits(g.Items) || i is StayItem { Stay.IsLater: false } s && Waits(s.Items)) return true; return false; }

    /// <summary>Starts to load what these items need. Returns true when all of it is there.</summary>
    bool Prepare(Items<PlanItem> items)
    {
        bool ready = true;
        foreach (var i in items.Span) ready &= Prepare(i);
        return ready;
    }

    bool Prepare(PlanItem item)
    {
        switch (item)
        {
            case PictureItem p: return Find(p.File, p.Area, p.Scale).IsCompleted;
            case VideoItem v: return VideoDeck.HasFrame(v.Video) && (v.Still.Length == 0 || Find(v.Still, v.Area, v.Scale).IsCompleted);
            case GroupItem g: return Prepare(g.Items);
            // What waits for a click loads now, but the slide does not wait for it.
            case StayItem s: return Prepare(s.Items) & Ready(s.Stay.In) & Ready(s.Stay.Out) || s.Stay.IsLater;
            case MixItem m: return Prepare(m.From) & Prepare(m.To) & (m.Move.Code.Length == 0 || ShaderSpeed.IsReady(m.Move.Code, m.Move.Values));
            case EffectItem e:
                bool ready = true;
                foreach (var s in e.Steps.Span) ready &= s.Content is { } content ? Prepare(content) : ShaderSpeed.IsReady(s.Code, s.Values);
                return ready;
            default: return true;
        }
        static bool Ready(PlanMove m) => m.Code.Length == 0 || ShaderSpeed.IsReady(m.Code, m.Values);
    }

    static bool IsStill(PlanItem i) => i is not (EffectItem or VideoItem or MixItem or FrameItem or StayItem) && !(i is GroupItem g && g.Items.Any(x => !IsStill(x)));

    void Make(Content c, bool late)
    {
        // Before the drawing: a file that comes while the textures are made is not in them.
        c.Late = late && c.Items.Any(i => i is not VideoItem && !Prepare(i));
        c.Parts = Parts(c.Items, c.Space);
    }

    /// <summary>Makes the textures. Items that stand still and are beside each other in the order share one.</summary>
    List<Part> Parts(Items<PlanItem> items, Space space)
    {
        var parts = new List<Part>();
        var still = new List<PlanItem>();
        void Flush() { if (still.Count > 0 && Texture(still, space) is { } part) parts.Add(part); still.Clear(); }
        foreach (var item in items)
        {
            if (IsStill(item)) { still.Add(item); continue; }
            Flush();
            try
            {
                Part part = item switch
                {
                    // Now, and not when it draws: the content before this one can hold the same video, and it goes away first.
                    VideoItem v => new VideoPart(v) { Frames = VideoDeck.HasFrame(v.Video) ? VideoDeck.Open(v.Video, device, isPreview) : null },
                    GroupItem g => new GroupPart(g, Parts(g.Items, space)),
                    MixItem m => MixOf(m, Inside(m.Area, m.Area, space, 1080)),
                    FrameItem f => FrameOf(f, space),
                    StayItem s => StayOf(s, space),
                    _ => EffectOf((EffectItem)item, space),
                };
                part.Item = item;
                if (item is EffectItem { Instead: { } other } && !Works((EffectPart)part)) { part.Dispose(); parts.AddRange(Parts([other], space)); continue; }
                parts.Add(part);
            }
            catch (Exception e) when (CanSkip(item, e)) { }
        }
        Flush();
        return parts;
    }

    /// <summary>Every code and every picture of an effect can draw.</summary>
    bool Works(EffectPart e) => e.Steps.Count == e.Effect.Steps.Count && e.Steps.TrueForAll(s => s.Parts is not { } parts || parts.OfType<EffectPart>().All(Works))
        && e.Effect.Steps.All(s => s.Content is not { } content || content.OfType<PictureItem>().All(p => Find(p.File, p.Area, p.Scale) is not { IsCompleted: true, Result: null }));

    /// <summary>The space for a picture that goes on an area. It has the same pixels as the space around it, but at most this many lines.</summary>
    /// <param name="inner">The units of the picture that the area shows.</param>
    static Space Inside(Rect area, Rect inner, Space space, int lines)
    {
        var to = space.Of(area);
        double x = Math.Floor(to.X), y = Math.Floor(to.Y), w = Math.Ceiling(to.Right) - x, h = Math.Ceiling(to.Bottom) - y;
        double k = Math.Min(1, Math.Min(lines / h, 8192 / w)), sx = to.Width / inner.Width, sy = to.Height / inner.Height;
        return new(Size(w * k), Size(h * k), Matrix3x2.CreateScale((float)(sx * k), (float)(sy * k)) * Matrix3x2.CreateTranslation((float)((to.X - x - inner.X * sx) * k), (float)((to.Y - y - inner.Y * sy) * k)));
    }

    EffectPart EffectOf(EffectItem e, Space space)
    {
        // Shaders draw soft light, so more than 1080 lines cost time on the graphics card and show nothing more. Words and edges need them.
        var inside = Inside(e.Area, e.Inner, space, e.IsFull ? e.Lines : 1080);
        var steps = new List<Step>();
        foreach (var s in e.Steps)
        {
            if (s.Content is { } content) { steps.Add(new(s, Parts(content, inside), null)); continue; }
            var (_, _, w, h) = Pixels(s.Area, inside);
            // Code that is not ready, that has an error or that is too slow does nothing.
            if (Runs(s.Code, s.Values, w, h) is not { } program) continue;
            double k = s.IsFull || program.Has(ShaderCode.Reads.Picture) || program.Has(ShaderCode.Reads.Soft) ? 1 : Math.Min(1, 1080.0 / h);
            (w, h) = (Size(w * k), Size(h * k));
            Rect box = new((s.Box.X - s.Area.X) / s.Area.Width, (s.Box.Y - s.Area.Y) / s.Area.Height, s.Box.Width / s.Area.Width, s.Box.Height / s.Area.Height);
            steps.Add(new(s, null, new(program, s.Code, s.Values, w, h, box, inside.M.M22 * k, s.HoldsEdge, s.Shape), w, h));
        }
        return new(e, inside, steps, _now);
    }

    StayPart StayOf(StayItem s, Space space)
    {
        var to = Whole(space.Of(s.Area));
        var room = new Space(Size(to.Width), Size(to.Height), space.M);
        // One unit of the picture is as many pixels as in the picture around it, or a blur would be weaker on a small thing.
        return new(s, s.Stay.IsLater ? [] : Parts(s.Items, space), _now, m => m.Seconds > 0 && Ready(m, room) is { } ready ? new Runner(ready.Program, ready.Move.Code, ready.Move.Values, room.W, room.H, new(0, 0, 1, 1), Math.Abs(space.M.M22)) : null);
    }

    MixPart MixOf(MixItem m, Space inside)
    {
        Content Side(Items<PlanItem> items) => new(items, "", inside, 0) { Parts = Parts(items, inside) };
        return new(m, inside, Side(m.From), Side(m.To), m.Move.Seconds > 0 && Ready(m.Move, inside) is { } ready ? RunnerOf(ready.Program, ready.Move, inside) : null);
    }

    static (int X, int Y, int W, int H) Pixels(Rect area, Space space)
    {
        var a = space.Of(area);
        int x = (int)Math.Floor(a.X + 0.01), y = (int)Math.Floor(a.Y + 0.01);
        return (x, y, Math.Min(8192, Size(a.Right - x)), Math.Min(8192, Size(a.Bottom - y)));
    }

    // ---- Items that stand still ----

    /// <summary>One texture, only as large as what it holds and what the picture shows of it.</summary>
    StillPart? Texture(List<PlanItem> items, Space space)
    {
        using var list = new CanvasCommandList(device);
        using (var ds = list.CreateDrawingSession())
        {
            // Colored edges on the letters are for a screen near the eye, and they do not work on a clear texture.
            ds.TextAntialiasing = CanvasTextAntialiasing.Grayscale;
            foreach (var i in items)
                try { Draw(ds, i, space.M); } catch (Exception e) when (CanSkip(i, e)) { }
        }
        var b = list.GetBounds(device);
        double left = Math.Max(0, Math.Floor(b.Left) - 1), top = Math.Max(0, Math.Floor(b.Top) - 1), right = Math.Min(space.W, Math.Ceiling(b.Right) + 1), bottom = Math.Min(space.H, Math.Ceiling(b.Bottom) + 1);
        if (!(right > left && bottom > top)) return null;
        var part = new StillPart(Target((int)(right - left), (int)(bottom - top)), (float)left, (float)top);
        using (var ds = part.Picture.CreateDrawingSession()) { ds.Clear(Colors.Transparent); ds.DrawImage(list, -part.X, -part.Y); }
        return part;
    }

    CanvasRenderTarget Target(int w, int h, bool fine = false) => new(device, w, h, 96, fine ? DirectXPixelFormat.R16G16B16A16Float : IsDeep ? DirectXPixelFormat.R16G16B16A16UIntNormalized : DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Premultiplied);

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
            case PictureItem p: if (Find(p.File, p.Area, p.Scale) is { IsCompletedSuccessfully: true, Result: { } image }) Image(ds, image, p.Area, p.Scale, p.Radius, 1, p.Flip); break;
            case GroupItem g:
                var middle = new Vector2((float)(g.Area.X + g.Area.Width / 2), (float)(g.Area.Y + g.Area.Height / 2));
                var turned = Matrix3x2.CreateRotation((float)(g.Angle * Math.PI / 180), middle) * m;
                // The layer keeps the transform that is set when it starts.
                ds.Transform = Matrix3x2.Identity;
                using (g.Opacity < 1 ? ds.CreateLayer((float)g.Opacity) : null) foreach (var i in g.Items) Draw(ds, i, turned);
                break;
        }
    }

    ICanvasBrush Brush(Ramp r, Rect area)
    {
        var stops = r.Stops.Select(s => new CanvasGradientStop((float)Math.Clamp(s.At, 0, 1), s.Color)).ToArray();
        var middle = new Vector2((float)(area.X + area.Width * r.X), (float)(area.Y + area.Height * r.Y));
        float reach = (float)Math.Max(r.Reach, 0.001);
        if (r.IsRadial) return new CanvasRadialGradientBrush(device, stops) { Center = middle, RadiusX = (float)Math.Max(area.Width / 2, 0.5) * reach, RadiusY = (float)Math.Max(area.Height / 2, 0.5) * reach };
        double a = r.Angle * Math.PI / 180, x = Math.Cos(a), y = Math.Sin(a);
        // The first and the last color are in the corners, as on a web page.
        var way = new Vector2((float)x, (float)y) * (float)(Math.Abs(area.Width * x) + Math.Abs(area.Height * y)) * reach / 2;
        return new CanvasLinearGradientBrush(device, stops) { StartPoint = middle - way, EndPoint = middle + way };
    }

    ICanvasBrush Brush(Ramp? ramp, Color color, Rect area) => ramp is null ? new CanvasSolidColorBrush(device, color) : Brush(ramp, area);

    static CanvasStrokeStyle Line(double width, (double On, double Off) dash)
    {
        var line = new CanvasStrokeStyle { LineJoin = CanvasLineJoin.Round };
        if (dash.On > 0) line.CustomDashStyle = [(float)(dash.On / width), (float)(dash.Off / width)];
        return line;
    }

    ICanvasBrush Brush(Paint p, Rect area) => p.B is { } b
        ? new CanvasLinearGradientBrush(device, p.A, b) { StartPoint = new((float)area.X, (float)area.Y), EndPoint = new((float)area.Right, (float)area.Bottom) }
        : new CanvasSolidColorBrush(device, p.A);

    void Box(CanvasDrawingSession ds, BoxItem b)
    {
        // How far the middle of the line is from the edge.
        double half = b.Border / 2, to = b.Place switch { BorderPlace.Center => 0, BorderPlace.Outside => -half, _ => half };
        var inside = to > 0 ? Inset(b.Area, b.Border) : b.Area;
        // As in XAML, the radius is the one in the middle of the border.
        float r = (float)Math.Max(0, b.Radius - Math.Max(to, 0));
        if (b.Fill.A.A > 0 || b.Fill.B is not null || b.Ramp is not null)
            using (var brush = b.Ramp is { } ramp ? Brush(ramp, inside) : Brush(b.Fill, inside)) { if (b.IsRound) ds.FillEllipse(Middle(inside), (float)inside.Width / 2, (float)inside.Height / 2, brush); else if (r > 0) ds.FillRoundedRectangle(inside, r, r, brush); else ds.FillRectangle(inside, brush); }
        if (b.Border <= 0) return;
        var line = Inset(b.Area, to);
        float lr = (float)(b.Radius > 0 ? b.Radius + Math.Max(-to, 0) : 0), wide = (float)b.Border;
        using var paint = Brush(b.BorderRamp, b.BorderColor, Inset(line, -half));
        using var style = b.Dash.On > 0 ? Line(b.Border, b.Dash) : null;
        if (b.IsRound) ds.DrawEllipse(Middle(line), (float)line.Width / 2, (float)line.Height / 2, paint, wide, style);
        else if (lr > 0) ds.DrawRoundedRectangle(line, lr, lr, paint, wide, style);
        else ds.DrawRectangle(line, paint, wide, style);
    }

    static Vector2 Middle(Rect r) => new((float)(r.X + r.Width / 2), (float)(r.Y + r.Height / 2));

    static Rect Inset(Rect r, double by) => new(r.X + by, r.Y + by, Math.Max(0, r.Width - 2 * by), Math.Max(0, r.Height - 2 * by));

    /// <summary>Puts an image in an area, in the way that the scale says.</summary>
    static void Image(CanvasDrawingSession ds, CanvasBitmap image, Rect area, PictureScale scale, double radius, float opacity, Flip flip)
    {
        if (flip != Flip.None)
        {
            var was = ds.Transform;
            ds.Transform = Matrix3x2.CreateScale((flip & Flip.Horizontal) != 0 ? -1 : 1, (flip & Flip.Vertical) != 0 ? -1 : 1, new((float)(area.X + area.Width / 2), (float)(area.Y + area.Height / 2))) * was;
            Image(ds, image, area, scale, radius, opacity, Flip.None);
            ds.Transform = was;
            return;
        }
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
        using var words = new WordsLayout(device, t);
        double wide = words.Wide;
        ds.Transform = words.Place * m;
        var block = words.Bounds;
        if (t.Plate.A > 0)
        {
            Rect plate = t.PlateHugs ? new(block.X - t.Margin.Left, 0, block.Width + t.Margin.Left + t.Margin.Right, words.High) : new(0, 0, wide, words.High);
            ds.FillRoundedRectangle(plate, (float)t.PlateRadius, (float)t.PlateRadius, t.Plate);
        }
        if (t.Words.Length == 0) return;
        using (words.IsOver && t.Cut ? ds.CreateLayer(1, new Rect(0, 0, wide, t.Area.Height)) : null)
        {
            if (t is { Shadow.A: > 0, ShadowBlur: > 0 })
            {
                using var dark = new CanvasCommandList(device);
                using (var into = dark.CreateDrawingSession())
                using (var shade = new CanvasSolidColorBrush(device, t.Shadow)) { into.TextAntialiasing = CanvasTextAntialiasing.Grayscale; words.Draw(into, t.ShadowX, t.ShadowY, shade); }
                // A designer means the whole soft edge, and the effect wants a part of it.
                using var soft = new GaussianBlurEffect { Source = dark, BlurAmount = (float)(t.ShadowBlur / 3) };
                ds.DrawImage(soft);
            }
            else if (t.Shadow.A > 0) { using var shade = new CanvasSolidColorBrush(device, t.Shadow); words.Draw(ds, t.ShadowX, t.ShadowY, shade); }
            (block.Width, block.Height) = (Math.Max(1, block.Width), Math.Max(1, block.Height));
            if (t.Outline > 0)
            {
                using var line = Brush(t.OutlineRamp, t.OutlineColor, Inset(block, -t.Outline));
                if (!t.IsHollow && t.Dash.On <= 0 && t.OutlinePlace is BorderPlace.Usual or BorderPlace.Outside)
                    foreach (var (dx, dy) in Around) words.Draw(ds, dx * t.Outline, dy * t.Outline, line);
                else Outline(ds, words, t, line);
            }
            if (t.Ramp is null && t.Color.A == 0 && !t.Marks.Any(k => k.Color is not null)) return;
            using var fill = Brush(t.Ramp, t.Color, block);
            words.Color();
            words.Draw(ds, 0, 0, fill);
        }
    }

    /// <summary>A line along the edge of the letters. A line that is only on one side of the edge is twice as wide, and the letters cut it.</summary>
    void Outline(CanvasDrawingSession ds, WordsLayout words, TextItem t, ICanvasBrush brush)
    {
        double wide = t.OutlinePlace == BorderPlace.Center ? t.Outline : 2 * t.Outline;
        using var letters = words.Letters();
        using var style = Line(wide, t.Dash);
        if (t.OutlinePlace == BorderPlace.Center || t.OutlinePlace != BorderPlace.Inside && !t.IsHollow) { ds.DrawGeometry(letters, brush, (float)wide, style); return; }
        using CanvasCommandList form = new(device), line = new(device);
        using (var into = form.CreateDrawingSession()) into.FillGeometry(letters, Colors.White);
        using (var into = line.CreateDrawingSession())
        {
            into.DrawGeometry(letters, brush, (float)wide, style);
            var b = form.GetBounds(into);
            into.DrawImage(form, new Vector2((float)b.X, (float)b.Y), b, 1, CanvasImageInterpolation.Linear, t.OutlinePlace == BorderPlace.Inside ? CanvasComposite.DestinationIn : CanvasComposite.DestinationOut);
        }
        ds.DrawImage(line);
    }

    // ---- Items that move ----

    /// <summary>A picture that is behind another one, and the way from the pixels of that other one to its own pixels.</summary>
    readonly record struct Behind(CanvasRenderTarget Picture, Matrix3x2 To);

    /// <summary>Draws parts over a picture. A part that shows what is behind it is made when the parts before it are there.</summary>
    /// <param name="below">What is behind the picture, the lowest one first.</param>
    void Onto(CanvasRenderTarget into, List<Part> parts, float opacity, Space space, double time, Behind[] below)
    {
        int from = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            if (!parts[i].Sees || parts[i].IsBroken) continue;
            Range(from, i);
            from = i;
            try { See(parts[i], space, time, [.. below, new(into, Matrix3x2.Identity)]); } catch (Exception e) when (CanSkip(parts[i].Item, e)) { parts[i].IsBroken = true; }
        }
        Range(from, parts.Count);

        void Range(int start, int end)
        {
            if (end <= start) return;
            using var ds = into.CreateDrawingSession();
            Draw(ds, start == 0 && end == parts.Count ? parts : parts.GetRange(start, end - start), opacity, space, time);
        }
    }

    /// <summary>Makes the pictures of a part that shows what is behind it.</summary>
    void See(Part part, Space space, double time, Behind[] below)
    {
        if (part is GroupPart g)
        {
            var turn = TurnOf(space.Of(g.Group.Area), g.Group.Angle);
            foreach (var p in g.Parts) if (p.Sees) See(p, space, time, From(below, turn));
        }
        else if (part is EffectPart e)
        {
            var area = space.Of(e.Effect.Area);
            var to = Whole(area);
            var way = Matrix3x2.CreateScale((float)(to.Width / e.Inside.W), (float)(to.Height / e.Inside.H)) * Matrix3x2.CreateTranslation((float)to.X, (float)to.Y) * TurnOf(area, e.Effect.Angle);
            Run(e, time, From(below, way));
        }
        else if (part is StayPart s) { foreach (var p in s.Parts) if (p.Sees) See(p, space, time, below); }
        static Behind[] From(Behind[] below, Matrix3x2 way) => Array.ConvertAll(below, b => b with { To = way * b.To });
    }

    /// <summary>Draws parts in the pixels of their space. The transform of the session says where those are.</summary>
    void Draw(CanvasDrawingSession ds, List<Part> parts, float opacity, Space space, double time)
    {
        bool one = parts.Count == 1;
        using (opacity < 1 && !one ? ds.CreateLayer(opacity) : null)
            foreach (var part in parts)
            {
                if (part.IsBroken) continue;
                try { Draw(ds, part, one ? opacity : 1, space, time); } catch (Exception e) when (CanSkip(part.Item, e)) { part.IsBroken = true; }
            }
    }

    void Draw(CanvasDrawingSession ds, Part part, float opacity, Space space, double time)
    {
        switch (part)
        {
            case StillPart s:
                bool turned = ds.Transform.M12 != 0;
                ds.DrawImage(s.Picture, s.X, s.Y, s.Picture.Bounds, opacity, turned ? CanvasImageInterpolation.Linear : CanvasImageInterpolation.NearestNeighbor);
                break;
            case GroupPart g:
                var was = ds.Transform;
                ds.Transform = TurnOf(space.Of(g.Group.Area), g.Group.Angle) * was;
                Draw(ds, g.Parts, opacity * (float)g.Group.Opacity, space, time);
                ds.Transform = was;
                break;
            case EffectPart e: Draw(ds, e, opacity * (float)e.Effect.Opacity, space, time); break;
            case MixPart m: Draw(ds, m, opacity, space, time); break;
            case StayPart s: Draw(ds, s, opacity, space, time); break;
            case FramePart f:
                if (f.Inner.At != time)
                {
                    using var into = f.Inner.Picture.CreateDrawingSession();
                    f.Inner.Painter.Paint(into, time);
                    f.Inner.At = f.Inner.Painter.Moves || !f.Inner.Painter.IsReady ? time : double.PositiveInfinity;
                }
                Put(ds, f.Inner.Picture, space.Of(f.Frame.Area), f.Frame.Radius * space.M.M11, opacity);
                break;
            case VideoPart p:
                var v = p.Video;
                var area = space.Of(v.Area);
                double radius = v.Radius * space.M.M11;
                if (p.Frames is null && VideoDeck.HasFrame(v.Video)) p.Frames = VideoDeck.Open(v.Video, device, isPreview);
                if (p.Frames?.At(time) is { } frame) Image(ds, frame, area, v.Scale, radius, opacity, v.Flip);
                else if (v.Still.Length > 0 && Find(v.Still, v.Area, v.Scale) is { IsCompletedSuccessfully: true, Result: { } still }) Image(ds, still, area, v.Scale, radius, opacity, v.Flip);
                else
                    using (ds.CreateLayer(opacity)) Box(ds, new(area, v.Paint, radius));
                break;
        }
    }

    static Matrix3x2 TurnOf(Rect area, double angle) => angle == 0 ? Matrix3x2.Identity : Matrix3x2.CreateRotation((float)(angle * Math.PI / 180), new((float)(area.X + area.Width / 2), (float)(area.Y + area.Height / 2)));

    /// <summary>Puts a picture that was made for an area on it. Without a turn and in full size, each pixel goes on one pixel.</summary>
    static void Put(CanvasDrawingSession ds, CanvasRenderTarget picture, Rect area, double radius, float opacity)
    {
        var to = Whole(area);
        using var round = radius > 0 ? CanvasGeometry.CreateRoundedRectangle(ds, area, (float)radius, (float)radius) : null;
        using (round is null ? null : ds.CreateLayer(1, round))
            ds.DrawImage(picture, to, picture.Bounds, opacity, ds.Transform.M12 == 0 && picture.SizeInPixels.Height == to.Height ? CanvasImageInterpolation.NearestNeighbor : CanvasImageInterpolation.Linear);
    }

    /// <summary>The whole pixels that an area touches.</summary>
    static Rect Whole(Rect area) => new(Math.Floor(area.X), Math.Floor(area.Y), Math.Ceiling(area.Right) - Math.Floor(area.X), Math.Ceiling(area.Bottom) - Math.Floor(area.Y));

    void Draw(CanvasDrawingSession ds, EffectPart e, float opacity, Space space, double time)
    {
        if (e.Picture is null || e.At != time && (e.Moves || e.Moved)) Run(e, time, []);
        var area = space.Of(e.Effect.Area);
        var was = ds.Transform;
        ds.Transform = TurnOf(area, e.Effect.Angle) * was;
        Put(ds, e.Picture!, area, e.Effect.Radius * space.M.M11, opacity);
        ds.Transform = was;
    }

    /// <summary>Makes the picture of an effect, one step after the other.</summary>
    /// <param name="below">What is behind the picture, for the steps that show it.</param>
    void Run(EffectPart e, double time, Behind[] below)
    {
        var inside = e.Inside;
        (e.At, e.Moved) = (time, e.Moves);
        e.Picture ??= Target(inside.W, inside.H);
        using (var ds = e.Picture.CreateDrawingSession()) ds.Clear(Colors.Transparent);
        foreach (var s in e.Steps)
        {
            float opacity = (float)(s.Plan.Opacity * (s.Plan.Stay?.Strength(time) ?? 1));
            if (opacity <= 0) continue;
            if (s.Parts is { } parts)
            {
                if (s.Plan.Cuts)
                {
                    if (s.Form is null)
                    {
                        s.Form = Target(inside.W, inside.H);
                        using (var ds = s.Form.CreateDrawingSession()) ds.Clear(Colors.Transparent);
                        Onto(s.Form, parts, 1, inside, time, []);
                    }
                    using var over = e.Picture.CreateDrawingSession();
                    over.DrawImage(s.Form, Vector2.Zero, s.Form.Bounds, 1, CanvasImageInterpolation.NearestNeighbor, CanvasComposite.DestinationIn);
                    continue;
                }
                bool sees = parts.Exists(p => p.Sees);
                if (s.Plan.Blend == PictureBlend.Normal && (opacity >= 1 || !sees)) { Onto(e.Picture, parts, opacity, inside, time, below); continue; }
                var alone = Take(inside.W, inside.H);
                using (var ds = alone.CreateDrawingSession()) ds.Clear(Colors.Transparent);
                Onto(alone, parts, 1, inside, time, sees ? [.. below, new(e.Picture, Matrix3x2.Identity)] : []);
                Lay(ref e.Picture, alone, alone.Bounds, opacity, s.Plan.Blend);
                Give(alone);
                continue;
            }
            var (x, y, w, h) = Pixels(s.Plan.Area, inside);
            bool all = x == 0 && y == 0 && w == inside.W && h == inside.H, mixes = s.Plan.Changes && opacity < 1, sees_ = s.Plan.Sees && below.Length > 0;
            CanvasRenderTarget? under = null;
            if (s.Runner!.Reads && (!all || sees_) || mixes)
            {
                under = Take(w, h);
                using var ds = under.CreateDrawingSession();
                ds.Clear(Colors.Transparent);
                if (sees_)
                    foreach (var b in below)
                    {
                        if (!Matrix3x2.Invert(b.To, out var back)) continue;
                        ds.Transform = back * Matrix3x2.CreateTranslation(-x, -y);
                        ds.DrawImage(b.Picture, 0, 0, b.Picture.Bounds, 1, back.IsIdentity ? CanvasImageInterpolation.NearestNeighbor : CanvasImageInterpolation.Linear);
                    }
                ds.Transform = Matrix3x2.Identity;
                ds.DrawImage(e.Picture, -x, -y);
            }
            var made = Make(s, under ?? e.Picture, s.W, s.H, time);
            if (!s.Plan.Changes) Lay(ref e.Picture, made, new(x, y, w, h), opacity, s.Plan.Blend);
            else if (all && !mixes && made != s.Past) { Give(e.Picture); (e.Picture, made) = (made, null); }
            else
            {
                using var ds = e.Picture.CreateDrawingSession();
                ds.Blend = CanvasBlend.Copy;
                if (!mixes) ds.DrawImage(made, x, y);
                else
                {
                    // Part of the old picture and part of the new one. A normal draw would leave the old one below clear places.
                    ds.DrawImage(under!, x, y, under!.Bounds, 1 - opacity);
                    ds.Blend = CanvasBlend.Add;
                    ds.DrawImage(made, x, y, made.Bounds, opacity);
                }
            }
            Give(under);
            if (made != s.Past) Give(made);
        }
    }

    /// <summary>Runs the code of a step. The picture that it returns belongs to the step when the code reads it in the next frame.</summary>
    CanvasRenderTarget Make(Step s, CanvasRenderTarget picture, int w, int h, double time)
    {
        var runner = s.Runner!;
        var soft = SoftFor(runner, ShaderCode.Reads.Soft, picture, time);
        bool keeps = runner.Has(ShaderCode.Reads.Past);
        var made = Take(w, h, keeps);
        if (keeps && s.Past is null)
        {
            s.Past = Target(w, h, true);
            s.PastAt = time - 1000;
            using var ds = s.Past.CreateDrawingSession();
            ds.Clear(Colors.Transparent);
        }
        runner.Run(made, new(picture, null, soft, null, s.Past, time - s.PastAt), time);
        Give(soft);
        if (!keeps) return made;
        Give(s.Past);
        (s.Past, s.PastAt) = (made, time);
        return made;
    }

    /// <summary>Puts a picture on a place of another one, and mixes them.</summary>
    void Lay([NotNull] ref CanvasRenderTarget? into, CanvasRenderTarget top, Rect to, float opacity, PictureBlend blend)
    {
        ArgumentNullException.ThrowIfNull(into);
        if (blend is PictureBlend.Normal or PictureBlend.Add)
        {
            using var ds = into.CreateDrawingSession();
            if (blend == PictureBlend.Add) ds.Blend = CanvasBlend.Add;
            ds.DrawImage(top, to, top.Bounds, opacity, CanvasImageInterpolation.Linear);
            return;
        }
        using var placed = new Transform2DEffect { Source = top, TransformMatrix = Matrix3x2.CreateScale((float)(to.Width / top.Bounds.Width), (float)(to.Height / top.Bounds.Height)) * Matrix3x2.CreateTranslation((float)to.X, (float)to.Y), BorderMode = EffectBorderMode.Hard };
        using var weak = new OpacityEffect { Source = placed, Opacity = opacity };
        using var mixed = new BlendEffect
        {
            Background = into, Foreground = weak,
            Mode = blend switch { PictureBlend.Screen => BlendEffectMode.Screen, PictureBlend.Multiply => BlendEffectMode.Multiply, PictureBlend.Overlay => BlendEffectMode.Overlay, _ => BlendEffectMode.SoftLight },
        };
        var next = Take((int)into.SizeInPixels.Width, (int)into.SizeInPixels.Height);
        using (var ds = next.CreateDrawingSession()) { ds.Clear(Colors.Transparent); ds.DrawImage(mixed); }
        Give(into);
        into = next;
    }

    /// <summary>A part of a slide: not there yet, on its way, there, or gone. It is a picture of its own only while a transition runs.</summary>
    void Draw(CanvasDrawingSession ds, StayPart s, float opacity, Space space, double time)
    {
        if (!s.Stay.Shows(time)) return;
        if (s.Stay.At(time) is not { } now) { Draw(ds, s.Parts, opacity, space, time); return; }
        if (s.Of(now.Goes) is not { } runner) { Draw(ds, s.Parts, opacity * (float)s.Stay.Strength(time), space, time); return; }
        var to = Whole(space.Of(s.Area));
        int w = Size(to.Width), h = Size(to.Height);
        CanvasRenderTarget there = Take(w, h), none = Take(w, h), made = Take(w, h);
        using (var into = none.CreateDrawingSession()) into.Clear(Colors.Transparent);
        using (var into = there.CreateDrawingSession())
        {
            into.Clear(Colors.Transparent);
            into.Transform = Matrix3x2.CreateTranslation((float)-to.X, (float)-to.Y);
            Draw(into, s.Parts, 1, space, time);
        }
        var (from, then) = now.Goes ? (there, none) : (none, there);
        var (soft, softThen) = (SoftFor(runner, ShaderCode.Reads.Soft, from, time, then, now.Progress), SoftFor(runner, ShaderCode.Reads.SoftSecond, then, time, from, now.Progress));
        runner.Run(made, new(from, then, soft, softThen), time, now.Progress);
        ds.DrawImage(made, (float)to.X, (float)to.Y, made.Bounds, opacity, ds.Transform.M12 == 0 ? CanvasImageInterpolation.NearestNeighbor : CanvasImageInterpolation.Linear);
        foreach (var p in new[] { there, none, made, soft, softThen }) Give(p);
    }

    /// <summary>Seconds that a sample stands still before its transition runs again.</summary>
    const double Rest = 0.7;

    void Draw(CanvasDrawingSession ds, MixPart m, float opacity, Space space, double time)
    {
        if (m.Made is null || m.Moves)
        {
            double seconds = m.Mix.Move.Seconds, round = seconds + Rest, at = time % (2 * round);
            // To B, and then back to A, so the end of one run is the start of the next one.
            bool back = m.Moves && at >= round;
            double progress = m.Mix.Progress ?? (seconds <= 0 ? 1 : Math.Clamp((at % round) / seconds, 0, 1));
            Content? none = null;
            Fill(ref m.Old, ref none, m.From, m.Inside, time, []);
            none = null;
            Fill(ref m.New, ref none, m.To, m.Inside, time, []);
            m.Made ??= Target(m.Inside.W, m.Inside.H);
            var (from, to) = back ? (m.New, m.Old) : (m.Old, m.New);
            if (m.Runner is { } runner)
            {
                var (soft, softTo) = (SoftFor(runner, ShaderCode.Reads.Soft, from!, time, to, progress), SoftFor(runner, ShaderCode.Reads.SoftSecond, to!, time, from, progress));
                runner.Run(m.Made, new(from, to, soft, softTo), time, progress);
                Give(soft);
                Give(softTo);
            }
            else { using var into = m.Made.CreateDrawingSession(); into.Clear(Colors.Transparent); into.DrawImage(to); }
        }
        Put(ds, m.Made, space.Of(m.Mix.Area), 0, opacity);
    }

    // ---- Pictures ----

    /// <summary>The picture of a file for an area, in the size that this output needs.</summary>
    Task<CanvasBitmap?> Find(string file, Rect area, PictureScale scale) => _pictures.Find(file, (int)Math.Ceiling(area.Width * _place.ScaleX), (int)Math.Ceiling(area.Height * _place.ScaleY), scale);

    /// <summary>Lets go of the pictures that no layer uses now.</summary>
    void Forget()
    {
        if (shared is not null) return;
        var used = new HashSet<string>();
        void Use(PlanItem i)
        {
            if (i is PictureItem p) used.Add(p.File);
            else if (i is VideoItem v) used.Add(v.Still);
            else if (i is GroupItem g) foreach (var x in g.Items) Use(x);
            else if (i is StayItem s) foreach (var x in s.Items) Use(x);
            else if (i is EffectItem e) foreach (var x in e.Steps.SelectMany(s => s.Content ?? [])) Use(x);
            else if (i is MixItem m) foreach (var x in m.From.Concat(m.To)) Use(x);
            else if (i is FrameItem f) foreach (var x in f.Frame.Layers.SelectMany(l => l.Items.Concat(l.Mask ?? Enumerable.Empty<PlanItem>()))) Use(x);
        }
        foreach (var l in _layers) if (l.Plan?.Mask is { } mask) foreach (var i in mask) Use(i);
        foreach (var c in _layers.SelectMany(l => new[] { l.Now, l.Next, l.Turn?.From })) if (c is not null) foreach (var i in c.Items) Use(i);
        _pictures.Keep(used.Contains);
    }

    public void Dispose()
    {
        foreach (var l in _layers) l.Dispose();
        _layers.Clear();
        foreach (var s in _spare) s.Picture.Dispose();
        _spare.Clear();
        if (shared is null) _pictures.Dispose();
        _scene?.Dispose();
        _whole?.Dispose();
    }
}

/// <summary>
/// The pictures of files on one graphics device, each in the size that somebody draws. They load on other threads. Requires: one
/// thread at a time.
/// </summary>
sealed partial class PictureStore(CanvasDevice device) : IDisposable
{
    readonly Dictionary<(string File, int W, int H, PictureScale Scale), Task<CanvasBitmap?>> _pictures = [];

    public int Count => _pictures.Count;

    /// <summary>The picture of a file for an area of this size in pixels, or null when Windows cannot read it.</summary>
    public Task<CanvasBitmap?> Find(string file, int w, int h, PictureScale scale)
    {
        if (!_pictures.TryGetValue((file, w, h, scale), out var p)) _pictures[(file, w, h, scale)] = p = Task.Run(() => Load(file, w, h, scale));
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
        // No such file, or Windows cannot read it. The layer then shows without it.
        catch (Exception e) when (e is not OutOfMemoryException) { return null; }
    }

    /// <summary>Lets go of the files that are not in use.</summary>
    public void Keep(Func<string, bool> used)
    {
        foreach (var key in _pictures.Keys.Where(k => !used(k.File)).ToList()) { _pictures.Remove(key, out var gone); Free(gone!); }
    }

    static void Free(Task<CanvasBitmap?> p) => p.ContinueWith(t => t.Result?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);

    public void Dispose() => Keep(_ => false);
}
