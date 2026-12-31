namespace ChurchPresenter.Data;

/// <summary>A line that a canvas draws while something moves. One with a length shows a distance.</summary>
public readonly record struct Guide(double X1, double Y1, double X2, double Y2, double? Length = null);

/// <summary>
/// Where a box that moves over a canvas stops: its edges and its center on the edges and the center of the frame, of the safe area and of
/// the other objects, on the guides of the user, and at equal distances between them.
/// </summary>
/// <param name="others">The straight boxes of the other objects.</param>
/// <param name="near">How near an edge must be, in pixels of the frame.</param>
/// <param name="lines">The guides.</param>
/// <param name="size">The size of the frame; null for the normal one.</param>
public sealed class Snapping(IReadOnlyList<TurnedBox> others, double near, IReadOnlyList<CanvasGuide>? lines = null, SlideSize? size = null)
{
    readonly SlideSize _size = size ?? SlideSize.Normal;
    /// <summary>One axis of a box: across is left to right.</summary>
    readonly record struct Span(double Start, double End) { public double Middle => (Start + End) / 2; public double Size => End - Start; }
    static Span Along(TurnedBox b, bool across) => across ? new(b.X, b.Right) : new(b.Y, b.Bottom);

    IEnumerable<double> Lines(bool across) => (across ? _size.W : _size.H) is var all ? new[] { 0, all / 2, all, all * 0.05, all * 0.95 }
        .Concat(others.Select(o => Along(o, across)).SelectMany(s => new[] { s.Start, s.Middle, s.End }))
        .Concat((lines ?? []).Where(g => g.IsUpright == across).Select(g => g.At)) : [];

    Guide Line(double at, bool across) => across ? new(at, 0, at, _size.H) : new(0, at, _size.W, at);

    /// <summary>Moves a straight box to the nearest place where it stops, and says why.</summary>
    public (TurnedBox Box, List<Guide> Guides) Move(TurnedBox box)
    {
        var (dx, xs) = Best(box, true);
        var (dy, ys) = Best(box, false);
        var to = box.Moved(dx, dy);
        return (to, xs(to).Concat(ys(to)).ToList());
    }

    /// <summary>Moves one edge of a box to the nearest line.</summary>
    public double Edge(double at, bool across, List<Guide> guides)
    {
        double best = Lines(across).MinBy(l => Math.Abs(l - at));
        if (Math.Abs(best - at) > near) return at;
        guides.Add(Line(best, across));
        return best;
    }

    (double Shift, Func<TurnedBox, IEnumerable<Guide>> Guides) Best(TurnedBox box, bool across)
    {
        double shift = 0, best = near + 0.001;
        Func<TurnedBox, IEnumerable<Guide>> guides = _ => [];
        void Try(double by, Func<TurnedBox, IEnumerable<Guide>> why) { if (Math.Abs(by) < best) (best, shift, guides) = (Math.Abs(by), by, why); }

        var me = Along(box, across);
        foreach (var line in Lines(across))
            foreach (var edge in new[] { me.Start, me.Middle, me.End })
                Try(line - edge, _ => new[] { Line(line, across) });

        // Equal distances count only between objects that are beside each other.
        var row = others.Where(o => { var (a, b) = (Along(o, !across), Along(box, !across)); return a.Start < b.End && b.Start < a.End; }).OrderBy(o => Along(o, across).Start).ToList();
        var before = row.Where(o => Along(o, across).End <= me.Start + near).OrderBy(o => Along(o, across).End).ToList();
        var after = row.Where(o => Along(o, across).Start >= me.End - near).ToList();
        if (before.Count > 0 && after.Count > 0)
        {
            var (a, b) = (before[^1], after[0]);
            double gap = (Along(b, across).Start - Along(a, across).End - me.Size) / 2;
            if (gap > 0) Try(Along(a, across).End + gap - me.Start, to => new[] { Between(a, to, across), Between(to, b, across) });
        }
        if (before.Count > 1)
        {
            var (a, b) = (before[^2], before[^1]);
            double gap = Along(b, across).Start - Along(a, across).End;
            if (gap > 0) Try(Along(b, across).End + gap - me.Start, to => new[] { Between(a, b, across), Between(b, to, across) });
        }
        if (after.Count > 1)
        {
            var (a, b) = (after[0], after[1]);
            double gap = Along(b, across).Start - Along(a, across).End;
            if (gap > 0) Try(Along(a, across).Start - gap - me.End, to => new[] { Between(to, a, across), Between(a, b, across) });
        }
        return (shift, guides);
    }

    /// <summary>The distance from one box to the next one, at the middle of the part where they are beside each other.</summary>
    static Guide Between(TurnedBox a, TurnedBox b, bool across)
    {
        double from = Along(a, across).End, to = Along(b, across).Start, side = Beside(a, b, across);
        return across ? new(from, side, to, side, to - from) : new(side, from, side, to, to - from);
    }

    static double Beside(TurnedBox a, TurnedBox b, bool across)
    {
        var (p, q) = (Along(a, !across), Along(b, !across));
        double from = Math.Max(p.Start, q.Start), to = Math.Min(p.End, q.End);
        return from < to ? (from + to) / 2 : p.Middle;
    }

    /// <summary>The distances between a box and another one, or from its edges to the edges of one that it is in.</summary>
    public static List<Guide> Distances(TurnedBox box, TurnedBox other)
    {
        var list = new List<Guide>();
        foreach (var across in new[] { true, false })
        {
            var (a, b) = (Along(box, across), Along(other, across));
            double side = Beside(box, other, across);
            void Add(double from, double to) { if (Math.Abs(to - from) >= 0.5) list.Add(across ? new(from, side, to, side, Math.Abs(to - from)) : new(side, from, side, to, Math.Abs(to - from))); }
            if (a.End <= b.Start) Add(a.End, b.Start);
            else if (b.End <= a.Start) Add(b.End, a.Start);
            else { Add(b.Start, a.Start); Add(a.End, b.End); }
        }
        return list;
    }
}
