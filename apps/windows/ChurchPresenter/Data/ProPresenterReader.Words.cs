using Windows.UI;

namespace ChurchPresenter.Data;

// The boxes of a slide and their words.
sealed partial class ProPresenterReader
{
    /// <summary>The fonts of these objects. An object that is left out does not count.</summary>
    static List<string> FontsOf(IEnumerable<CanvasObject> objects) =>
        objects.Where(o => o.Kind == CanvasKind.Text).Select(o => o.FontFamily).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>A color has four numbers from 0 to 1. Null when the file does not have it, or nobody can see it.</summary>
    internal static Color? ColorOf(ProtoMessage m, double opacity = 1)
    {
        static byte Part(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return m.Float(4) * opacity is > 0 and var alpha ? Color.FromArgb(Part(alpha), Part(m.Float(1)), Part(m.Float(2)), Part(m.Float(3))) : null;
    }

    static double Near(double v) => Math.Round(v, 2);

    /// <summary>The objects of a sheet, the lowest first, and the one of them that has the words of the slide: the longest text.</summary>
    /// <param name="keepEmpty">Keeps text boxes without words, for a theme.</param>
    (List<CanvasObject> Objects, CanvasObject? Words) Objects(ProtoMessage sheet, SlideSize size, bool keepEmpty = false)
    {
        var objects = new List<CanvasObject>();
        var grows = new List<CanvasObject>();
        var builds = sheet.All(8).Concat(sheet.All(2)).Select(IdOf).Distinct().ToList();
        foreach (var e in sheet.All(1))
        {
            var box = e.Message(1);
            if (box.Bool(16)) { Note($"A hidden object is {LeftOut}."); continue; }
            if (e.Has(6)) Note($"A link of a text to live data is {LeftOut}. Its words are as they were in the file.");
            if (e.Message(9).Bool(1)) Note($"The scrolling of a text is {LeftOut}.");
            var made = new List<CanvasObject>();
            if (ShapeOf(box) is { } shape) made.Add(shape);
            if (made.Count > 0 && box.Message(11).Bool(7)) Note($"The shadow of a box is {LeftOut}.");
            if (box.Has(13) && TextOf(box) is var text)
            {
                if (text.Text.Length > 0 || keepEmpty)
                {
                    made.Add(text);
                    if (box.Message(13).Int(7) is 0 or 1) grows.Add(text);
                }
                // On a blank slide the empty box is the place of its words.
                else if (made.Count == 0 && sheet.All(1).Count() > 1) Note($"An empty text box is {LeftOut}.");
            }
            int order = builds.IndexOf(IdOf(box.Message(1)));
            foreach (var o in made)
            {
                if (BuildOf(e, 2, order) is { } comes) o.ComesIn = comes;
                if (BuildOf(e, 3, order) is { } goes) o.GoesOut = goes;
            }
            objects.AddRange(made);
        }
        foreach (var o in grows) Grow(o, objects, size);
        return (objects, objects.Where(o => o.Kind == CanvasKind.Text).MaxBy(o => o.Text.Length));
    }

    /// <summary>How an object comes in or leaves; null when it does so with the slide.</summary>
    static ObjectBuild? BuildOf(ProtoMessage element, int field, int order)
    {
        var m = element.Message(field);
        if (!m.Has(1) || m.Int(3) == 3) return null;
        var name = m.Message(5).Message(3).Text(3);
        double seconds = m.Message(5).Double(1);
        var move = name.Length == 0 || name == Transition.CutName || seconds <= 0 ? Transition.Cut : new Transition(Transition.DissolveName, Math.Clamp(Math.Round(seconds, 2), 0.1, Transition.Longest));
        return new(m.Int(3) switch { 1 => BuildStart.With, 2 => BuildStart.After, _ => BuildStart.Click }, Math.Clamp(m.Double(4), 0, ObjectBuild.LongestDelay), move, Order: Math.Max(0, order));
    }

    // ---- Boxes ----

    static void Place(CanvasObject o, ProtoMessage box)
    {
        var (at, size) = (box.Message(3).Message(1), box.Message(3).Message(2));
        (o.X, o.Y, o.W, o.H) = (Near(at.Double(1)), Near(at.Double(2)), Near(size.Double(1)), Near(size.Double(2)));
        o.Rotation = Near(box.Double(4));
        // From 0 to 1, but some files say 100 for all of it.
        o.Opacity = box.Double(5) > 1 ? 1 : box.Double(5);
        o.IsLocked = box.Bool(6);
    }

    /// <summary>The fill and the border of a box as a shape below its words, because a border on words goes around the letters here. Null for none.</summary>
    CanvasObject? ShapeOf(ProtoMessage box)
    {
        var (fill, line) = (box.Message(9), box.Message(10));
        var color = fill.Bool(4) ? ColorOf(fill.Message(1)) : null;
        if (fill.Bool(4) && color is null && (fill.Has(2) || fill.Has(3))) Note($"The {(fill.Has(2) ? "gradient" : "picture")} that fills a box is {LeftOut}.");
        var edge = line.Bool(5) && line.Double(2) > 0 ? ColorOf(line.Message(3)) : null;
        if (color is null && edge is null) return null;
        var o = new CanvasObject { Kind = CanvasKind.Shape, Name = "Box", Fill = color ?? Color.FromArgb(0, 0, 0, 0) };
        Place(o, box);
        if (edge is { } c) (o.StrokeWidth, o.StrokeColor) = (Near(line.Double(2)), c);
        switch (box.Message(8).Message(3).Int(1))
        {
            case 0 or 1: break;
            case 2: o.Form = ShapeForm.Ellipse; break;
            case 11: o.CornerRadius = Near(Math.Min(o.W, o.H) / 2 * Math.Clamp(box.Message(8).Message(3).Message(2).Double(1), 0, 1)); break;
            default: Note("A shape is a box here."); break;
        }
        return o;
    }

    /// <summary>
    /// ProPresenter makes some boxes higher when their words need more lines. Here the words of a box that is too small get smaller, so the box gets the
    /// room that it could take there. Ensures: the words stay where they are and keep their size. The box goes over no other object that it was not over
    /// before, unless its lines need that.
    /// </summary>
    static void Grow(CanvasObject o, List<CanvasObject> all, SlideSize size)
    {
        // Words that keep their size in a low box go over its edge there. Here they would be cut, so that box gets what its lines need and no more.
        if (o.ScaleToFit) Reach(o, all, size);
        // A guess that is never too low: a line is up to 1.4 times as high as its letters, and a letter is about half as wide.
        double need = o.Text.Split('\n').Sum(l => Math.Ceiling(Math.Max(1, l.Length * (o.FontSize * 0.55 + o.LetterSpacing) / Math.Max(1, o.W)))) * o.FontSize * 1.45 * Math.Max(1, o.LineSpacing) - o.H;
        if (need > 0) (o.Y, o.H) = (Near(o.Y - need * o.VAlign switch { TextVAlign.Top => 0, TextVAlign.Bottom => 1, _ => 0.5 }), Near(o.H + need));
    }

    static void Reach(CanvasObject o, List<CanvasObject> all, SlideSize size)
    {
        double edge = size.H * 0.05, top = Math.Min(o.Y, edge), end = Math.Max(o.Y + o.H, size.H - edge);
        foreach (var other in all.Where(x => x != o && x.X < o.X + o.W && o.X < x.X + x.W))
            if (other.Y + other.H <= o.Y) top = Math.Max(top, other.Y + other.H);
            else if (other.Y >= o.Y + o.H) end = Math.Min(end, other.Y);
        double up = o.Y - top, down = end - o.Y - o.H;
        (up, down) = o.VAlign switch { TextVAlign.Top => (0, down), TextVAlign.Bottom => (up, 0), _ => (Math.Min(up, down), Math.Min(up, down)) };
        (o.Y, o.H) = (Near(o.Y - up), Near(o.H + up + down));
    }

    // ---- Words ----

    CanvasObject TextOf(ProtoMessage box)
    {
        var m = box.Message(13);
        var (said, rich) = (m.Message(3), RichText.Read(m.Bytes(5)));
        var o = new CanvasObject
        {
            // Each of these is one letter in the file and one here, so the places of the runs stay right.
            Kind = CanvasKind.Text, Name = "Text", Text = rich.Text.Replace('\u2028', '\n').Replace('\u2029', '\n').Replace('\v', '\n'),
            VAlign = m.Int(6) switch { 0 => TextVAlign.Top, 2 => TextVAlign.Bottom, _ => TextVAlign.Middle },
            ScaleToFit = m.Int(7) is 1 or 2 or 4, Shadow = false,
        };
        Place(o, box);
        var margins = m.Message(8);
        if (margins.Double(1) > 0) o.Inset = Near(margins.Double(1));

        // The file says the look two times: for the whole text, with the exact font and color, and for each run, with the exact size.
        var ranges = said.All(13).Select(r => (From: r.Message(1).Int(1), To: r.Message(1).Int(2), Look: r)).ToList();
        var whole = said.Message(1);
        var head = rich.Runs.FirstOrDefault();
        FontFace FaceOf(RichRun run)
        {
            if (ranges.Find(r => r.Look.Has(12) && r.From <= run.Start && run.Start < r.To).Look?.Message(12) is { } own && own.Text(1).Length > 0) return Face(own);
            return head is null || (run.Font, run.Bold, run.Italic) == (head.Font, head.Bold, head.Italic) ? Face(whole) : FontFace.Of(run.Font, "", run.Bold, run.Italic);
        }
        static FontFace Face(ProtoMessage f) => FontFace.Of(f.Text(1), f.Text(9), f.Bool(8), f.Bool(4));
        var solid = ColorOf(said.Message(3));
        Color PaintOf(RichRun run) => (head is null || run.Color == head.Color ? solid : null) ?? run.Color ?? Color.FromArgb(255, 0, 0, 0);

        // The look of most of the letters is the look of the object, and the rest are marks.
        var looks = rich.Runs.Select(r => (Run: r, Face: FaceOf(r), Paint: PaintOf(r))).ToList();
        static (FontFace, double, bool, bool, Color) Look((RichRun Run, FontFace Face, Color Paint) l) => (l.Face, l.Run.Size, l.Run.Underline, l.Run.Strike, l.Paint);
        var most = looks.Count == 0 ? (Run: new RichRun(0, 0, "", whole.Double(2) is > 0 and var s ? s : 84, false, false, said.Message(4).Int(1) > 0, said.Message(9).Int(1) > 0, null), Face: Face(whole), Paint: solid ?? Color.FromArgb(255, 255, 255, 255))
            : looks.GroupBy(Look).MaxBy(g => g.Sum(l => l.Run.Length))!.First();
        if (most.Face.Family.Length > 0) o.FontFamily = most.Face.Family;
        (o.FontSize, o.ShownWeight, o.Italic, o.Underline, o.Strike, o.TextColor) = (Near(most.Run.Size), most.Face.Weight, most.Face.Italic, most.Run.Underline, most.Run.Strike, most.Paint);
        // A space or a new line looks the same in each font, and such a run is often what is left of an old one.
        looks = looks.Select(l => l.Face.Family.Equals(most.Face.Family, StringComparison.OrdinalIgnoreCase) || o.Text.AsSpan(l.Run.Start, l.Run.Length).Trim().Length > 0 ? l : (l.Run, most.Face, l.Paint)).ToList();
        if (looks.Any(l => !l.Face.Family.Equals(most.Face.Family, StringComparison.OrdinalIgnoreCase))) Note($"A text has more than one font. All of it is in {most.Face.Family} here.");
        o.Marks = looks.Where(l => Look(l) != Look(most)).Select(l => new TextMark(l.Run.Start, l.Run.Length)
        {
            Weight = l.Face.Weight == most.Face.Weight ? null : l.Face.Weight, Italic = l.Face.Italic == most.Face.Italic ? null : l.Face.Italic,
            Underline = l.Run.Underline == most.Run.Underline ? null : l.Run.Underline, Strike = l.Run.Strike == most.Run.Strike ? null : l.Run.Strike,
            Color = l.Paint == most.Paint ? null : l.Paint, Size = Math.Round(l.Run.Size / most.Run.Size, 4),
        }).Where(k => k.Look != TextMark.Plain).ToArray();

        o.Case = CaseOf(said.Int(2), ranges.Where(r => r.Look.Int(2) != 0).Select(r => (r.From, r.To, r.Look.Int(2))).ToList(), o.Text);
        var lines = said.Message(6);
        o.Align = lines.Int(1) switch { 0 => TextAlign.Left, 1 => TextAlign.Right, 3 => TextAlign.Justify, 4 => TextAlign.Left, _ => TextAlign.Center };
        if (lines.Double(5) > 0) o.LineSpacing = Near(lines.Double(5));
        if (lines.Double(9) > 0) o.ParagraphSpacing = Near(lines.Double(9));
        o.LetterSpacing = Near(said.Double(7));
        // Shadows and outlines are for 96 pixel text here, and grow with it.
        double k = 96 / o.FontSize;
        if (m.Message(4) is var shadow && shadow.Bool(7) && ColorOf(shadow.Message(5), shadow.Double(6)) is { } dark)
            (o.Shadow, o.ShadowColor, o.ShadowDistance, o.ShadowBlur, o.ShadowAngle) = (true, dark, Near(shadow.Double(3) * k), Near(shadow.Double(4) * k), Near((360 - shadow.Double(2)) % 360));
        if (said.Double(11) != 0 && ColorOf(said.Message(12)) is { } line) (o.StrokeWidth, o.StrokeColor) = (Near(Math.Abs(said.Double(11)) * k), line);
        return o;
    }

    /// <summary>ProPresenter can give some of the words a case. Here all words of an object have the same.</summary>
    TextCase CaseOf(int whole, List<(int From, int To, int Case)> parts, string text)
    {
        int all = parts.Find(p => p.From <= 0 && p.To >= text.TrimEnd().Length).Case is > 0 and var of ? of : whole;
        if (parts.Any(p => p.Case != all && p.From < text.Length)) Note("Only some words of a text are in capitals in ProPresenter.");
        if (all == 2) Note("Small capitals are full capitals here.");
        return all switch { 1 or 2 => TextCase.Upper, 3 or 4 => TextCase.Title, _ => TextCase.AsTyped };
    }
}
