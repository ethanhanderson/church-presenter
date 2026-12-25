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
sealed partial class PlanPainter(CanvasDevice device, PictureStore? shared = null) : IDisposable
{
    /// <summary>Seconds. A picture that takes longer comes in when it is ready.</summary>
    const double LongestWait = 0.5;

    readonly List<Shown> _layers = [];
    readonly PictureStore _pictures = shared ?? new(device);
    OutputPlan? _plan;
    Place _place;
    Space _space;
    CanvasRenderTarget? _scene;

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
    /// <summary>True when the last frame had every picture of the plan.</summary>
    public bool IsReady => _layers.TrueForAll(l => l is { Next: null, Now: null or { Late: false } });

    /// <summary>Takes a plan for an output of this size in pixels.</summary>
    public void Set(OutputPlan plan, int w, int h)
    {
        var place = PlaceOf(plan, w, h);
        bool moved = place != _place;
        (_plan, _place, _space) = (plan, place, place.Whole(plan.Frame));
        var next = new List<Shown>(plan.Frame.Layers.Count);
        double now = FrameClock.Now;
        foreach (var l in plan.Frame.Layers)
        {
            var s = _layers.Find(x => x.Key == l.Key) ?? new Shown(l.Key);
            _layers.Remove(s);
            next.Add(s);
            if (moved || !ReferenceEquals((s.Next ?? s.Now)?.Items, l.Items))
            {
                s.Next?.Dispose();
                s.Next = new Content(l.Items, l.Id, now) { IsSame = moved };
            }
            s.Want = (l.Opacity, l.Fade, plan.Frame.Time);
            s.Plan = l;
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
                if (l.Opacity <= 0 || l.Now is null && l.Turn is null) continue;
                if (l.Turn is { } turn) { Mix(ds, l, turn, time); continue; }
                ds.Transform = Matrix3x2.CreateTranslation(_place.At.X, _place.At.Y);
                Draw(ds, l.Now!.Parts, (float)l.Opacity, _space, time);
                ds.Transform = Matrix3x2.Identity;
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
        /// <summary>Next can come in this frame.</summary>
        public bool Goes;
        /// <summary>The transition that brings Now, while it runs.</summary>
        public Turn? Turn;
        public PlanLayer? Plan;
        public (double Opacity, double Fade, double Since) Want;
        public double Opacity;
        /// <summary>Content that came while the layer did not show. It loads when the layer is needed.</summary>
        public (Items<PlanItem> Items, string Id)? Skipped;
        double _from, _to = -1, _start, _length;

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

        public void Dispose() { Now?.Dispose(); Next?.Dispose(); Turn?.Dispose(); }
    }

    sealed partial class Content(Items<PlanItem> items, string id, double since) : IDisposable
    {
        public readonly Items<PlanItem> Items = items;
        public readonly string Id = id;
        public readonly double Since = since;
        public List<Part> Parts = [];
        /// <summary>The same content for another size of the output.</summary>
        public bool IsSame;
        /// <summary>A picture came too late, so the textures must be made again when it is there.</summary>
        public bool Late;
        public bool Moves => Parts.Exists(p => p.Moves);
        public void Dispose() { foreach (var p in Parts) p.Dispose(); Parts = []; }
    }

    /// <summary>A transition that runs. From is what showed before, or null for nothing.</summary>
    sealed partial class Turn(Content? from, Runner runner, double start, double seconds) : IDisposable
    {
        public readonly Content? From = from;
        public readonly Runner Runner = runner;
        public CanvasRenderTarget? Old, New, Made;
        /// <summary>The content that Old and New hold, when it does not move.</summary>
        public Content? OldOf, NewOf;
        public double At(double time) => Math.Clamp((time - start) / seconds, 0, 1);
        public void Dispose() { From?.Dispose(); Runner.Dispose(); Old?.Dispose(); New?.Dispose(); Made?.Dispose(); }
    }

    /// <summary>One thing that a frame draws. Its place is in the pixels of its space.</summary>
    abstract partial class Part : IDisposable
    {
        public PlanItem? Item;
        /// <summary>It could not be drawn once, so it is left out.</summary>
        public bool IsBroken;
        public virtual bool Moves => false;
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
        public override void Dispose() { foreach (var p in parts) p.Dispose(); }
    }

    /// <summary>A picture from steps. It is made again in each frame only when a step moves.</summary>
    sealed partial class EffectPart(EffectItem effect, Space inside, List<Step> steps) : Part
    {
        public EffectItem Effect => effect;
        public Space Inside => inside;
        public List<Step> Steps => steps;
        public CanvasRenderTarget? Picture, Spare;
        public override bool Moves { get; } = steps.Exists(s => s.Parts?.Exists(p => p.Moves) == true || s.Runner?.Moves == true);
        public override void Dispose() { foreach (var s in steps) s.Dispose(); Picture?.Dispose(); Spare?.Dispose(); }
    }

    /// <summary>A step has parts or code.</summary>
    sealed partial class Step(EffectStep plan, List<Part>? parts, Runner? runner) : IDisposable
    {
        public EffectStep Plan => plan;
        public List<Part>? Parts => parts;
        public Runner? Runner => runner;
        /// <summary>What was in the area of the step before it, and what the step made.</summary>
        public CanvasRenderTarget? Below, Made;
        public void Dispose() { foreach (var p in parts ?? []) p.Dispose(); runner?.Dispose(); Below?.Dispose(); Made?.Dispose(); }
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
        readonly int _pictures;
        readonly bool _hasTime, _hasProgress;
        /// <summary>The picture changes with the time.</summary>
        public readonly bool Moves;
        public bool Reads => _pictures > 0;

        /// <param name="box">The object in the picture, from 0 to 1.</param>
        /// <param name="unit">The pixels of one line of a picture that has 1080 of them.</param>
        public Runner(ShaderCode.Program program, string code, ShaderValues values, int w, int h, Rect box, double unit, bool holds = false)
        {
            _effect = new PixelShaderEffect(program.Code!);
            (_pictures, Moves) = (program.Pictures, program.Moves);
            // The compiler leaves out what the code does not use, and setting that is an error.
            void Give(string name, object value) { if (_effect.Properties.ContainsKey(name)) _effect.Properties[name] = value; }
            Give("Size", new Vector2(w, h));
            Give("Unit", new Vector2((float)(unit / w), (float)(unit / h)));
            Give("Box", new Vector4((float)box.Left, (float)box.Top, (float)box.Right, (float)box.Bottom));
            Give("Hold", holds ? 1f : 0f);
            foreach (var input in ShaderCode.InputsOf(code))
            {
                var (x, y, z, a) = input.Read(values[input.Name]);
                Give(input.Name, input.Kind == InputKind.Color ? new Vector4(x, y, z, a) : x);
            }
            (_hasTime, _hasProgress) = (_effect.Properties.ContainsKey("Time"), _effect.Properties.ContainsKey("Progress"));
        }

        public void Run(CanvasRenderTarget into, CanvasBitmap? first, CanvasBitmap? second, double time, double progress)
        {
            if (_pictures > 0) _effect.Source1 = first;
            if (_pictures > 1) _effect.Source2 = second;
            if (_hasTime) _effect.Properties["Time"] = (float)time;
            if (_hasProgress) _effect.Properties["Progress"] = (float)progress;
            using var ds = into.CreateDrawingSession();
            ds.Clear(Colors.Transparent);
            ds.DrawImage(_effect, into.Bounds, into.Bounds);
        }

        public void Dispose() { (_effect.Source1, _effect.Source2) = (null, null); _effect.Dispose(); }
    }

    void Advance(double time)
    {
        bool changed = false;
        foreach (var l in _layers)
            if (l.Next is { } next && (l.Want.Opacity > 0 || l.IsNew))
                l.Goes = Prepare(next.Items) || time - next.Since > LongestWait || l.Now is null && !Waits(next.Items);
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
            else if (l.Now is null && l.Skipped is { } skipped && l.Want.Opacity > 0) { l.Next = new Content(skipped.Items, skipped.Id, time); l.Skipped = null; Moves = true; }
            else if (l.Now is { Late: true } late)
            {
                if (Prepare(late.Items)) { late.Dispose(); Make(late, false); if (l.Turn is { } t) t.NewOf = null; changed = true; } else Moves = true;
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
        bool shows = l.Opacity > 0 && old is not null, other = old?.Id != next.Id;
        var move = l.IsNew || next.IsSame ? null : l.Enters ? plan.Enter : !shows ? null : other ? plan.Enter : l.Turn is null && plan.Refresh > 0 ? PlanMove.Dissolve(plan.Refresh) : null;
        if (move is { Seconds: > 0 }) { Begin(l, shows ? old : null, move, time); if (!shows) old?.Dispose(); return; }
        // A cut also ends what runs. An edit of what comes on goes on with the transition.
        if (l.Turn is { } turn) { if (other || next.IsSame) { turn.Dispose(); l.Turn = null; } else turn.NewOf = null; }
        old?.Dispose();
    }

    void Begin(Shown l, Content? from, PlanMove move, double time)
    {
        if (move.Seconds <= 0 || Ready(move) is not { } ready) { from?.Dispose(); l.Turn?.Dispose(); l.Turn = null; return; }
        if (l.Turn is { } running)
        {
            // A change in the middle of a transition goes on from the picture that shows now.
            if (running.Made is { } picture)
            {
                from?.Dispose();
                from = new Content([], "", time) { Parts = [new StillPart(picture, 0, 0)] };
                running.Made = null;
            }
            running.Dispose();
        }
        l.Turn = new Turn(from, RunnerOf(ready.Program, ready.Move, _space), l.Start(time), move.Seconds);
    }

    /// <summary>The transition, or a dissolve while its code compiles or when it has an error. A slide never waits for that.</summary>
    static (PlanMove Move, ShaderCode.Program Program)? Ready(PlanMove move)
    {
        foreach (var m in new[] { move, PlanMove.Dissolve(move.Seconds) })
            if (ShaderCode.Compile(m.Code) is { IsCompletedSuccessfully: true, Result: { Code: not null } program }) return (m, program);
        return null;
    }

    static Runner RunnerOf(ShaderCode.Program program, PlanMove move, Space space) => new(program, move.Code, move.Values, space.W, space.H, new(0, 0, 1, 1), space.H / 1080.0);

    /// <summary>One frame of a transition.</summary>
    void Mix(CanvasDrawingSession ds, Shown l, Turn turn, double time)
    {
        Fill(ref turn.Old, ref turn.OldOf, turn.From, _space, time);
        Fill(ref turn.New, ref turn.NewOf, l.Now, _space, time);
        turn.Made ??= Target(_space.W, _space.H);
        turn.Runner.Run(turn.Made, turn.Old, turn.New, time, turn.At(time));
        ds.DrawImage(turn.Made, _place.At.X, _place.At.Y, turn.Made.Bounds, (float)l.Opacity, CanvasImageInterpolation.NearestNeighbor);
    }

    /// <summary>Draws content on a picture of its own. Content that stands still draws once.</summary>
    void Fill(ref CanvasRenderTarget? picture, ref Content? holds, Content? content, Space space, double time)
    {
        if (picture is not null && ReferenceEquals(holds, content) && content is not { Moves: true }) return;
        picture ??= Target(space.W, space.H);
        using var ds = picture.CreateDrawingSession();
        ds.Clear(Colors.Transparent);
        if (content is not null) Draw(ds, content.Parts, 1, space, time);
        holds = content;
    }

    /// <summary>Something that a layer waits for also when it shows nothing yet, because without it there is only an empty box.</summary>
    static bool Waits(Items<PlanItem> items) { foreach (var i in items.Span) if (i is VideoItem or EffectItem || i is GroupItem g && Waits(g.Items)) return true; return false; }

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
            case MixItem m: return Prepare(m.From) & Prepare(m.To) & (m.Move.Code.Length == 0 || ShaderCode.Compile(m.Move.Code).IsCompleted);
            case EffectItem e:
                bool ready = true;
                foreach (var s in e.Steps.Span) ready &= s.Content is { } content ? Prepare(content) : ShaderCode.Compile(s.Code).IsCompleted;
                return ready;
            default: return true;
        }
    }

    static bool IsStill(PlanItem i) => i is not (EffectItem or VideoItem or MixItem) && !(i is GroupItem g && g.Items.Any(x => !IsStill(x)));

    void Make(Content c, bool late)
    {
        // Before the drawing: a file that comes while the textures are made is not in them.
        c.Late = late && c.Items.Any(i => i is not VideoItem && !Prepare(i));
        c.Parts = Parts(c.Items, _space);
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
                    VideoItem v => new VideoPart(v),
                    GroupItem g => new GroupPart(g, Parts(g.Items, space)),
                    MixItem m => MixOf(m, Inside(m.Area, m.Area, space, 1080)),
                    _ => EffectOf((EffectItem)item, space),
                };
                part.Item = item;
                parts.Add(part);
            }
            catch (Exception e) when (CanSkip(item, e)) { }
        }
        Flush();
        return parts;
    }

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
        // Shaders draw soft light, so more than 1080 lines cost time on the graphics card and show nothing more. Words need them.
        var inside = Inside(e.Area, e.Inner, space, e.Steps.Any(s => s.Content is not null) ? 2160 : 1080);
        var steps = new List<Step>();
        foreach (var s in e.Steps)
        {
            if (s.Content is { } content) { steps.Add(new(s, Parts(content, inside), null)); continue; }
            // Code that is not ready, or that has an error, does nothing.
            if (ShaderCode.Compile(s.Code) is not { IsCompletedSuccessfully: true, Result: { Code: not null } program }) continue;
            var (_, _, w, h) = Pixels(s.Area, inside);
            Rect box = new((s.Box.X - s.Area.X) / s.Area.Width, (s.Box.Y - s.Area.Y) / s.Area.Height, s.Box.Width / s.Area.Width, s.Box.Height / s.Area.Height);
            steps.Add(new(s, null, new(program, s.Code, s.Values, w, h, box, inside.M.M22, s.HoldsEdge)));
        }
        return new(e, inside, steps);
    }

    MixPart MixOf(MixItem m, Space inside)
    {
        Content Side(Items<PlanItem> items) => new(items, "", 0) { Parts = Parts(items, inside) };
        return new(m, inside, Side(m.From), Side(m.To), m.Move.Seconds > 0 && Ready(m.Move) is { } ready ? RunnerOf(ready.Program, ready.Move, inside) : null);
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
            case PictureItem p: if (Find(p.File, p.Area, p.Scale) is { IsCompletedSuccessfully: true, Result: { } image }) Image(ds, image, p.Area, p.Scale, p.Radius, 1); break;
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
            case VideoPart p:
                var v = p.Video;
                var area = space.Of(v.Area);
                double radius = v.Radius * space.M.M11;
                if (p.Frames is null && VideoDeck.HasFrame(v.Video)) p.Frames = VideoDeck.Open(v.Video, device);
                if (p.Frames?.At(time) is { } frame) Image(ds, frame, area, v.Scale, radius, opacity);
                else if (v.Still.Length > 0 && Find(v.Still, v.Area, v.Scale) is { IsCompletedSuccessfully: true, Result: { } still }) Image(ds, still, area, v.Scale, radius, opacity);
                else
                    using (ds.CreateLayer(opacity)) Box(ds, new(area, v.Paint, radius));
                break;
        }
    }

    static Matrix3x2 TurnOf(Rect area, double angle) => angle == 0 ? Matrix3x2.Identity : Matrix3x2.CreateRotation((float)(angle * Math.PI / 180), new((float)(area.X + area.Width / 2), (float)(area.Y + area.Height / 2)));

    /// <summary>Puts a picture that was made for an area on it. Without a turn and in full size, each pixel goes on one pixel.</summary>
    static void Put(CanvasDrawingSession ds, CanvasRenderTarget picture, Rect area, double radius, float opacity)
    {
        Rect to = new(Math.Floor(area.X), Math.Floor(area.Y), Math.Ceiling(area.Right) - Math.Floor(area.X), Math.Ceiling(area.Bottom) - Math.Floor(area.Y));
        using var round = radius > 0 ? CanvasGeometry.CreateRoundedRectangle(ds, area, (float)radius, (float)radius) : null;
        using (round is null ? null : ds.CreateLayer(1, round))
            ds.DrawImage(picture, to, picture.Bounds, opacity, ds.Transform.M12 == 0 && picture.SizeInPixels.Height == to.Height ? CanvasImageInterpolation.NearestNeighbor : CanvasImageInterpolation.Linear);
    }

    void Draw(CanvasDrawingSession ds, EffectPart e, float opacity, Space space, double time)
    {
        if (e.Picture is null || e.Moves) Run(e, time);
        var area = space.Of(e.Effect.Area);
        var was = ds.Transform;
        ds.Transform = TurnOf(area, e.Effect.Angle) * was;
        Put(ds, e.Picture!, area, e.Effect.Radius * space.M.M11, opacity);
        ds.Transform = was;
    }

    /// <summary>Makes the picture of an effect, one step after the other.</summary>
    void Run(EffectPart e, double time)
    {
        var inside = e.Inside;
        e.Picture ??= Target(inside.W, inside.H);
        using (var ds = e.Picture.CreateDrawingSession()) ds.Clear(Colors.Transparent);
        foreach (var s in e.Steps)
        {
            float opacity = (float)s.Plan.Opacity;
            if (s.Parts is { } parts)
            {
                if (s.Plan.Blend == PictureBlend.Normal) { using var ds = e.Picture.CreateDrawingSession(); Draw(ds, parts, opacity, inside, time); continue; }
                s.Made ??= Target(inside.W, inside.H);
                using (var ds = s.Made.CreateDrawingSession()) { ds.Clear(Colors.Transparent); Draw(ds, parts, 1, inside, time); }
                Lay(e, s.Made, 0, 0, opacity, s.Plan.Blend);
                continue;
            }
            var runner = s.Runner!;
            var (x, y, w, h) = Pixels(s.Plan.Area, inside);
            bool all = x == 0 && y == 0 && w == inside.W && h == inside.H, mixes = s.Plan.Changes && opacity < 1;
            if (runner.Reads && !all || mixes)
            {
                s.Below ??= Target(w, h);
                using var ds = s.Below.CreateDrawingSession();
                ds.Clear(Colors.Transparent);
                ds.DrawImage(e.Picture, -x, -y);
            }
            s.Made ??= Target(w, h);
            runner.Run(s.Made, runner.Reads ? s.Below ?? e.Picture : null, null, time, 0);
            if (!s.Plan.Changes) Lay(e, s.Made, x, y, opacity, s.Plan.Blend);
            else if (all && !mixes) (e.Picture, s.Made) = (s.Made, e.Picture);
            else
            {
                using var ds = e.Picture.CreateDrawingSession();
                ds.Blend = CanvasBlend.Copy;
                if (!mixes) { ds.DrawImage(s.Made, x, y); continue; }
                // Part of the old picture and part of the new one. A normal draw would leave the old one below clear places.
                ds.DrawImage(s.Below!, x, y, s.Below!.Bounds, 1 - opacity);
                ds.Blend = CanvasBlend.Add;
                ds.DrawImage(s.Made, x, y, s.Made.Bounds, opacity);
            }
        }
    }

    /// <summary>Puts a picture over the picture of an effect.</summary>
    void Lay(EffectPart e, CanvasRenderTarget top, int x, int y, float opacity, PictureBlend blend)
    {
        if (blend is PictureBlend.Normal or PictureBlend.Add)
        {
            using var ds = e.Picture!.CreateDrawingSession();
            if (blend == PictureBlend.Add) ds.Blend = CanvasBlend.Add;
            ds.DrawImage(top, x, y, top.Bounds, opacity);
            return;
        }
        using var placed = new Transform2DEffect { Source = top, TransformMatrix = Matrix3x2.CreateTranslation(x, y) };
        using var weak = new OpacityEffect { Source = placed, Opacity = opacity };
        using var mixed = new BlendEffect
        {
            Background = e.Picture, Foreground = weak,
            Mode = blend switch { PictureBlend.Screen => BlendEffectMode.Screen, PictureBlend.Multiply => BlendEffectMode.Multiply, PictureBlend.Overlay => BlendEffectMode.Overlay, _ => BlendEffectMode.SoftLight },
        };
        e.Spare ??= Target(e.Inside.W, e.Inside.H);
        using (var ds = e.Spare.CreateDrawingSession()) { ds.Clear(Colors.Transparent); ds.DrawImage(mixed); }
        (e.Picture, e.Spare) = (e.Spare, e.Picture);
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
            Fill(ref m.Old, ref none, m.From, m.Inside, time);
            none = null;
            Fill(ref m.New, ref none, m.To, m.Inside, time);
            m.Made ??= Target(m.Inside.W, m.Inside.H);
            var (from, to) = back ? (m.New, m.Old) : (m.Old, m.New);
            if (m.Runner is { } runner) runner.Run(m.Made, from, to, time, progress);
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
            else if (i is EffectItem e) foreach (var x in e.Steps.SelectMany(s => s.Content ?? [])) Use(x);
            else if (i is MixItem m) foreach (var x in m.From.Concat(m.To)) Use(x);
        }
        foreach (var c in _layers.SelectMany(l => new[] { l.Now, l.Next, l.Turn?.From })) if (c is not null) foreach (var i in c.Items) Use(i);
        _pictures.Keep(used.Contains);
    }

    public void Dispose()
    {
        foreach (var l in _layers) l.Dispose();
        _layers.Clear();
        if (shared is null) _pictures.Dispose();
        _scene?.Dispose();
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
