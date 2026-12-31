namespace ChurchPresenter.Data;

/// <summary>What starts a build. The numbers are in the library, so they never change.</summary>
public enum BuildStart { Click, With, After }

/// <summary>
/// How an object of a slide comes in after the slide, or leaves before it.
/// </summary>
/// <param name="Start">Click waits for the operator. With starts together with the build before it, and After when that one is over. The first ones of a slide start when the slide is there.</param>
/// <param name="Delay">Seconds more to wait.</param>
/// <param name="Move">The transition; null for the usual one.</param>
/// <param name="ByLine">Words come or leave line by line. After a click, each line waits for its own click.</param>
/// <param name="Order">The place among the builds of the slide. With the same number, the order of the objects counts.</param>
public sealed record ObjectBuild(BuildStart Start = BuildStart.Click, double Delay = 0, Transition? Move = null, bool ByLine = false, int Order = 0)
{
    public const double LongestDelay = 60;
    /// <summary>The transition of a build that has none of its own.</summary>
    public static Transition Usual { get; } = new(Transition.DissolveName, 0.4);
    internal Transition Moves => Move ?? Usual;

    /// <summary>What is wrong with it, or null.</summary>
    internal string? Problem => Delay is < 0 or > LongestDelay or double.NaN ? $"Delay goes from 0 to {LongestDelay}" : !Enum.IsDefined(Start) ? "Start is Click, With or After" : Move?.Problem;
}

/// <summary>One thing that comes or leaves while a slide shows.</summary>
/// <param name="From">The first line of the words that it is about. All of the object is from 0 to <see cref="SlideBuilds.AllLines"/>.</param>
/// <param name="To">The line after the last one.</param>
/// <param name="Step">0 runs by itself after the slide came. 1 runs with the first click.</param>
/// <param name="At">Seconds after the step began.</param>
sealed record BuildEvent(CanvasObject Object, bool Goes, int From, int To, int Step, double At, Transition Move)
{
    public double End => At + (Move.IsCut ? 0 : Move.Seconds);
    public bool IsBefore(BuildEvent other) => (Step, At).CompareTo((other.Step, other.At)) < 0;
}

/// <summary>
/// The builds of a slide in the order of their time. It does not change. Ensures: an object comes before it leaves, and an object that is on no
/// screen has none.
/// </summary>
sealed class SlideBuilds
{
    public const int AllLines = int.MaxValue;
    /// <summary>Seconds that each click waits when the builds play by themselves in an editor.</summary>
    const double Pause = 0.5;

    public static SlideBuilds None { get; } = new([]);

    public IReadOnlyList<BuildEvent> Events { get; }
    /// <summary>The clicks that the slide needs until all of it was there.</summary>
    public int Steps { get; }

    SlideBuilds(IReadOnlyList<BuildEvent> events) => (Events, Steps) = (events, events.Count == 0 ? 0 : events.Max(e => e.Step));

    /// <summary>Seconds that a step needs.</summary>
    public double Length(int step) => Events.Where(e => e.Step == step).Select(e => e.End).DefaultIfEmpty().Max();

    public IEnumerable<BuildEvent> Of(CanvasObject o) => Events.Where(e => e.Object == o);

    /// <summary>What comes and what leaves on a slide, in order: the rows of the list in the editor.</summary>
    public static IReadOnlyList<(CanvasObject Object, bool Goes, ObjectBuild Build)> Rows(IEnumerable<CanvasObject> objects)
    {
        var all = objects.Select(o => o.Whole).Where(o => (o.ComesIn ?? o.GoesOut) is not null && (o.Show != ShowRule.Never || o.Versions.Count > 0)).ToList();
        var rows = all.SelectMany(o => new[] { (Object: o, Goes: false, Build: o.ComesIn), (Object: o, Goes: true, Build: o.GoesOut) }).Where(r => r.Build is not null)
            .Select(r => (r.Object, r.Goes, Build: r.Build!)).OrderBy(r => r.Build.Order).ThenBy(r => all.IndexOf(r.Object)).ThenBy(r => r.Goes).ToList();
        for (int i = 0; i < rows.Count; i++)
        {
            // Nothing leaves before it came.
            if (!rows[i].Goes || rows.FindIndex(i, r => r.Object == rows[i].Object && !r.Goes) is not (> 0 and var late)) continue;
            var comes = rows[late];
            rows.RemoveAt(late);
            rows.Insert(i, comes);
        }
        return rows;
    }

    /// <summary>Gives the builds this order. It is one undo step.</summary>
    public static void Arrange(IReadOnlyList<(CanvasObject Object, bool Goes, ObjectBuild Build)> rows)
    {
        void Put(Func<int, int> order)
        {
            for (int i = 0; i < rows.Count; i++)
                if (rows[i] is var (o, goes, build)) { if (goes) o.GoesOut = build with { Order = order(i) }; else o.ComesIn = build with { Order = order(i) }; }
        }
        UndoStack.Edit.Do("Change build order", () => Put(i => i), () => Put(i => rows[i].Build.Order));
    }

    /// <summary>The clicks of an object, as "1" or "2–4", for what comes and what leaves; empty where it has no build. 0 is with the slide.</summary>
    public (string In, string Out) ClicksOf(CanvasObject o)
    {
        string Say(bool goes) => Events.Where(e => e.Object == o && e.Goes == goes).Select(e => e.Step).ToList() is not { Count: > 0 } on ? "" : on[0] == on[^1] ? $"{on[0]}" : $"{on[0]}–{on[^1]}";
        return (Say(false), Say(true));
    }

    /// <param name="alone">The builds play one after the other with no click, as an editor shows them.</param>
    public static SlideBuilds Of(IEnumerable<CanvasObject> objects, bool alone = false)
    {
        var rows = Rows(objects);
        if (rows.Count == 0) return None;
        var events = new List<BuildEvent>();
        int step = 0;
        double start = 0, end = 0;
        foreach (var (o, goes, build) in rows)
        {
            bool first = true;
            foreach (var (from, to) in build.ByLine ? LinesOf(o) : new[] { (0, AllLines) })
            {
                // The lines after the first one of a build with no click follow each other.
                var how = first || build.Start == BuildStart.Click ? build.Start : BuildStart.After;
                first = false;
                double wait = build.Delay;
                if (how == BuildStart.Click && alone) (how, wait) = (BuildStart.After, wait + (events.Count == 0 ? 0 : Pause));
                if (how == BuildStart.Click) (step, start, end) = (step + 1, 0, 0);
                else if (how == BuildStart.After) start = end;
                var one = new BuildEvent(o, goes, from, to, step, start + wait, build.Moves);
                events.Add(one);
                end = Math.Max(end, one.End);
            }
        }
        return new(events);
    }

    public static SlideBuilds Of(Slide? slide) => slide is null || !slide.Objects.Any(o => (o.ComesIn ?? o.GoesOut) is not null) ? None : Of(slide.Objects);

    /// <summary>The lines of the words of an object. An empty line belongs to the next one with words, so no click shows nothing.</summary>
    internal static IReadOnlyList<(int From, int To)> LinesOf(CanvasObject o)
    {
        if (o.Kind != CanvasKind.Text) return new[] { (0, AllLines) };
        var lines = o.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var made = new List<(int From, int To)>();
        int from = 0;
        for (int i = 0; i < lines.Length; i++) if (lines[i].Trim().Length > 0) { made.Add((from, i + 1)); from = i + 1; }
        if (made.Count == 0) return new[] { (0, AllLines) };
        made[^1] = (made[^1].From, AllLines);
        return made;
    }
}
