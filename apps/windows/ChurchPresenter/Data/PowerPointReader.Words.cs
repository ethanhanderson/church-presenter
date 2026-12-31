using System.Xml.Linq;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Windows.UI;

namespace ChurchPresenter.Data;

// The words of a shape: their paragraphs, and the look of each part of them.
sealed partial class PowerPointReader
{
    /// <summary>The look of some letters, with all that they take from the layout, the master and the theme.</summary>
    sealed record Type(string Font, double Points, bool Bold, bool Italic, bool Underline, bool Strike, Color Color, string Caps, double Spacing);

    /// <summary>Where a text takes a look from that it does not say itself, the nearest place first. Each one has a list of nine levels.</summary>
    /// <param name="Body">The body properties of the shape, and of its placeholders.</param>
    /// <param name="Own">The color that the style of the shape gives; it wins over what is usual for the file.</param>
    sealed record Source(IReadOnlyList<XElement?> Styles, IReadOnlyList<XElement?> Usual, IReadOnlyList<XElement?> Body, Color? Own, Sheet On)
    {
        public string? OfBody(string name) => Body.Select(b => b.A(name)).FirstOrDefault(v => v is not null);
    }

    sealed record Said(string Text, List<(int Start, int Length, Type Type)> Runs, TextAlign Align, double LineSpacing, double Room, TextList List);

    /// <summary>The text object of a text body, or null when it has no words.</summary>
    /// <param name="place">The room for the words, before the space that a text body keeps inside of it.</param>
    CanvasObject? Words(XElement? body, Source source, Place place, string name, FillUse? fill, double corner)
    {
        double shrink = source.Body.Select(b => b.E("normAutofit")).FirstOrDefault(f => f is not null).Part("fontScale", 1), tight = source.Body.Select(b => b.E("normAutofit")).FirstOrDefault(f => f is not null).Part("lnSpcReduction");
        if (Read(body, source, tight) is not { } said) return null;
        var main = said.Runs.GroupBy(r => r.Type).MaxBy(g => g.Sum(r => said.Text.Substring(r.Start, r.Length).Count(c => !char.IsWhiteSpace(c))))!.Key;
        var (font, weight) = Family(main.Font, main.Bold);
        double pixels = Point * _k * shrink;
        var o = new CanvasObject
        {
            Kind = CanvasKind.Text, Name = name, FontFamily = font, FontSize = Math.Round(main.Points * pixels, 1), Italic = main.Italic, Underline = main.Underline, Strike = main.Strike, TextColor = main.Color,
            Case = main.Caps == "all" ? TextCase.Upper : TextCase.AsTyped, Features = main.Caps == "small" ? new[] { "smcp" } : Array.Empty<string>(), LetterSpacing = Math.Round(main.Spacing * pixels, 1), Shadow = false, Align = said.Align, LineSpacing = Math.Round(said.LineSpacing, 2), ParagraphSpacing = Math.Round(said.Room * _k), List = said.List,
            VAlign = source.OfBody("anchor") switch { "ctr" => TextVAlign.Middle, "b" => TextVAlign.Bottom, _ => TextVAlign.Top }, CornerRadius = corner,
        };
        o.ShownWeight = weight;
        o.Text = said.Text;
        o.Marks = Marks(said, main, weight).ToArray();
        Paint(o, fill);
        Outline(o, body, said, main, source.On);

        // The space inside. Words on a fill keep it as a number, and others get a smaller box.
        double In(string side, double usual) => OfficeXml.Number(source.OfBody(side), usual);
        double l = In("lIns", 91440), t = In("tIns", 45720), r = In("rIns", 91440), b = In("bIns", 45720);
        double turn = source.OfBody("vert") switch { null or "horz" => 0, "vert270" => -90, _ => 90 } + OfficeXml.Number(source.OfBody("rot"), 0) / 60000;
        if (turn is 90 or -90) place = place with { X = place.CenterX - place.H / 2, Y = place.CenterY - place.W / 2, W = place.H, H = place.W };
        // The words of a shape that hangs upside down hang too, but they never read from right to left.
        place = place with { Angle = place.Angle + turn + (place.FlipV ? 180 : 0), FlipH = false, FlipV = false };
        if (fill is null) place = place.Inner(l, t, r, b);
        else o.Inset = Math.Round((l + r) / 2 * _k);
        To(o, place);

        // PowerPoint lets words go over the edge of their box, and here they would get smaller.
        // The letters here can be a little wider, and a line must not break for that.
        double side = said.Align switch { TextAlign.Left or TextAlign.Justify => 0, TextAlign.Right => 1, _ => 0.5 };
        if (fill is null) Grow(o, o.W * 0.012, 0, side, 0);
        bool line = source.OfBody("wrap") == "none";
        var (wide, high) = SizeOf(o, line ? 100_000 : o.W - 2 * o.Inset);
        if (line && wide + 2 * o.Inset + 4 is var full && full > o.W) Grow(o, full - o.W, 0, side, 0);
        if (high + o.Inset is var needs && needs > o.H) Grow(o, 0, needs - o.H + 2, 0, o.VAlign switch { TextVAlign.Top => 0, TextVAlign.Bottom => 1, _ => 0.5 });
        if (source.OfBody("numCol") is { } columns && columns != "1") Note("Text in columns is in one column.");
        if (source.Body[0].E("prstTxWarp").A("prst") is { } warp && warp != "textNoShape") Note("Text that follows a curve is straight.");
        return o;
    }

    /// <summary>Makes an object larger. The part from 0 to 1 says how much of it goes to the left or up.</summary>
    static void Grow(CanvasObject o, double w, double h, double left, double up)
    {
        var box = TurnedBox.Of(o);
        var (x, y) = box.Out(box.W / 2 + w * (0.5 - left), box.H / 2 + h * (0.5 - up));
        (o.X, o.Y, o.W, o.H) = (Math.Round(x - (box.W + w) / 2, 1), Math.Round(y - (box.H + h) / 2, 1), Math.Round(box.W + w, 1), Math.Round(box.H + h, 1));
    }

    /// <summary>How much room the words take, near enough to know if they fit.</summary>
    static (double W, double H) SizeOf(CanvasObject o, double room)
    {
        double wide = 0, high = 0;
        int start = 0;
        var lines = o.Text.Split('\n');
        foreach (var line in lines)
        {
            using var format = new CanvasTextFormat { FontFamily = o.FontFamily, FontSize = (float)o.FontSize, FontWeight = new((ushort)o.ShownWeight), WordWrapping = room > 50_000 ? CanvasWordWrapping.NoWrap : CanvasWordWrapping.Wrap };
            var words = o.Case == TextCase.Upper ? line.ToUpperInvariant() : line;
            using var layout = new CanvasTextLayout(CanvasDevice.GetSharedDevice(), words.Length == 0 ? " " : words, format, (float)Math.Max(1, room - (o.List == TextList.None ? 0 : o.FontSize * 0.8)), 0);
            foreach (var m in o.Marks.Where(m => m.Size != 1))
                if (Math.Max(m.Start, start) is var from && Math.Min(m.End, start + words.Length) is var to && to > from) layout.SetFontSize(from - start, to - from, (float)(o.FontSize * m.Size));
            if (o.LetterSpacing != 0) layout.SetCharacterSpacing(0, words.Length, 0, (float)o.LetterSpacing, 0);
            wide = Math.Max(wide, layout.LayoutBounds.Width);
            high += layout.LayoutBounds.Height * o.LineSpacing;
            start += line.Length + 1;
        }
        return (wide, high + o.ParagraphSpacing * (lines.Length - 1));
    }

    Said? Read(XElement? body, Source source, double tight)
    {
        var paragraphs = new List<(string Text, List<(string Text, Type Type)> Runs, string Sign, bool IsNumber, int Level, TextAlign Align, double Lines, double Before, double After)>();
        var numbers = new int[9];
        foreach (var p in body.All("p"))
        {
            var own = p.E("pPr");
            int level = (int)Math.Clamp(own.N("lvl"), 0, 8);
            // The nearest place that says something wins.
            var from = new List<XElement?> { own };
            from.AddRange(source.Styles.Select(s => s.E($"lvl{level + 1}pPr")));
            int near = from.Count;
            from.AddRange(source.Usual.Select(s => s.E($"lvl{level + 1}pPr")));

            var runs = new List<(string Text, Type Type)>();
            foreach (var r in p.Kids())
            {
                if (r.Name.LocalName == "br") { runs.Add(("\n", TypeOf(r.E("rPr"), from, near, source))); continue; }
                if (r.Name.LocalName is not ("r" or "fld")) continue;
                var text = r.A("type") == "slidenum" ? $"{_number}" : Clean(r.E("t")?.Value ?? "");
                if (text.Length == 0) continue;
                var type = TypeOf(r.E("rPr"), from, near, source);
                if (r.E("rPr").N("baseline") is not 0 and var raised) (text, type) = Raised(text, type, raised > 0);
                runs.Add((text, type));
            }
            var words = string.Concat(runs.Select(r => r.Text));

            string sign = "";
            bool number = false;
            if (from.Select(f => f.Kids().FirstOrDefault(e => e.Name.LocalName is "buNone" or "buChar" or "buAutoNum" or "buBlip")).FirstOrDefault(e => e is not null) is { } bullet && words.Trim().Length > 0)
            {
                number = bullet.Name.LocalName == "buAutoNum";
                if (number)
                {
                    numbers[level] = numbers[level] == 0 ? (int)Math.Clamp(bullet.N("startAt", 1), 1, 9999) : numbers[level] + 1;
                    sign = Counted(bullet.A("type") ?? "", numbers[level]);
                }
                else if (bullet.Name.LocalName != "buNone") sign = bullet.A("char") is { Length: > 0 } c ? c.Trim().Length == 0 ? "" : c[0] < 0xE000 && !IsSymbol(from) ? c : "•" : "•";
            }
            if (!number) numbers[level] = 0;
            Array.Clear(numbers, level + 1, 8 - level);

            string? A(string name) => from.Select(f => f.A(name)).FirstOrDefault(v => v is not null);
            double size = runs.Count > 0 ? runs.Max(r => r.Type.Points) : TypeOf(p.E("endParaRPr"), from, near, source).Points;
            double Room(string name, bool isLine)
            {
                var e = from.Select(f => f.E(name)).FirstOrDefault(v => v is not null);
                if (e.E("spcPts") is { } points) return isLine ? points.N("val", 1200) / 100 / (size * 1.2) : points.N("val") / 100 * Point;
                return e.E("spcPct") is { } part ? isLine ? part.Part("val", 1) : part.Part("val") * size * 1.2 * Point : isLine ? 1 : 0;
            }
            var align = A("algn") switch { "ctr" => TextAlign.Center, "r" => TextAlign.Right, "just" or "dist" => TextAlign.Justify, _ => TextAlign.Left };
            paragraphs.Add((words, runs, sign, number, level, align, Room("lnSpc", true) - tight, Room("spcBef", false), Room("spcAft", false)));
        }
        // Empty lines at the end only move the others up.
        while (paragraphs.Count > 0 && paragraphs[^1].Text.Trim().Length == 0) paragraphs.RemoveAt(paragraphs.Count - 1);
        var full = paragraphs.Where(p => p.Text.Trim().Length > 0).ToList();
        if (full.Count == 0) return null;

        // The list of an object has one kind of sign and no levels. Other lists get their signs as letters.
        bool one = full.All(p => p.Sign.Length > 0 && p.IsNumber == full[0].IsNumber && p.Level == full[0].Level && !p.Text.Contains('\n')) && (!full[0].IsNumber || full[0].Sign == "1.");
        int least = full.Min(p => p.Level);
        var all = new System.Text.StringBuilder();
        var parts = new List<(int, int, Type)>();
        void Add(string text, Type type) { if (text.Length > 0) { parts.Add((all.Length, text.Length, type)); all.Append(text); } }
        for (int i = 0; i < paragraphs.Count; i++)
        {
            var p = paragraphs[i];
            if (i > 0) all.Append('\n');
            if (p.Runs.Count == 0) continue;
            if (!one && p.Sign.Length > 0) Add(new string('\u2003', p.Level - least) + p.Sign + "\u2002", p.Runs[0].Type with { Underline = false, Strike = false });
            else if (!one && p.Level > least) Add(new string('\u2003', p.Level - least), p.Runs[0].Type);
            foreach (var (text, type) in p.Runs) Add(text, type);
        }
        var most = full.GroupBy(p => p.Align).MaxBy(g => g.Sum(p => p.Text.Length))!.Key;
        if (full.Any(p => p.Align != most)) Note("Each text has one alignment for all of its lines.");
        double between = paragraphs.Count > 1 ? Enumerable.Range(1, paragraphs.Count - 1).Average(i => paragraphs[i].Before + paragraphs[i - 1].After) : 0;
        return new(all.ToString(), parts, most, full.Average(p => p.Lines), between, one ? full[0].IsNumber ? TextList.Numbers : TextList.Bullets : TextList.None);
    }

    static bool IsSymbol(List<XElement?> from) => from.Select(f => f.E("buFont").A("typeface")).FirstOrDefault(f => f is not null) is { } font && (font.StartsWith("Wingdings", StringComparison.OrdinalIgnoreCase) || font.StartsWith("Webdings", StringComparison.OrdinalIgnoreCase) || font == "Symbol");

    /// <summary>A line break of Office can be a vertical tab, and other control signs are no text.</summary>
    static string Clean(string text) => string.Concat(text.Select(c => c switch { '\v' or '\n' => "\n", '\t' => "\u2003", < ' ' => "", _ => c.ToString() }));

    static string Counted(string kind, int n)
    {
        string sign = kind switch
        {
            _ when kind.StartsWith("alphaLc", StringComparison.Ordinal) => Letters(n).ToLowerInvariant(), _ when kind.StartsWith("alphaUc", StringComparison.Ordinal) => Letters(n),
            _ when kind.StartsWith("romanLc", StringComparison.Ordinal) => Roman(n).ToLowerInvariant(), _ when kind.StartsWith("romanUc", StringComparison.Ordinal) => Roman(n), _ => $"{n}",
        };
        return kind.EndsWith("ParenBoth", StringComparison.Ordinal) ? $"({sign})" : kind.EndsWith("ParenR", StringComparison.Ordinal) ? $"{sign})" : kind.EndsWith("Plain", StringComparison.Ordinal) ? sign : $"{sign}.";
        static string Letters(int n) => new((char)('A' + (n - 1) % 26), (n - 1) / 26 + 1);
        static string Roman(int n)
        {
            var made = new System.Text.StringBuilder();
            foreach (var (value, letters) in new[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
                for (; n >= value; n -= value) made.Append(letters);
            return made.ToString();
        }
    }

    /// <summary>The number of a verse is often small and high. Numbers have signs of their own for that; other letters only get smaller.</summary>
    static (string Text, Type Type) Raised(string text, Type type, bool up)
    {
        const string high = "⁰¹²³⁴⁵⁶⁷⁸⁹", low = "₀₁₂₃₄₅₆₇₈₉";
        return text.All(c => char.IsAsciiDigit(c) || c == ' ') ? (string.Concat(text.Select(c => c == ' ' ? ' ' : (up ? high : low)[c - '0'])), type) : (text, type with { Points = type.Points * 0.66 });
    }

    Type TypeOf(XElement? run, List<XElement?> from, int near, Source source)
    {
        var on = source.On;
        var looks = from.Select(f => f.E("defRPr")).Prepend(run).ToList();
        string? A(string name) => looks.Select(l => l.A(name)).FirstOrDefault(v => v is not null);
        bool On(string name) => A(name) is "1" or "true" or "on";
        var link = run.E("hlinkClick");
        Color? color = link is not null && link.Link("id") is { Length: > 0 } && on.Theme.Colors.TryGetValue(on.Colors.GetValueOrDefault("hlink") ?? "hlink", out var blue) ? blue : null;
        for (int i = 0; color is null && i < looks.Count; i++)
        {
            // The style of the shape is nearer than what is usual for all text of the file.
            if (i > near && source.Own is { } own) color = own;
            else if (PaintOf(looks[i], on, null) is { Said: true } paint) color = paint.Color ?? Color.FromArgb(0, 0, 0, 0);
        }
        var face = looks.Select(l => l.E("latin").A("typeface")).FirstOrDefault(f => f is { Length: > 0 }) ?? "+mn-lt";
        var font = FontOf(face, on);
        _fonts.Add(font);
        return new(font, Math.Clamp(OfficeXml.Number(A("sz"), 1800) / 100, 1, 4000), On("b"), On("i"), link is not null && link.Link("id") is { Length: > 0 } || A("u") is { } u && u != "none", A("strike") is { } s && s != "noStrike",
            color ?? source.Own ?? ColorOf("tx1", on), A("cap") ?? "none", OfficeXml.Number(A("spc"), 0) / 100);
    }

    static Color ColorOf(string name, Sheet on) => on.Theme.Colors.TryGetValue(on.Colors.GetValueOrDefault(name) ?? name, out var c) ? c : Black;

    /// <summary>The letters that do not look as most of them do.</summary>
    static IEnumerable<TextMark> Marks(Said said, Type main, int weight)
    {
        foreach (var (start, length, type) in said.Runs)
        {
            if (type == main) continue;
            var (font, own) = Family(type.Font, type.Bold);
            var mark = new TextMark(start, length)
            {
                Weight = own != weight && (type.Bold != main.Bold || font == Family(main.Font, main.Bold).Name) ? own : null, Italic = type.Italic != main.Italic ? type.Italic : null, Underline = type.Underline != main.Underline ? type.Underline : null,
                Strike = type.Strike != main.Strike ? type.Strike : null, Color = type.Color != main.Color ? type.Color : null, Size = Math.Round(type.Points / main.Points, 3),
            };
            if (mark.Look != TextMark.Plain) yield return mark;
        }
    }

    static readonly Lazy<HashSet<string>> Families = new(() => new(CanvasTextFormat.GetSystemFontFamilies(), StringComparer.OrdinalIgnoreCase));
    static readonly (string End, int Weight)[] Weights = [(" ExtraLight", 200), (" Light", 300), (" Semilight", 350), (" Medium", 500), (" SemiBold", 600), (" Demi", 600), (" ExtraBold", 800), (" Black", 900), (" Heavy", 900), (" Thin", 100)];

    /// <summary>Office has "Calibri Light" as a font of its own, and Windows has it as a weight of Calibri.</summary>
    static (string Name, int Weight) Family(string font, bool bold)
    {
        if (!Families.Value.Contains(font))
            foreach (var (end, weight) in Weights)
                if (font.EndsWith(end, StringComparison.OrdinalIgnoreCase) && font[..^end.Length] is var family && Families.Value.Contains(family)) return (family, bold ? Math.Max(700, weight) : weight);
        // Bold in Office is 700. The app draws its own bold as 600, for fonts that have both.
        return (font, bold ? 700 : 400);
    }

    /// <summary>The line around the letters and their shadow. An object has one of each, so the longest part of the text says it for all.</summary>
    void Outline(CanvasObject o, XElement? body, Said said, Type main, Sheet on)
    {
        var look = body.All("p").SelectMany(p => p.All("r")).MaxBy(r => r.E("t")?.Value.Length ?? 0).E("rPr");
        if (look.E("ln") is { } line && EdgeOf(line, null, on) is { } edge) (o.StrokeWidth, o.StrokeColor) = (Math.Round(edge.Width * 96 / o.FontSize, 1), edge.Color);
        if (said.Runs.All(r => r.Type == main) && PaintOf(look, on, null).Use is { IsGradient: true } ramp) { o.TextFills = new[] { ramp }; o.TextColor = Color.FromArgb(0, o.TextColor.R, o.TextColor.G, o.TextColor.B); }
        if (look.E("effectLst", "outerShdw") is not { } shadow) return;
        double k = 96 / o.FontSize * _k;
        (o.Shadow, o.ShadowColor, o.ShadowAngle) = (true, ColorIn(shadow, on) ?? Color.FromArgb(128, 0, 0, 0), shadow.N("dir") / 60000);
        (o.ShadowDistance, o.ShadowBlur) = (Math.Round(shadow.N("dist") * k, 1), Math.Round(shadow.N("blurRad") * k, 1));
    }
}
