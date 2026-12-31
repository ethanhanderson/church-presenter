using ChurchPresenter.Data;
using static ChurchPresenter.Data.ShaderCatalog;
using Windows.Foundation;

namespace ChurchPresenter.Controls.Rendering;

// The parts of a slide that come after it or leave before it; see SlideBuilds. A plan says when each of them is there, and it does not change
// while they move. A small picture of a slide has none of this: it shows all of the slide.
sealed partial class PlanBuilder
{
    /// <summary>The builds of the slide that is drawn now, the clicks that it had, and when the last one was; null when all of it shows.</summary>
    (SlideBuilds Builds, int Step, double At)? _builds;
    /// <summary>The objects of the slide whose copies are drawn, because a screen has another theme.</summary>
    readonly Dictionary<CanvasObject, CanvasObject> _copies = [];

    Items<PlanItem> Building(LayerState st, Slide? slide, Func<Slide?, Items<PlanItem>> draw)
    {
        if (SlideBuilds.Of(slide) is not { Events.Count: > 0 } builds) return draw(slide);
        _builds = (builds, st.Step, st.StepAt);
        try { return draw(slide); } finally { _builds = null; }
    }

    /// <summary>What <see cref="Canvas"/> makes, while the builds of the objects play by themselves.</summary>
    /// <param name="at">When they began, on the clock of <see cref="FrameClock"/>.</param>
    public FramePlan Playing(double at, Items<PlanItem> behind, IReadOnlyCollection<CanvasObject> objects, IReadOnlyList<FilterUse> filters, SlideSize? size = null)
    {
        _builds = (SlideBuilds.Of(objects, alone: true), 0, at);
        try { return Canvas(behind, objects, filters, size); } finally { _builds = null; }
    }

    IReadOnlyList<BuildEvent> EventsOf(CanvasObject o) => _builds is { } b ? b.Builds.Of(_copies.GetValueOrDefault(o, o.Whole)).ToList() : [];

    /// <summary>When a thing with these two builds is there. Null for always.</summary>
    Stay? StayOf(BuildEvent? comes, BuildEvent? goes)
    {
        double Begin(BuildEvent? e, double none) => e is null ? none : _builds!.Value is var b && e.Step > b.Step ? double.PositiveInfinity : e.Step < b.Step ? double.NegativeInfinity : b.At + e.At;
        double from = Begin(comes, double.NegativeInfinity), to = Begin(goes, double.PositiveInfinity);
        return double.IsNegativeInfinity(from) && double.IsPositiveInfinity(to) ? null : new(from, comes is null ? PlanMove.Cut : Move(comes.Move), to, goes is null ? PlanMove.Cut : Move(goes.Move));
    }

    static bool IsGone(Stay? s) => s is { To: double.NegativeInfinity };
    static readonly GroupItem Nothing = new(default, 0, 1, []);

    /// <summary>The time of a step of code, which has no picture of its own.</summary>
    EffectStep Timed(EffectStep step, CanvasObject o) => EventsOf(o) is not { Count: > 0 } on ? step : step with { Stay = StayOf(on.FirstOrDefault(e => !e.Goes), on.LastOrDefault(e => e.Goes)) };

    /// <summary>An object with its builds. Words that come line by line are several things: the box, which is there with the first line, and the lines.</summary>
    PlanItem Built(CanvasObject o, Func<CanvasObject, string> words, Room room, IReadOnlyList<BuildEvent> events, Func<(int From, int To)?, string, PlanItem> make)
    {
        var area = AreaOf(o, room);
        PlanItem In(Stay? stay, Func<PlanItem> thing)
        {
            if (IsGone(stay)) return Nothing;
            if (stay is null) return thing();
            var since = Since;
            // Numbers that follow the start of the slide start with the object.
            if (double.IsFinite(stay.From)) Since = stay.From;
            try { return new StayItem(area, [thing()], stay); } finally { Since = since; }
        }

        var comes = events.Where(e => !e.Goes).ToList();
        var goes = events.Where(e => e.Goes).ToList();
        var said = o.Kind == CanvasKind.Group ? "" : words(o);
        if (events.All(e => e is { From: 0, To: SlideBuilds.AllLines })) return In(StayOf(comes.FirstOrDefault(), goes.FirstOrDefault()), () => make(null, said));

        var made = new List<PlanItem>();
        BuildEvent? first = comes.Aggregate((BuildEvent?)null, (a, e) => a is null || e.IsBefore(a) ? e : a), last = goes.Aggregate((BuildEvent?)null, (a, e) => a is null || !e.IsBefore(a) ? e : a);
        var box = In(StayOf(first, last), () => make(null, ""));
        if (!IsEmpty(box)) made.Add(box);
        var cuts = events.SelectMany(e => new[] { e.From, e.To }).Distinct().Order().ToList();
        // Lines that are there at the same time are one thing, so a slide with many lines costs no more than it must.
        (int From, int To, Stay? Stay)? open = null;
        void Close() { if (open is { } l && In(l.Stay, () => make((l.From, l.To), said)) is var item && !IsEmpty(item)) made.Add(item); }
        for (int i = 0; i + 1 < cuts.Count; i++)
        {
            var stay = StayOf(comes.Find(e => e.From <= cuts[i] && e.To > cuts[i]), goes.Find(e => e.From <= cuts[i] && e.To > cuts[i]));
            if (open is { } now && Equals(now.Stay, stay)) open = (now.From, cuts[i + 1], stay);
            else { Close(); open = (cuts[i], cuts[i + 1], stay); }
        }
        Close();
        return made.Count == 1 ? made[0] : new GroupItem(area, 0, 1, [.. made]);
    }

    static bool IsEmpty(PlanItem i) => i is GroupItem g && g.Items.All(IsEmpty) || i is StayItem s && s.Items.All(IsEmpty);

    /// <summary>What a transition of an object works on: its box, with room for what goes over the edge.</summary>
    Rect AreaOf(CanvasObject o, Room room)
    {
        if (o.Kind == CanvasKind.Group) return room.Around(o).Wide;
        var box = room.Of(o);
        double a = o.Rotation * Math.PI / 180, w = Math.Abs(box.Width * Math.Cos(a)) + Math.Abs(box.Height * Math.Sin(a)), h = Math.Abs(box.Width * Math.Sin(a)) + Math.Abs(box.Height * Math.Cos(a));
        double k = o.Kind == CanvasKind.Text ? o.ShownSize / 96 : 1;
        double more = HasFilters(o) || o.HasPaint || MaterialOf(o) is not null ? FilterRoom : (o.StrokeWidth + (o.Kind == CanvasKind.Text && o.Shadow ? o.ShadowDistance + o.ShadowBlur : 0)) * k + (o.Kind == CanvasKind.Text ? 8 : 0);
        return Wider(new(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h), more);
    }
}
