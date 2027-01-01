using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using static ChurchPresenter.Data.ShaderCatalog;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Makes the plan of one screen from a snapshot, and the plans of slides, props and layouts for the small pictures in the app. These
/// are the only rules for how something looks. Requires: the thread of the live state. Ensures: a layer that did not change has the
/// same Items object as in the plan before.
/// </summary>
/// <param name="metrics">Measures a font; see <see cref="XamlFonts"/>.</param>
/// <param name="video">The number of the video that plays on a layer, or 0; see <see cref="VideoDeck"/>.</param>
/// <param name="clip">The number of the video of a media item that an object shows, or 0. Without it an object shows the still.</param>
/// <param name="dim">True for a layer that a preview shows weaker, because a click would clear it. An output never has this.</param>
/// <param name="inside">The screens that show this picture in an object, so none of them comes again in it.</param>
sealed partial class PlanBuilder(Func<FontFace, FontMetrics> metrics, Func<string, int> video, Func<string, bool>? dim = null, Func<string, int>? clip = null, IReadOnlyList<string>? inside = null)
{
    const double SlideWidth = 1920, SlideHeight = 1080;
    const string Display = "Segoe UI Variable Display";
    /// <summary>The seconds of a fade when nobody asked for a time. A sudden change looks like a mistake.</summary>
    internal const double QuickFade = 0.12;

    /// <summary>The room around an object that a filter can use, for a blur or a glow.</summary>
    const double FilterRoom = 100;
    /// <summary>Seconds in which new live words come into a shader that shows them.</summary>
    const double WordsFade = 0.4;

    /// <summary>A builder for a preview. While isLive says so, it shows the videos that play now, like an output; else it shows their stills.</summary>
    public static PlanBuilder ForPreview(Func<FontFace, FontMetrics> metrics, Func<bool> isLive, Func<string, int> video, Func<string, int> clip, Func<string, bool> dim) =>
        new(metrics, layer => isLive() ? video(layer) : 0, key => isLive() && dim(key), name => isLive() ? clip(name) : 0);

    FramePlan? _last;
    /// <summary>What the live parts of the words mean now. Null in a picture that is not of the live show.</summary>
    LiveText? _live;
    OutputSnapshot? _now;
    /// <summary>The key of the screen that this picture is for.</summary>
    string _key = "";
    bool _isStage;
    /// <summary>The layer whose slide the live words and the live pictures of slides are from.</summary>
    string _followed = "slide";

    /// <summary>
    /// When what is drawn now went live, on the clock of <see cref="FrameClock"/>. Numbers that follow that moment start then. Null in a
    /// picture that is not of the live show: they are at their end.
    /// </summary>
    internal double? Since { get; set; }
    readonly Dictionary<string, (string Id, bool On, double At)> _began = [];

    /// <summary>When a layer began to show this. What shows already in the first picture of a screen, such as after a cable comes back, does not start again.</summary>
    double Began(string layer, string id, bool on)
    {
        bool known = _began.TryGetValue(layer, out var was);
        double at = known && (!on || was.On && was.Id == id) ? was.At : _last is null ? -Follow.Longest : FrameClock.Now;
        _began[layer] = (id, on, at);
        return at;
    }

    /// <summary>What a screen shows in this snapshot, for a display of this shape (width divided by height).</summary>
    public FramePlan Build(OutputSnapshot o, Screen s, double shape)
    {
        (_now, _key, _isStage, Since) = (o, s.Key, s.Group == ScreenGroup.Stage, null);
        _followed = _isStage ? LiveText.LayerOf(o, key => Opacity(o, key)) : "slide";
        _live = LiveText.Of(o, _followed, _isStage ? Opacity(o, _followed) : o.Layer("slide").On ? 1 : 0);
        var blank = Blank(s, shape);
        return Keep(blank with { Layers = s.Group == ScreenGroup.Stage ? Stage(o, s, blank.Width, blank.Height) : Audience(o, s, blank.Width, blank.Height), Time = FrameClock.Now });
    }

    /// <summary>The frame of a screen with no layers, for a display of this shape.</summary>
    public static FramePlan Blank(Screen s, double shape)
    {
        var (fw, fh) = FrameOf(shape);
        var (w, h) = s.Arrangement.Fit == PictureFit.Fill ? (fw, fh) : (SlideWidth, SlideHeight);
        return new(w, h, fw, fh, s.Arrangement.Fit, s.Group == ScreenGroup.Stage ? Colors.Black : Ui.ParseColor(s.Background), [], 0);
    }

    /// <summary>A test pattern in place of the show.</summary>
    public FramePlan Build(TestPattern pattern, string screen, double shape, string size)
    {
        double w = SlideHeight * shape;
        return Keep(new(w, SlideHeight, w, SlideHeight, PictureFit.Fill, Colors.Black, [new("pattern", 1, 0, pattern.Plan(screen, w, SlideHeight, size, Words))], FrameClock.Now));
    }

    /// <summary>The smallest frame of this shape that holds a slide.</summary>
    static (double W, double H) FrameOf(double shape) => shape >= PictureSlice.Normal ? (SlideHeight * shape, SlideHeight) : (SlideWidth, SlideWidth / shape);

    FramePlan Keep(FramePlan next)
    {
        var last = _last;
        if (last is not null)
        {
            next = next with { Layers = [.. next.Layers.Select(l => last.Layers.FirstOrDefault(x => x.Key == l.Key) is { } old
                ? l with { Items = old.Items.Equals(l.Items) ? old.Items : l.Items, Mask = l.Mask is not null && l.Mask.Equals(old.Mask) ? old.Mask : l.Mask } : l)] };
            if (next with { Time = last.Time } == last) return last;
        }
        return _last = next;
    }

    // ---- Audience ----

    Items<PlanLayer> Audience(OutputSnapshot o, Screen s, double w, double h)
    {
        var live = LiveState.Current;
        var look = LookCatalog.Find(o.LookOf(s));
        var order = o.Order.Count > 0 ? o.Order : live.Layers.Select(l => l.Key).ToList();
        var layers = new List<PlanLayer>();
        for (int i = order.Count - 1; i >= 0; i--) // Bottom of the stack first.
        {
            if (live.Layers.FirstOrDefault(l => l.Key == order[i]) is not { IsVisual: true } layer) continue;
            var st = o.Layer(layer.Key);
            var (id, enter) = Change(o, layer, st);
            // A media card has no words, but it is a slide: the words before it leave with its transition, and not with a quick fade.
            bool empty = !st.On && layer.TakesSlides && o.SlideOn(layer.Key) is { IsMedia: true };
            Since = Began(layer.Key, id, st.On);
            if (layer.Kind == LayerKind.Props) { layers.AddRange(Props(o, layer, st, look, w, h)); continue; }
            Rect? place = st.Area is { } a ? new(a.X * w, a.Y * h, a.Width * w, a.Height * h) : null;
            var (lw, lh) = place is { } p ? FrameOf(p.Width / p.Height) : (w, h);
            var made = new PlanLayer(layer.Key, !look.ShowsLayer(layer.Key) ? 0 : empty ? st.Opacity : Opacity(o, layer.Key), st.Fade > 0 ? st.Fade : QuickFade, empty ? [] : Layer(o, layer, st, look, lw, lh))
            {
                Id = id, Enter = enter is null ? null : Move(enter), Refresh = enter is null || layer.TakesSlides ? 0 : WordsFade,
                Place = place, Width = place is null ? 0 : lw, Height = place is null ? 0 : lh, Blend = st.Blend,
            };
            layers.Add(Masked(made, look, layer.Key));
        }
        return [.. layers];
    }

    PlanLayer Masked(PlanLayer made, Look look, string key) =>
        look.Masks.TryGetValue(key, out var cut) && MaskCatalog.Find(cut) is { Objects.Count: > 0 } mask ? made with { Mask = Mask(mask.Objects), IsInverted = mask.Inverted } : made;

    /// <summary>Each prop is a layer of its own, so one comes and goes with its own transition while the others stand still.</summary>
    IEnumerable<PlanLayer> Props(OutputSnapshot o, Layer layer, LayerState st, Look look, double w, double h)
    {
        Rect? place = st.Area is { } a ? new(a.X * w, a.Y * h, a.Width * w, a.Height * h) : null;
        var (lw, lh) = place is { } p ? FrameOf(p.Width / p.Height) : (w, h);
        double opacity = look.ShowsLayer(layer.Key) ? Opacity(o, layer.Key) : 0;
        foreach (var on in st.Props)
        {
            if (PropCatalog.Find(on.Name) is not { } prop) continue;
            var key = $"{layer.Key} {prop.Id}";
            Since = Began(key, prop.Id.ToString(), on.IsOn && st.On);
            // A prop that leaves keeps the picture that it had, also when its video is over.
            var items = on.IsOn && st.On || _last?.Layers.FirstOrDefault(l => l.Key == key) is not { } old ? Prop(prop, look, lw, lh) : old.Items;
            yield return Masked(new(key, on.IsOn ? opacity : 0, st.Fade > 0 ? st.Fade : QuickFade, items)
            {
                Id = prop.Id.ToString(), Enter = Move(prop.Move), Refresh = WordsFade, Place = place, Width = place is null ? 0 : lw, Height = place is null ? 0 : lh, Blend = st.Blend,
            }, look, layer.Key);
        }
    }

    /// <summary>The objects of a mask. A mask with none of them cuts nothing.</summary>
    Items<PlanItem> Mask(IEnumerable<CanvasObject> objects) => Objects(objects.ToList(), Said, default, Whole);

    static (string, Transition?) Change(Slide? s) => (s?.Id.ToString() ?? "", TransitionSettings.For(s));

    /// <summary>What a layer shows, and the transition that brings it. A message or a color has none.</summary>
    static (string Id, Transition? Enter) Change(OutputSnapshot o, Layer layer, LayerState st) => layer.Kind switch
    {
        _ when layer.TakesSlides => Change(o.SlideOn(layer.Key)),
        LayerKind.Media or LayerKind.Video => (st.Cue is { } c ? c.Source.Length > 0 ? c.Source : c.Title : "", TransitionSettings.For(st.Cue, layer)),
        LayerKind.Shader => (st.Content, ShaderCatalog.Find(st.Content)?.Transition ?? TransitionSettings.For(null, layer)),
        _ => (st.Content, null),
    };

    /// <summary>The transition as the outputs need it. One that is not in the library any more is a dissolve.</summary>
    public static PlanMove Move(Transition t)
    {
        if (t.IsCut) return PlanMove.Cut;
        var found = ShaderCatalog.FindEffect(ShaderUse.Transition, t.Name);
        var move = new PlanMove((found ?? ShaderCatalog.FindEffect(ShaderUse.Transition, Transition.DissolveName))!.Code, found is null ? ShaderValues.None : t.Values ?? ShaderValues.None, t.Seconds);
        _ = ShaderSpeed.IsReady(move.Code, move.Values); // It is ready before the first use.
        return move;
    }

    double Opacity(OutputSnapshot o, string key) => o.Layer(key) is { On: true } l ? l.Opacity * (dim?.Invoke(key) == true ? 0.45 : 1) : 0;

    Items<PlanItem> Layer(OutputSnapshot o, Layer layer, LayerState st, Look look, double w, double h)
    {
        var all = new Rect(0, 0, w, h);
        switch (layer.Kind)
        {
            case LayerKind.Media:
                return [Media(layer.Key, st.Cue, all, 0)];
            case LayerKind.Slide:
                return Building(st, o.SlideOn(layer.Key), s => Slide(s, look, w, h));
            case LayerKind.Announcements:
            case LayerKind.Slides:
                // A shader of such a slide shows the words of that slide. The announcements have no short form for a lower third.
                var live = _live;
                var shown = o.SlideOn(layer.Key);
                if (live is not null) _live = live with { Words = shown?.Text ?? "", Title = shown?.Item.Title ?? "" };
                var items = Building(st, shown, s => layer.Kind == LayerKind.Slides ? Slide(s, look, w, h) : OwnSlide(s, look, w, h));
                _live = live;
                return items;
            case LayerKind.Messages when ThemeCatalog.Find(st.Theme) is { } theme:
                return Message(theme, st.Content, look, w, h);
            case LayerKind.Messages:
                return [Words(st.Content, 42, 600, Colors.White, all) with { Align = TextAlign.Left, VAlign = TextVAlign.Top, Margin = new(56, 22, 56, 22), Plate = Color.FromArgb(0xB3, 0, 0, 0) }];
            case LayerKind.Text:
                return [Words(st.Content, 48, 600, Colors.White, new(0, 0, w, Math.Max(0, h - 64))) with
                {
                    VAlign = TextVAlign.Bottom, Margin = new(40, 16, 40, 16), Plate = Color.FromArgb(0x99, 0, 0, 0), PlateRadius = 10, PlateHugs = true,
                }];
            case LayerKind.Shader:
                return Background(st.Content, all);
            case LayerKind.Color:
                return [new BoxItem(all, new(Ui.ParseColor(st.Content)))];
            case LayerKind.Video when layer.Fills:
                return [Media(layer.Key, st.Cue, all, 0)];
            case LayerKind.Video:
                var box = new Rect(w - 64 - 560, h - 64 - 315, 560, 315);
                return [Media(layer.Key, st.Cue, new(box.X + 3, box.Y + 3, box.Width - 6, box.Height - 6), 14.5), new BoxItem(box, new(Colors.Transparent), 16, 3, Color.FromArgb(0x66, 255, 255, 255))];
            default:
                return [];
        }
    }

    /// <summary>What a cue shows, with the filters that its item has now.</summary>
    PlanItem Media(string layer, LayerCue? cue, Rect area, double radius)
    {
        if (cue is { Kind: not MediaKind.Shader, Source.Length: > 0 } && MediaBin.Find(cue.Source) is { Filters.Count: > 0 } item && Filtered(item, area, () => Plain(layer, cue, area, 0)) is { } changed) return changed with { Radius = radius };
        return Plain(layer, cue, area, radius);
    }

    /// <summary>A picture with the filters of its item, or null when none of them does something.</summary>
    EffectItem? Filtered(BinItem item, Rect area, Func<PlanItem> picture) => Filters(item.Filters, area, area).Select(s => s with { HoldsEdge = true }).ToArray() is { Length: > 0 } steps
        ? new(area, area, [new EffectStep(area, [picture()], "", ShaderValues.None), .. steps]) { Lines = Math.Max(1080, item.Height) } : null;

    PlanItem Plain(string layer, LayerCue? cue, Rect area, double radius)
    {
        if (cue is { Kind: MediaKind.Shader }) return Background(cue.Source, area) is [EffectItem e] ? e with { Radius = radius } : new BoxItem(area, new(Colors.Black), radius);
        var (a, b) = Tints(cue);
        var scale = cue?.Scale switch { "Fit" => PictureScale.Fit, "Stretch" => PictureScale.Stretch, _ => PictureScale.Fill };
        // On an output an input is live, or clear while it has no picture: black would cover the camera of a video mixer. A picture that stands still says what comes here.
        if (cue is { Kind: MediaKind.Input }) return clip is null ? InputCard(cue.Title, area, radius) : clip(cue.Source) is > 0 and var live ? new VideoItem(area, live, "", new(Colors.Transparent), scale, radius) : new BoxItem(area, new(Colors.Transparent), radius);
        var still = cue is { Picture.Length: > 0 } ? Pictures.PathOf(cue.Picture) : "";
        var flip = cue is { Source.Length: > 0 } ? MediaBin.Find(cue.Source)?.Flip ?? Flip.None : Flip.None;
        if (cue is { Kind: MediaKind.Video } && video(layer) is > 0 and var n) return new VideoItem(area, n, still, new(a, b), scale, radius, flip);
        return still.Length > 0 ? new PictureItem(area, still, scale, radius, flip) : new BoxItem(area, new(a, b), radius);
    }

    /// <summary>A video input where no camera is on: in a card, in an editor and in a picture for an agent.</summary>
    GroupItem InputCard(string name, Rect area, double radius) => Card("\uE722", name, area, radius);

    /// <summary>A place for something live, in a picture that is not of the live show.</summary>
    GroupItem Card(string glyph, string name, Rect area, double radius)
    {
        double size = Math.Min(area.Height / 5, area.Width / 6), middle = area.Y + area.Height / 2;
        return new(area, 0, 1,
        [
            new BoxItem(area, new(Rgb(0x1C1C20)), radius),
            Words(glyph, size, 400, Rgb(0x5C5C66), new(area.X, middle - size * 1.2, area.Width, size * 1.2), "Segoe Fluent Icons") with { OneLine = true },
            Words(name, size * 0.45, 400, Rgb(0x8C8C96), new(area.X, middle + size * 0.1, area.Width, size * 0.8)) with { OneLine = true, Margin = new(size * 0.2, 0, size * 0.2, 0) },
        ]);
    }

    /// <summary>The two colors of a cue that has no picture.</summary>
    static (Color A, Color B) Tints(LayerCue? cue) => cue is { Kind: MediaKind.Video, TintA: null } ? (Rgb(0x1d2b53), Rgb(0x3b1f4f)) : (cue?.TintA ?? Rgb(0x4a2a14), cue?.TintB ?? Rgb(0x21152b));

    // ---- Shaders ----

    /// <summary>A shader of the library on an area. The layers keep their shape, and a layer that covers the picture covers the area.</summary>
    /// <param name="values">What the object that shows it sets for its inputs.</param>
    Items<PlanItem> Background(string name, Rect area, ShaderValues? values = null, int depth = 0) =>
        ShaderCatalog.Find(name) is { } s && depth < 4 && area is { Width: > 0, Height: > 0 } ? [Background(s, area, values, depth)] : [];

    /// <param name="filters">What to show in place of the filters that the shader has.</param>
    EffectItem Background(Shader s, Rect area, ShaderValues? values = null, int depth = 0, IReadOnlyList<FilterUse>? filters = null)
    {
        double k = Math.Min(area.Width / SlideWidth, area.Height / SlideHeight), w = area.Width / k, h = area.Height / k;
        var inner = new Rect((SlideWidth - w) / 2, (SlideHeight - h) / 2, w, h);
        return new(area, inner, [.. Steps(s.Layers, Said, new(0, 0, inner, values, depth + 1)), .. Filters(filters ?? s.Filters, inner, inner).Select(f => f with { HoldsEdge = true })]);
    }

    /// <summary>The words of an object as the screen shows them, with the live parts in them. A picture that is not of the live show has samples.</summary>
    /// <summary>The object whose words a user types now. A live part shows as its name then, so the cursor is where the letters are.</summary>
    internal CanvasObject? Typing { get; set; }

    internal string Said(CanvasObject o) => ReferenceEquals(o, Typing) ? o.ShowCase(o.Text) : o.ShowCase((_live ?? LiveText.Sample).In(o.PreviewText ?? o.Text));

    /// <summary>The rule of the object lets it show now. A picture that is not of the live show has every object.</summary>
    bool Shows(CanvasObject o) => o.Show != ShowRule.Never && (_live is not { } live || o.Show switch
    {
        ShowRule.HasWords => o.Kind == CanvasKind.Live ? LiveParts.ScreenOf(o.Source) is not null || (o.Source == LiveParts.NextSlide ? live.Then : live.Now) is not null : live.Says(o.Text),
        ShowRule.TimerRuns => LiveState.Current.Timers.Any(t => t.IsRunning && (o.ShowFor.Length == 0 || t.Name == o.ShowFor)),
        ShowRule.Captures => LiveState.Current.CaptureRuns.Any(r => r.IsRunning && (o.ShowFor.Length == 0 || r.Preset.Name == o.ShowFor)),
        _ => true,
    });

    /// <summary>How the objects of a slide or a shader stand on the picture.</summary>
    /// <param name="All">What an object that covers the whole picture covers; null when it keeps its own size.</param>
    /// <param name="Values">The values for the inputs of the code layers, from the object that shows them.</param>
    readonly record struct Room(double Dx, double Dy, Rect? All = null, ShaderValues? Values = null, int Depth = 0)
    {
        /// <summary>The boxes get wider and higher with the picture; null when they keep their size.</summary>
        public (double X, double Y)? Stretch { get; init; }
        /// <summary>How much larger the picture is than a slide, and the side of an object that holds to none.</summary>
        public (double W, double H, HoldTo X, HoldTo Y) More { get; init; }
        /// <summary>Where the objects are, with their stacks and sides; null when each of them is where it says.</summary>
        public ObjectLayout? Layout { get; init; }
        /// <summary>The size of the slide when it is not the normal one.</summary>
        public SlideSize? Size { get; init; }
        /// <summary>An object that covers the slide covers the picture. A picture on a slide of another size keeps its shape, because it was made for that slide.</summary>
        bool Covers(CanvasObject o, TurnedBox b) => o.Kind != CanvasKind.Text && (Size is null || o.Kind != CanvasKind.Media) && (Size ?? SlideSize.Normal).IsCoveredBy(b);
        public Rect Of(CanvasObject o)
        {
            var b = Layout?.BoxOf(o) ?? TurnedBox.Of(o);
            return Stretch is { } k ? new(b.X * k.X, b.Y * k.Y, b.W * k.X, b.H * k.Y) : All is { } all && Covers(o, b) ? all : new(b.X + Dx, b.Y + Dy, b.W, b.H);
        }
        /// <summary>What a group that makes one picture needs: the box around its objects, with room for a filter.</summary>
        public (Rect Box, Rect Wide) Around(CanvasObject group)
        {
            var room = this;
            var box = TurnedBox.Around(Layout!.Members(group).Select(o => (o.Kind == CanvasKind.Group ? room.Around(o).Box : room.Of(o)) is var r ? new TurnedBox(r.X, r.Y, r.Width, r.Height, o.Rotation) : default));
            Rect area = new(box.X, box.Y, box.W, box.H);
            return (area, Wider(area, FilterRoom));
        }
    }

    /// <summary>The rule of a group with words counts the words in it.</summary>
    bool Shows(ObjectTree tree, CanvasObject o) => o is { Kind: CanvasKind.Group, Show: ShowRule.HasWords } && _live is { } live ? tree.Leaves(o).Any(l => live.Says(l.Text)) : Shows(o);

    /// <summary>What to draw of these objects, and where it is.</summary>
    (IReadOnlyCollection<CanvasObject> Items, Room Room) Lay(IReadOnlyCollection<CanvasObject> all, Room room) =>
        room.Layout is null && ObjectLayout.Of(all, Shows, room.More.W, room.More.H, room.More.X, room.More.Y) is { } layout ? (layout.Items, room with { Layout = layout }) : (all.All(Shows) ? all : all.Where(Shows).ToList(), room);

    /// <summary>One object, or a group that makes one picture.</summary>
    PlanItem Piece(CanvasObject o, Func<CanvasObject, string> words, Room room, Func<CanvasObject, Items<PlanItem>>? extra) =>
        EventsOf(o) is { Count: > 0 } events ? Built(o, words, room, events, (lines, said) => o.Kind == CanvasKind.Group ? Group(o, words, room) : Object(o, said, room, null, lines))
        : o.Kind == CanvasKind.Group ? Group(o, words, room, extra) : Object(o, words(o), room, extra?.Invoke(o));

    /// <summary>A slide of another size than the screen ends at its own sides: what sticks out of it does not show beside it.</summary>
    static PlanItem Inside(PlanItem item, CanvasObject o, Room room)
    {
        if (room is not { Size: { } size, All: { } all }) return item;
        var at = o.Kind == CanvasKind.Group ? room.Around(o).Box : room.Of(o);
        var box = new TurnedBox(at.X, at.Y, at.Width, at.Height, o.Kind == CanvasKind.Group ? 0 : o.Rotation).Outer;
        Rect slide = new(room.Dx, room.Dy, size.W, size.H);
        return at == all || box.X >= slide.X && box.Y >= slide.Y && box.Right <= slide.Right && box.Bottom <= slide.Bottom ? item : new EffectItem(slide, slide, [new EffectStep(slide, [item], "", ShaderValues.None)]);
    }

    PlanItem Group(CanvasObject o, Func<CanvasObject, string> words, Room room, Func<CanvasObject, Items<PlanItem>>? extra = null)
    {
        var (area, wide) = room.Around(o);
        return new EffectItem(wide, wide, [new EffectStep(wide, Objects(room.Layout!.Members(o), words, room, wide, null, extra), "", ShaderValues.None), .. Filters(o, wide, area)]) { Opacity = o.Opacity };
    }

    /// <summary>
    /// The objects of a slide, bottom first. Objects that change what is below them, or that mix with it, need all of the slide as one
    /// picture. Without them each object is an item of its own, and that costs less.
    /// </summary>
    Items<PlanItem> Objects(IReadOnlyCollection<CanvasObject> all, Func<CanvasObject, string> words, Room room, Rect whole, Items<PlanItem>? behind = null, Func<CanvasObject, Items<PlanItem>>? extra = null)
    {
        (all, room) = Lay(all, room);
        if (!all.Any(NeedsBelow))
            return [.. behind ?? [], .. all.Select(o => Inside(Piece(o, words, room, extra), o, room))];
        var steps = Steps(all, words, room, extra);
        return [new EffectItem(whole, whole, behind is { Count: > 0 } ? [new EffectStep(whole, behind, "", ShaderValues.None), .. steps] : steps)];
    }

    /// <summary>
    /// A shape as a step: the code of its material, or of a plain color for a form that is not a box. The code draws the turn of the
    /// object, so glass bends a picture that stands straight.
    /// </summary>
    EffectStep Shape(CanvasObject o, Rect box)
    {
        var material = MaterialOf(o);
        double a = o.Rotation * Math.PI / 180, w = Math.Abs(box.Width * Math.Cos(a)) + Math.Abs(box.Height * Math.Sin(a)), h = Math.Abs(box.Width * Math.Sin(a)) + Math.Abs(box.Height * Math.Cos(a));
        double room = material is null ? 4 : FilterRoom;
        var values = material is null ? Plain(o.Fill, o.StrokeColor, o.StrokeWidth, 0) : o.Values.From(Since);
        return new(new(box.X + (box.Width - w) / 2 - room, box.Y + (box.Height - h) / 2 - room, w + 2 * room, h + 2 * room), null, (material ?? ShaderCatalog.PlainShape).Code, values)
        {
            Box = box, Shape = new(o.Form, o.Points, o.Depth, o.CornerRadius, o.Rotation), Sees = material is not null && ReadsBelow(material.Code), HoldsEdge = true,
        };
    }

    Items<EffectStep> Steps(IReadOnlyCollection<CanvasObject> all, Func<CanvasObject, string> words, Room room, Func<CanvasObject, Items<PlanItem>>? extra = null)
    {
        var steps = new List<EffectStep>();
        (all, room) = Lay(all, room);
        foreach (var o in all)
        {
            var area = o.Kind == CanvasKind.Group ? room.Around(o).Wide : room.Of(o);
            if (o.Kind == CanvasKind.Filter) steps.AddRange(Filters(o, area, area).Select(s => Timed(s with { HoldsEdge = true, Opacity = o.Opacity }, o)));
            else if (MaterialOf(o) is not null && !HasFilters(o) && !o.HasPaint) steps.Add(Timed(Shape(o, area) with { Opacity = o.Opacity, Blend = o.Blend }, o));
            else if (IsCode(o)) steps.Add(Timed(Code(o, area, room) with { Opacity = o.Opacity, Blend = o.Blend }, o));
            else steps.Add(new(area, [Inside(Piece(o, words, room, extra), o, room)], "", ShaderValues.None) { Blend = o.Blend });
        }
        return [.. steps];
    }

    EffectStep Code(CanvasObject o, Rect area, Room room)
    {
        var values = o.Values;
        foreach (var (name, value) in room.Values ?? ShaderValues.None) if (ShaderCode.InputsOf(o.Code).Any(i => i.Name == name)) values = values.With(name, value);
        return new(area, null, o.Code, values.From(Since));
    }

    IEnumerable<EffectStep> Filters(CanvasObject o, Rect area, Rect box) => Filters(o.Filters, area, box);
    IEnumerable<EffectStep> Filters(IEnumerable<FilterUse> filters, Rect area, Rect box) =>
        ShaderCatalog.Expand(filters).Select(f => new EffectStep(area, null, f.Filter.Code, f.Values.From(Since)) { Changes = true, Box = box });

    /// <summary>
    /// A slide on the screens of a layer set. What the slide has for these screens goes first, then the theme that the set puts on every
    /// slide, then its lower third, and then the look that the slide has on all screens.
    /// </summary>
    Items<PlanItem> Slide(Slide? slide, Look? look, double w, double h)
    {
        if (look is null || slide is not null && ScreenVersions.Has(slide.Objects, look)) return OwnSlide(slide, look, w, h);
        if (slide is not null && ThemeCatalog.For(look.Theme, slide) is { } theme) return OwnSlide(slide, look, w, h, theme);
        if (look.LowerThird && !ThemeCatalog.Exists(look.Theme))
            return [Words(slide is { IsMedia: true } ? "" : slide?.Text.Replace('\n', ' ') ?? "", 56 * (slide?.Item.TextScale ?? 1), 600, Colors.White, new(120, 0, Math.Max(1, w - 240), Math.Max(0, h - 90))) with
            {
                Align = TextAlign.Left, VAlign = TextVAlign.Bottom, Margin = new(48, 28, 48, 28), Plate = Color.FromArgb(0xCC, 0, 0, 0), PlateRadius = 12,
            }];
        return OwnSlide(slide, look, w, h);
    }

    /// <param name="theme">The theme slide that this screen puts on every slide, or null for the look of the slide itself.</param>
    Items<PlanItem> OwnSlide(Slide? slide, Look? look, double w, double h, ThemeSlide? theme = null)
    {
        if (slide is null) return [];
        return theme is null ? Sized(For(look, slide.Objects), slide, slide.Size, w, h, all => Background(slide.Shader, all)) : Sized(InTheme(slide, theme, look), slide, SlideSize.Normal, w, h);
    }

    /// <summary>
    /// The objects of a slide on a picture of this size. The slide is in the middle, as large as it can be, and what covers it covers the
    /// picture.
    /// </summary>
    /// <param name="size">The frame that the objects are on.</param>
    /// <param name="behind">Makes what is behind them on this picture.</param>
    Items<PlanItem> Sized(IReadOnlyCollection<CanvasObject> objects, Slide slide, SlideSize size, double w, double h, Func<Rect, Items<PlanItem>?>? behind = null) =>
        Sized(objects, o => WordsOf(slide, o), size, w, h, behind);

    /// <summary>A message with the style and the place of a theme slide, and with the other objects of that slide.</summary>
    Items<PlanItem> Message(ThemeSlide theme, string text, Look look, double w, double h)
    {
        var words = theme.TextBox.In(look);
        var (below, above) = theme.Layers();
        List<CanvasObject> objects = [.. below.Select(o => o.In(look)), words, .. above.Select(o => o.In(look))];
        return Sized(objects,
            o => o == words ? o.ShowCase(text) : o.ShowCase((_live ?? LiveText.Sample).In(o.PreviewText ?? o.Text, onSlide: true)), SlideSize.Normal, w, h);
    }

    Items<PlanItem> Sized(IReadOnlyCollection<CanvasObject> objects, Func<CanvasObject, string> words, SlideSize size, double w, double h, Func<Rect, Items<PlanItem>?>? behind = null)
    {
        double k = Math.Min(w / size.W, h / size.H);
        // In the units of the slide the picture is this large.
        var (pw, ph) = Math.Abs(k - 1) < 0.0001 ? (w, h) : (w / k, h / k);
        var all = new Rect(0, 0, pw, ph);
        var room = new Room((pw - size.W) / 2, (ph - size.H) / 2, all) { More = (pw - size.W, ph - size.H, HoldTo.Middle, HoldTo.Middle), Size = size.IsNormal ? null : size };
        var items = Objects(objects, words, room, all, behind?.Invoke(all));
        return pw == w && ph == h ? items : [new EffectItem(new(0, 0, w, h), all, [new EffectStep(all, items, "", ShaderValues.None)])];
    }

    /// <summary>A slide on a frame of its own size, with nothing around it.</summary>
    Items<PlanItem> Alone(Slide s) => Objects(s.Objects, o => WordsOf(s, o), new() { Size = s.Size.IsNormal ? null : s.Size }, Frame(s.Size));
    static Rect Frame(SlideSize size) => new(0, 0, size.W, size.H);

    /// <summary>
    /// The objects of a slide as they are after <see cref="ThemeCatalog.Apply"/>, without a change of the slide: the words get the style and
    /// the place of the theme slide, and its other objects take the place of those of the slide's own theme.
    /// </summary>
    List<CanvasObject> InTheme(Slide slide, ThemeSlide theme, Look? look)
    {
        _copies.Clear();
        var style = theme.TextBox.In(look);
        var words = style.Clone();
        words.Said = slide.Objects.First(o => o.IsSlideText).Said;
        (words.IsSlideText, words.Owner) = (true, slide); // After the text, because then a change of the text is an edit of the slide.
        var size = slide.Size;
        CanvasObject Copy(CanvasObject o, CanvasObject copy) { _copies[copy] = o; return copy; }
        var own = slide.Objects.Where(o => !o.FromTheme).Select(o => o.IsSlideText ? Copy(o, words) : size.IsNormal ? o : Copy(o, SlideSize.Fit(o.Clone(), size, SlideSize.Normal))).ToList();
        var (below, above) = theme.Layers();
        own.InsertRange(own.IndexOf(words) + 1, above.Select(o => o.In(look)));
        return [.. below.Select(o => o.In(look)), .. own];
    }

    /// <summary>The objects as the screens of a layer set show them.</summary>
    static IReadOnlyCollection<CanvasObject> For(Look? look, IReadOnlyCollection<CanvasObject> all) => look is not null && ScreenVersions.Has(all, look) ? all.Select(o => o.In(look)).ToList() : all;

    string WordsOf(Slide s, CanvasObject o) => s.IsMedia && o.IsSlideText ? "" : o.ShowCase((_live ?? LiveText.Sample).In(o.PreviewText ?? o.Text, onSlide: true));

    /// <summary>The picture a media object shows: the image itself, or the still of a video. Empty when the file is missing or the item is deleted.</summary>
    static string PictureOf(CanvasObject o) => SourceCatalog.Find(o.MediaFile) is { Missing: false } e ? e.Cue.Picture : "";

    /// <summary>A media item on an area: its video, its picture or its input, with the filters that it has in the bin. Null when there is nothing to show.</summary>
    PlanItem? Media(string name, Rect area, PictureScale scale, double radius, Flip flip)
    {
        var item = MediaBin.Find(name);
        var picture = SourceCatalog.Find(name) is { Missing: false } e ? e.Cue.Picture : "";
        int plays = clip?.Invoke(name) ?? 0;
        // Two flips the same way are none.
        flip ^= item?.Flip ?? Flip.None;
        PlanItem? made = plays > 0 ? new VideoItem(area, plays, picture.Length > 0 ? Pictures.PathOf(picture) : "", new(item is { Kind: MediaKind.Input } ? Colors.Transparent : Colors.Black), scale, radius, flip)
            : item is { Kind: MediaKind.Input } ? clip is null ? InputCard(item.Name, area, radius) : new BoxItem(area, new(Colors.Transparent), radius)
            : picture.Length > 0 ? new PictureItem(area, Pictures.PathOf(picture), scale, radius, flip) : null;
        // The filters of the media item come before those of the object.
        return item is { Filters.Count: > 0 } && made is VideoItem or PictureItem && Filtered(item!, area, () => made switch { VideoItem v => v with { Radius = 0 }, PictureItem p => p with { Radius = 0 }, _ => made }) is { } changed ? changed with { Radius = radius } : made;
    }

    /// <summary>The words of an object with all of their look but for the lists of fills. The outline and the shadow grow with the text size.</summary>
    internal TextItem Letters(CanvasObject o, string words, Rect area, bool over = false)
    {
        double k = o.ShownSize / 96, a = o.ShadowAngle * Math.PI / 180, d = o.Shadow ? o.ShadowDistance * k : 0, soft = o.Shadow ? o.ShadowBlur * k : 0, scale = o.ShownSize / o.FontSize;
        var made = Words(words, o.ShownSize, (ushort)o.ShownWeight, over ? Rgb(0xFF6B6B) : o.TextColor, area, o.FontFamily, o.Italic, o.FontWidth);
        var marks = MarksOf(o, words);
        // More or less room in a line goes above and below its words.
        return made with
        {
            Pitch = made.Pitch * o.LineSpacing, Baseline = made.Baseline + made.Pitch * (o.LineSpacing - 1) / 2, Spacing = o.LetterSpacing * scale, ShadowBlur = soft,
            Align = o.Align, VAlign = o.VAlign, Shrink = o.ScaleToFit, Cut = !o.ScaleToFit, Margin = new(o.Inset, o.Inset / 2, o.Inset, o.Inset / 2),
            ShadowX = d * Math.Cos(a), ShadowY = d * Math.Sin(a), Shadow = d > 0 || soft > 0 ? o.ShadowColor : default,
            Outline = o.StrokeWidth * k, OutlineColor = o.StrokeWidth > 0 ? o.StrokeColor : default,
            Underline = o.Underline, Strike = o.Strike, List = o.List, LineRoom = o.ParagraphSpacing * scale, Features = [.. o.Features], Marks = [.. over ? NoColor(marks) : marks],
        };
    }

    static IEnumerable<TextMark> NoColor(IEnumerable<TextMark> marks) => marks.Select(m => m.Color is null ? m : m with { Color = null });

    /// <summary>The marks of the words where they are now, because a live part can be longer or shorter than its name.</summary>
    IReadOnlyList<TextMark> MarksOf(CanvasObject o, string words)
    {
        if (o.Marks.Count == 0 || o.PreviewText is not null) return [];
        if (words == o.ShowCase(o.Text)) return o.Marks;
        var live = _live ?? LiveText.Sample;
        return Array.Find(new[] { true, false }, onSlide => o.ShowCase(live.In(o.Text, onSlide)) == words) is var found && o.ShowCase(live.In(o.Text, found)) == words ? live.Marks(o.Text, o.Marks, found) : [];
    }

    /// <summary>One object of a slide or a shader. The outline and the shadow grow with the text size.</summary>
    /// <param name="extra">Shows in the box of the object, and turns with it.</param>
    /// <param name="lines">Only these lines of the words, and nothing of their box; null for all of the object.</param>
    PlanItem Object(CanvasObject o, string words, Room room, Items<PlanItem>? extra = null, (int From, int To)? lines = null)
    {
        var area = room.Of(o);
        var parts = new List<PlanItem>();
        if (o.Kind == CanvasKind.Shader) parts.AddRange(o.Code.Length > 0 ? [new EffectItem(area, area, [Code(o, area, room)])] : Background(o.Shader, area, o.Values, room.Depth));
        else if (o.Kind == CanvasKind.Media) { if (Media(o.MediaFile, area, PictureScale.Fill, o.CornerRadius, o.Flip) is { } media) parts.Add(media); }
        else if (o.Kind == CanvasKind.Live)
        {
            if (o.Fill.A > 0 && !o.HasPaint) parts.Add(new BoxItem(area, new(o.Fill), o.CornerRadius));
            if (Picture(o, area) is { } live) parts.Add(live);
            if (o.StrokeWidth > 0 && parts.Count > 0 && !o.HasPaint) parts.Add(new BoxItem(parts[^1] is FrameItem f ? f.Area : area, new(Colors.Transparent), o.CornerRadius, o.StrokeWidth, o.StrokeColor));
        }
        else if (o.HasPaint) { }
        else if (IsRound(o) && MaterialOf(o) is null) parts.Add(new BoxItem(area, new(o.Fill), 0, o.StrokeWidth, o.StrokeWidth > 0 ? o.StrokeColor : default) { IsRound = true });
        else if (o.Kind == CanvasKind.Shape && (o.Form != ShapeForm.Box || MaterialOf(o) is not null)) { var step = Shape(o, area); parts.Add(new EffectItem(step.Area, step.Area, [step])); }
        else if (o.Kind == CanvasKind.Shape && o.StrokeWidth > 0) parts.Add(new BoxItem(area, new(o.Fill), o.CornerRadius, o.StrokeWidth, o.StrokeColor));
        else if (o.Fill.A > 0 && lines is null) parts.Add(new BoxItem(area, new(o.Fill), o.CornerRadius));
        TextItem? text = null;
        bool over = false;
        if (o.Kind == CanvasKind.Text && words.Length > 0)
        {
            // On the stage a timer that is over its time is red, and everybody sees it from far away.
            over = _isStage && _live?.IsOver(o.Text) == true;
            text = Letters(o, words, area, over) with { Only = lines };
        }
        if (o.HasPaint) parts = Painted(o, area, parts, text, over ? Rgb(0xFF6B6B) : null, room.Depth, lines is not null);
        else if (text is not null) parts.Add(text);
        if (extra is not null) parts.AddRange(extra);
        // The code of a shape draws its turn. Another turn here would double it.
        bool turned = !o.HasPaint && parts is [EffectItem { Steps: [{ Shape: not null }] }];
        if (HasFilters(o))
        {
            var inner = turned ? ((EffectItem)parts[0]).Area : area;
            var wide = turned ? inner : new Rect(area.X - FilterRoom, area.Y - FilterRoom, area.Width + 2 * FilterRoom, area.Height + 2 * FilterRoom);
            return new EffectItem(wide, wide, [new EffectStep(wide, [.. parts], "", ShaderValues.None), .. Filters(o, wide, area)]) { Angle = turned ? 0 : o.Rotation, Opacity = o.Opacity };
        }
        if (turned) return (EffectItem)parts[0] with { Opacity = o.Opacity };
        // What moves cannot be in a group, because a group is drawn once.
        if (parts is [EffectItem e]) return o.HasPaint ? e with { Angle = o.Rotation, Opacity = e.Opacity * o.Opacity } : e with { Angle = o.Rotation, Opacity = o.Opacity, Radius = o.CornerRadius };
        if (!o.HasPaint && (parts is [VideoItem] || o.Kind == CanvasKind.Live) && (o.Opacity < 1 || o.Rotation != 0)) return new EffectItem(area, area, [new EffectStep(area, [.. parts], "", ShaderValues.None)]) { Angle = o.Rotation, Opacity = o.Opacity };
        return parts.Count == 1 && o.Opacity == 1 && o.Rotation == 0 ? parts[0] : new GroupItem(area, o.Rotation, o.Opacity, [.. parts]);
    }

    /// <summary>
    /// A prop on a picture of this size. Its objects keep their distance to the side that the prop is for, and one that covers the whole
    /// frame covers the picture. A prop at the bottom goes above the words of a lower third.
    /// </summary>
    Items<PlanItem> Prop(PropItem p, Look? look, double w, double h)
    {
        double dx = (w - SlideWidth) * p.HAlign switch { HorizontalAlignment.Left => 0, HorizontalAlignment.Right => 1, _ => 0.5 };
        double dy = (h - SlideHeight) * p.VAlign switch { VerticalAlignment.Top => 0, VerticalAlignment.Bottom => 1, _ => 0.5 } - (look?.LowerThird == true && p.VAlign == VerticalAlignment.Bottom ? 200 : 0);
        var all = new Rect(0, 0, w, h);
        var (x, y) = (p.HAlign switch { HorizontalAlignment.Left => HoldTo.Start, HorizontalAlignment.Right => HoldTo.End, _ => HoldTo.Middle }, p.VAlign switch { VerticalAlignment.Top => HoldTo.Start, VerticalAlignment.Bottom => HoldTo.End, _ => HoldTo.Middle });
        return Objects(For(look, p.Objects), Said, new(dx, dy, all) { More = (w - SlideWidth, h - SlideHeight, x, y) }, all);
    }

    // ---- Stage ----

    Items<PlanLayer> Stage(OutputSnapshot o, Screen s, double w, double h) => (StageLayout.Find(o.LookOf(s)) ?? StageLayout.All.FirstOrDefault()) is { } layout ? Stage(o, layout, w, h) : [];

    /// <summary>On a stage screen, the moment that counts is when the slide that it follows changes.</summary>
    Items<PlanLayer> Stage(OutputSnapshot o, StageLayout layout, double w, double h)
    {
        Since = Began("stage", o.SlideOn(_followed)?.Id.ToString() ?? "", o.Layer(_followed).On);
        return Stage(layout.Objects, w, h);
    }

    /// <summary>
    /// Each object is a layer, so a timer that moves does not draw the words of the slide again. An object that works on what is below it
    /// needs all of them in one picture.
    /// </summary>
    Items<PlanLayer> Stage(IReadOnlyList<CanvasObject> all, double w, double h)
    {
        var whole = new Rect(0, 0, w, h);
        var room = new Room(0, 0, whole) { Stretch = (w / SlideWidth, h / SlideHeight) };
        var (items, laid) = Lay(all, room);
        if (items.Any(o => o.Code.Length > 0 || NeedsBelow(o))) return [new("objects", 1, 0, Objects(all, Said, room, whole))];
        var on = items.ToHashSet();
        double slide = _live is { SlideOpacity: > 0 and var strong } ? strong : 1;
        return [.. all.Select((o, i) => new PlanLayer($"object {i}", !on.Contains(o) ? 0 : o.Kind == CanvasKind.Text ? LiveParts.FollowsSlide(o.Text) ? slide : 1 : o.Kind == CanvasKind.Live && LiveParts.ScreenOf(o.Source) is null ? slide : 1, 0,
            on.Contains(o) ? [Piece(o, Said, laid, null)] : []))];
    }

    // ---- Pictures of slides and screens ----

    /// <summary>The builder of each screen that an object shows. It keeps its last plan, as the one of an output does.</summary>
    readonly Dictionary<string, PlanBuilder> _others = [];

    /// <summary>True while a slide is made as a picture. A picture of a slide in that slide would have no end.</summary>
    bool _inSlide;

    /// <summary>
    /// The picture of a slide or of a screen in the box of an object, in its own shape. A screen that would show itself has a black box there.
    /// </summary>
    PlanItem? Picture(CanvasObject o, Rect box)
    {
        if (_now is not { } now) return Card("\uE7F4", LiveParts.NameOf(o.Source), box, o.CornerRadius);
        if (LiveParts.ScreenOf(o.Source) is not { } key)
        {
            if (_inSlide || (o.Source == LiveParts.NextSlide ? _live?.Then : _live?.Now) is not { } slide) return null;
            _inSlide = true;
            try { return new FrameItem(Fitted(box, slide.Size.W / slide.Size.H), o.Source, OnScreen(slide), o.CornerRadius); }
            finally { _inSlide = false; }
        }
        if (LiveState.Current.FindScreen(key) is not { } screen) return null;
        var area = Fitted(box, screen.Shape);
        if (key == _key || inside?.Contains(key) == true) return new BoxItem(area, new(Colors.Black), o.CornerRadius);
        if (!_others.TryGetValue(key, out var other)) _others[key] = other = new(metrics, video, null, clip, (inside ?? Array.Empty<string>()).Append(_key).ToArray());
        return new FrameItem(area, o.Source, other.Build(now, screen, screen.Shape), o.CornerRadius);
    }

    static Rect Fitted(Rect box, double shape)
    {
        double w = Math.Min(box.Width, box.Height * shape), h = w / shape;
        return new(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
    }

    /// <summary>A slide with what it brings, on black and in its own shape.</summary>
    FramePlan OnScreen(Slide s) => StillOf(s.Size, new("behind", 1, 0, s.Shader.Length == 0 && s.Media is null && s.Item?.CuePicture is null && s.IsTransparent ? [] : Behind(s, isAlone: true)), new("slide", 1, 0, Alone(s)));

    // ---- One item, for the cards and the editors ----

    static readonly Rect Whole = new(0, 0, SlideWidth, SlideHeight);

    /// <summary>
    /// A card of this item: a slide, a theme slide, a prop, a stage layout with sample words, a shader, a filter, a transition or a test pattern. Null for
    /// something else. Ensures: the same content gives an equal plan, at any time.
    /// </summary>
    /// <param name="look">The layer set of the screens that the card is about; null for all screens.</param>
    public FramePlan? Card(object? item, Look? look = null) => item switch
    {
        Slide s when look is not null => Still(new("behind", 1, 0, Behind(s, look)), new("slide", 1, 0, s.Item?.Destination == Destination.Announcements ? OwnSlide(s, look, SlideWidth, SlideHeight) : Slide(s, look, SlideWidth, SlideHeight))),
        Slide s => Still(new("behind", 1, 0, Behind(s)), new("slide", 1, 0, s.Size.IsNormal ? Alone(s) : Sized(s.Objects, s, s.Size, SlideWidth, SlideHeight))),
        ThemeSlide t => Still(new("behind", 1, 0, Behind(t.Background)), new("slide", 1, 0, Objects(t, look))),
        PropItem p => Still(new("behind", 1, 0, [Program, new BoxItem(new(96, 96, SlideWidth - 192, SlideHeight - 192), new(Color.FromArgb(0x14, 255, 255, 255)), 24)]), new("prop", 1, 0, Prop(p, look, SlideWidth, SlideHeight))),
        Mask m => Sample(m, m.Objects),
        StageLayout l => Still([.. Stage(l.Objects, SlideWidth, SlideHeight)]),
        BinItem { Shader: { } s } => Card(s),
        BinItem i => Still(new PlanLayer("media", 1, 0, [Media("", i.ToCue(), Whole, 0)])),
        Shader { Use: ShaderUse.Background } s => Still(new("behind", 1, 0, Empty()), new("shader", 1, 0, [Background(s, Whole)])),
        Shader s => Still(new PlanLayer("effect", 1, 0, Sample(new Effect(s.Name, s.Use, "", s.Code) { Filters = s.Filters }))),
        Effect e => Still(new PlanLayer("effect", 1, 0, Sample(e))),
        TestPattern t => Still(new PlanLayer("pattern", 1, 0, t.Plan("", SlideWidth, SlideHeight, "", Words))),
        _ => null,
    };

    /// <summary>A mask with these objects on a sample picture, which is dark where the mask hides it.</summary>
    public FramePlan Sample(Mask m, IEnumerable<CanvasObject> objects)
    {
        var cut = Mask(objects);
        return Keep(Still(new("behind", 1, 0, [.. SampleC, new BoxItem(Whole, new(Color.FromArgb(0xD8, 0, 0, 0)))]), new("mask", 1, 0, SampleC) { Mask = cut.Count > 0 ? cut : null, IsInverted = m.Inverted }));
    }

    /// <summary>A theme slide on its own color, or on black, as a screen shows it.</summary>
    public FramePlan OnScreen(ThemeSlide t) => Still(new PlanLayer("slide", 1, 0, [new BoxItem(Whole, new(t.Background)), .. Objects(t)]));

    Items<PlanItem> Objects(ThemeSlide t, Look? look = null)
    {
        var box = t.Objects.FirstOrDefault(o => o.Kind == CanvasKind.Text);
        return Objects(For(look, t.Objects), o => o.Whole == box && o.PreviewText is null && t.Sample.Length > 0 ? o.ShowCase(t.Sample) : o.ShownText, default, Whole);
    }

    static FramePlan Still(params PlanLayer[] layers) => StillOf(SlideSize.Normal, layers);
    static FramePlan StillOf(SlideSize size, params PlanLayer[] layers) => new(size.W, size.H, size.W, size.H, PictureFit.Fill, Colors.Black, [.. layers], 0);

    /// <summary>
    /// The editing canvas. Each object is a layer, so a drag draws only that object again. An object that is hidden in the editor does
    /// not show, and a media object with no picture says why.
    /// </summary>
    /// <param name="filters">The filters over all objects.</param>
    /// <param name="size">The size of the frame that the objects are on; null for the normal one. What is behind them is on the same frame.</param>
    public FramePlan Canvas(Items<PlanItem> behind, IEnumerable<CanvasObject> objects, IReadOnlyList<FilterUse> filters, SlideSize? size = null)
    {
        var frame = size ?? SlideSize.Normal;
        var whole = Frame(frame);
        var all = objects.ToList();
        var layout = ObjectLayout.Of(all, (_, o) => o.IsOnCanvas, isEdited: true);
        var shown = layout?.Items ?? all.Where(o => o.IsOnCanvas).ToList();
        var room = new Room { Layout = layout };
        if (Filters(filters, whole, whole).Select(f => f with { HoldsEdge = true }).ToArray() is { Length: > 0 } over)
            return Keep(StillOf(frame, new("behind", 1, 0, behind), new("objects", 1, 0, [new EffectItem(whole, whole, [.. Steps(shown, Said, room, NoPicture), .. over])])));
        // Objects that work on what is below them make one picture.
        var on = shown.ToHashSet();
        return Keep(StillOf(frame, shown.Any(o => o.Code.Length > 0 || NeedsBelow(o))
            ? [new("behind", 1, 0, behind), new("objects", 1, 0, Objects(shown, Said, room, whole, null, NoPicture))]
            : [new("behind", 1, 0, behind), .. all.Select((o, i) => new PlanLayer($"object {i}", on.Contains(o) ? 1 : 0, 0, on.Contains(o) ? [Piece(o, Said, room, NoPicture)] : []))]));
    }

    // ---- Samples for filters and transitions ----

    /// <summary>What a filter does with a sample, or a transition between two samples before its middle, where some show only one color.</summary>
    Items<PlanItem> Sample(Effect e, ShaderValues? values = null)
    {
        if (e.Use == ShaderUse.Transition) return [new MixItem(Whole, SampleA, SampleB, new(e.Code, values ?? ShaderValues.None, 1), 0.36)];
        if (e.Use == ShaderUse.Background) return [new EffectItem(Whole, Whole, [new(Whole, null, e.Code, values ?? ShaderValues.None)])];
        if (e.Use == ShaderUse.Shape)
        {
            Rect at = new(510, 240, 900, 600);
            var step = new EffectStep(new(at.X - FilterRoom, at.Y - FilterRoom, at.Width + 2 * FilterRoom, at.Height + 2 * FilterRoom), null, e.Code, values ?? ShaderValues.None) { Box = at, Shape = new(ShapeForm.Box, 5, 0.5, 120, 0), HoldsEdge = true };
            return [new EffectItem(Whole, Whole, [new(Whole, SampleC, "", ShaderValues.None), step])];
        }
        // A filter that works on the edge of an object shows nothing on a whole picture.
        if (e.Category != "Words")
            return [new EffectItem(Whole, Whole, [new(Whole, SampleC, "", ShaderValues.None), .. e.IsPreset ? Filters(e.Filters, Whole, Whole).Select(s => s with { HoldsEdge = true })
                : new[] { new EffectStep(Whole, null, e.Code, values ?? ShaderValues.None) { Changes = true, HoldsEdge = true } }])];
        Rect box = new(260, 290, 1400, 500), wide = new(160, 190, 1600, 700);
        Items<PlanItem> words = [Words("Grace", 420, 700, Colors.White, box) with { Pitch = 500, Baseline = 390 }];
        return [new BoxItem(Whole, new(Rgb(0x4B74AE), Rgb(0x27466F))), new EffectItem(wide, wide, [new(wide, words, "", ShaderValues.None), new(wide, null, e.Code, values ?? ShaderValues.None) { Changes = true, Box = box }])];
    }

    Items<PlanItem> SampleA => [new BoxItem(Whole, new(Rgb(0x1D4ED8), Rgb(0x0B1B4D))), new RingItem(new(1240, -160, 900, 900), 90, Color.FromArgb(40, 255, 255, 255)), Words("A", 640, 700, Colors.White, Whole)];
    Items<PlanItem> SampleB => [new BoxItem(Whole, new(Rgb(0xF59E0B), Rgb(0x9A3412))), new RingItem(new(-220, 340, 900, 900), 90, Color.FromArgb(50, 255, 255, 255)), Words("B", 640, 700, Colors.White, Whole)];

    /// <summary>A picture with a sky, hills and words, for effects that need something to work on.</summary>
    Items<PlanItem> SampleC => [new PictureItem(Whole, Pictures.PathOf("Sample.jpg"), PictureScale.Fill)];

    /// <summary>An effect that moves, for the preview of a gallery. A transition runs again and again.</summary>
    public FramePlan Preview(Effect e, ShaderValues? values = null) => e.Use == ShaderUse.Transition
        ? Keep(Still(new PlanLayer("loop", 1, 0, [new MixItem(Whole, SampleA, SampleB, new(e.Code, values ?? ShaderValues.None, 1.2), null)])))
        : Keep(Still(new PlanLayer("effect", 1, 0, Sample(e, values))));

    /// <summary>A media item with these filters. A video stands still, because the screens may play it.</summary>
    public FramePlan Preview(BinItem i, IReadOnlyList<FilterUse> filters)
    {
        var look = i.Shader is { } s ? Background(s, Whole, filters: filters)
            : Filters(filters, Whole, Whole).Any() ? new EffectItem(Whole, Whole, [new(Whole, [Plain("", i.ToCue(), Whole, 0)], "", ShaderValues.None), .. Filters(filters, Whole, Whole).Select(f => f with { HoldsEdge = true })]) : Plain("", i.ToCue(), Whole, 0);
        return Keep(Still(new PlanLayer("media", 1, 0, [look])));
    }

    /// <summary>A transition that runs again and again between two samples, or between these two slides.</summary>
    public FramePlan Loop(Transition t, Slide? from = null, Slide? to = null) => Keep(Still(new PlanLayer("loop", 1, 0, [new MixItem(Whole, from is null ? SampleA : All(from), to is null ? SampleB : All(to), Move(t), null)])));

    Items<PlanItem> All(Slide s) => [.. Behind(s), .. s.Size.IsNormal ? Alone(s) : Sized(s.Objects, s, s.Size, SlideWidth, SlideHeight)];

    /// <summary>A shader as the editor shows it. For a filter or a transition that is a sample, with these values.</summary>
    public FramePlan Try(Shader s, ShaderValues values) => Keep(Still(new PlanLayer("effect", 1, 0,
        s.Use == ShaderUse.Transition ? [new MixItem(Whole, SampleA, SampleB, new(s.Code, values, 1.2), null)] : Sample(new Effect(s.Name, s.Use, "", s.Code) { Filters = s.Filters }, values))));

    /// <summary>Tells which media item has no picture. Only the editor shows it.</summary>
    Items<PlanItem> NoPicture(CanvasObject o)
    {
        if (o.Kind != CanvasKind.Media || PictureOf(o).Length > 0 || MediaBin.Find(o.MediaFile) is { Kind: MediaKind.Input }) return [];
        var why = SourceCatalog.Find(o.MediaFile) switch { null => "not in the library", { Missing: true } => "file missing", _ => "no picture" };
        var middle = o.Y + o.H / 2;
        return
        [
            new BoxItem(new(o.X, o.Y, o.W, o.H), new(Rgb(0x1C1C20)), o.CornerRadius),
            Words("\uEB9F", 96, 400, Rgb(0xDCDCE1), new(o.X, middle - 90, o.W, 100), "Segoe Fluent Icons") with { OneLine = true },
            Words($"{o.MediaFile} · {why}", 40, 400, Rgb(0xDCDCE1), new(o.X, middle + 20, o.W, 60)) with { OneLine = true, Margin = new(16, 0, 16, 0) },
        ];
    }

    // ---- What is behind the slide in the app ----

    /// <summary>A program picture for a prop to be on.</summary>
    static readonly BoxItem Program = new(Whole, new(Rgb(0x3A3552), Rgb(0x1C2236)));

    /// <summary>Nothing: the color that the operator chose for thumbnails, or a checkerboard. No screen shows this.</summary>
    public static Items<PlanItem> Empty(bool color = true, Rect? area = null) => [color && ThumbView.UseColor ? new BoxItem(area ?? Whole, new(ThumbView.Color)) : new PictureItem(area ?? Whole, Pictures.PathOf("Checker.png"), PictureScale.Fill)];

    public static Items<PlanItem> Behind(Color background) => background.A == 255 ? [new BoxItem(Whole, new(background))] : background.A > 0 ? [.. Empty(), new BoxItem(Whole, new(background))] : Empty();

    /// <summary>
    /// What a slide brings with it: its shader, or the still of its media action, or its own color. The checkerboard stays under a
    /// media action with no picture, such as an audio file, so the card does not look as if it had a color.
    /// </summary>
    /// <param name="look">The layer set of the screens that the picture is about; null for all screens.</param>
    /// <param name="isAlone">The picture has the size of the slide, and not the normal one.</param>
    public Items<PlanItem> Behind(Slide s, Look? look = null, bool isAlone = false)
    {
        var all = isAlone ? Frame(s.Size) : Whole;
        if (Background(s.Shader, all) is { Count: > 0 } shader) return shader;
        if (s.Item?.CuePicture is { } plays) return [new BoxItem(all, new(Colors.Black)), Media("", plays, all, 0)];
        if (look?.ShowsLayer("media") == false && s.Media is not null) return Empty(area: all);
        if (s.Media is { Picture.Length: > 0 } or { Kind: MediaKind.Shader or MediaKind.Input, IsMissing: false } && s.Media is { } m) return [new BoxItem(all, new(Colors.Black)), Media("", LayerCue.From(m).Cue, all, 0)];
        return s.IsTransparent ? Empty(s.Media is null, all) : [new BoxItem(all, new(s.BgA, s.BgB))];
    }

    /// <summary>A program with the words that are live, or with a hint when there are none.</summary>
    public Items<PlanItem> Behind(string? words)
    {
        var area = new Rect(160, 160, SlideWidth - 320, SlideHeight - 320);
        return [Program, words is null ? Words("No slide is live", 56, 400, Color.FromArgb(140, 255, 255, 255), area) : Words(words, 96, 700, Colors.White, area)];
    }

    // ---- Words ----

    /// <summary>Words in the middle of an area. A line is 1.25 times the size high, or higher when the font needs it.</summary>
    TextItem Words(string text, double size, ushort weight, Color color, Rect area, string font = Display, bool italic = false, int width = 5)
    {
        var face = new FontFace(font, weight, italic, width);
        var m = metrics(face);
        return new(text, face, size, Math.Max(size * 1.25, size * m.High), size * m.Baseline, color, area);
    }

    TextItem Words(string text, double size, ushort weight, Color color, Rect area) => Words(text, size, weight, color, area, Display);

    static Color Rgb(uint v) => Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
}

/// <summary>
/// The line height and the baseline of a font as the XAML controls have them. For some fonts Win2D has other numbers, and then the
/// words would not stand where the text boxes of the app put them. Requires: the UI thread.
/// </summary>
static class XamlFonts
{
    static readonly Dictionary<FontFace, FontMetrics> Known = [];

    public static FontMetrics Measure(FontFace f)
    {
        if (Known.TryGetValue(f, out var m)) return m;
        var b = new TextBlock
        {
            Text = "Hg", FontFamily = new FontFamily(f.Family), FontSize = 100, FontWeight = new(f.Weight), FontStretch = (Windows.UI.Text.FontStretch)f.Width, UseLayoutRounding = false,
            FontStyle = f.Italic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal,
        };
        b.Measure(new Size(5000, 5000));
        return Known[f] = new(b.DesiredSize.Height / 100, b.BaselineOffset / 100);
    }
}
