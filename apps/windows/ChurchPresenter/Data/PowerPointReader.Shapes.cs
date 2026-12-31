using System.Xml.Linq;
using Windows.UI;

namespace ChurchPresenter.Data;

// The shapes of a slide, in their order: from the back to the front.
sealed partial class PowerPointReader
{
    /// <summary>A box in the units of the file. It is turned by Angle about its center after the flips.</summary>
    readonly record struct Place(double X, double Y, double W, double H, double Angle = 0, bool FlipH = false, bool FlipV = false)
    {
        public double CenterX => X + W / 2;
        public double CenterY => Y + H / 2;
        TurnedBox Box => new(X, Y, W, H, Angle);

        /// <summary>The same place with other sides: each number is how far a side goes in. Less than 0 goes out.</summary>
        public Place Inner(double left, double top, double right, double bottom)
        {
            double w = Math.Max(1, W - left - right), h = Math.Max(1, H - top - bottom);
            var (x, y) = Box.Out(left + (W - left - right) / 2, top + (H - top - bottom) / 2);
            return this with { X = x - w / 2, Y = y - h / 2, W = w, H = h };
        }

        /// <summary>The place that a form needs, so that its points touch the sides of this one. The numbers are the ends of the form in a square from -1 to 1.</summary>
        public Place Around(double left, double top, double right, double bottom)
        {
            double w = W * 2 / (right - left), h = H * 2 / (bottom - top);
            return Inner(-(left + 1) / 2 * w, -(top + 1) / 2 * h, -(1 - right) / 2 * w, -(1 - bottom) / 2 * h);
        }
    }

    delegate Place Map(Place place);
    static readonly Map Same = p => p;
    /// <summary>More groups in groups than anybody makes.</summary>
    const int Deepest = 24;

    void To(CanvasObject o, Place p)
    {
        double w = p.W * _k, h = p.H * _k;
        (o.W, o.H) = (Math.Round(w, 1), Math.Round(h, 1));
        // An object has a least size, and its middle stays where it was.
        (o.X, o.Y) = (Math.Round(p.CenterX * _k - o.W / 2, 1), Math.Round(p.CenterY * _k - o.H / 2, 1));
        double turn = p.Angle % 360;
        o.Rotation = Math.Round(turn > 180 ? turn - 360 : turn <= -180 ? turn + 360 : turn, 2);
    }

    static CanvasObject Box(string name, Windows.Foundation.Rect at) => new() { Kind = CanvasKind.Shape, Name = name, X = at.X, Y = at.Y, W = at.Width, H = at.Height, Fill = default, Shadow = false };

    static Place? PlaceOf(XElement? xfrm) => xfrm.E("ext") is not { } size ? null
        : new(xfrm.E("off").N("x"), xfrm.E("off").N("y"), size.N("cx"), size.N("cy"), xfrm.N("rot") / 60000, xfrm.Yes("flipH") == true, xfrm.Yes("flipV") == true);

    /// <summary>How the children of a group come to their place: the group has a size of its own, and can be turned and flipped.</summary>
    static Map Within(XElement? xfrm, Map outer)
    {
        if (PlaceOf(xfrm) is not { } g) return outer;
        double cx = xfrm.E("chOff").N("x"), cy = xfrm.E("chOff").N("y"), cw = xfrm.E("chExt").N("cx"), ch = xfrm.E("chExt").N("cy");
        double sx = cw > 0 ? g.W / cw : 1, sy = ch > 0 ? g.H / ch : 1;
        return p =>
        {
            // A child that stands on its side is as wide as the group makes it high.
            bool side = Math.Abs((p.Angle % 180 + 180) % 180 - 90) < 45;
            double x = (p.CenterX - cx) * sx + g.X, y = (p.CenterY - cy) * sy + g.Y, w = p.W * (side ? sy : sx), h = p.H * (side ? sx : sy), turn = p.Angle;
            if (g.FlipH) (x, turn) = (2 * g.CenterX - x, -turn);
            if (g.FlipV) (y, turn) = (2 * g.CenterY - y, -turn);
            var (sin, cos) = Math.SinCos(g.Angle * Math.PI / 180);
            (x, y) = (g.CenterX + (x - g.CenterX) * cos - (y - g.CenterY) * sin, g.CenterY + (x - g.CenterX) * sin + (y - g.CenterY) * cos);
            return outer(new(x - w / 2, y - h / 2, w, h, turn + g.Angle, p.FlipH ^ g.FlipH, p.FlipV ^ g.FlipV));
        };
    }

    /// <param name="groupFill">The fill of the group, for a shape that takes that one.</param>
    /// <param name="within">The key of the group that the objects are in.</param>
    void Shapes(XElement? tree, Sheet on, Map map, XElement? groupFill, string? within, int depth)
    {
        if (depth > Deepest) return;
        foreach (var e in tree.Kids())
        {
            cancel.ThrowIfCancellationRequested();
            var facts = e.Kids().FirstOrDefault(k => k.Name.LocalName.StartsWith("nv", StringComparison.Ordinal)).E("cNvPr");
            if (facts.Yes("hidden") == true) continue;
            int first = _objects.Count;
            var name = facts.A("name")?.Trim() is { Length: > 0 } n ? n.Length > 60 ? n[..60] : n : "Object";
            switch (e.Name.LocalName)
            {
                case "sp": Shape(e, on, map, groupFill, name); break;
                case "cxnSp": Line(e, on, map, name); break;
                case "pic": Image(e, on, map, name); break;
                case "grpSp":
                    var own = e.E("grpSpPr");
                    var key = ObjectSelection.NewKey();
                    Shapes(e, on, Within(own.E("xfrm"), map), own.Kids().Any(k => k.Name.LocalName is "solidFill" or "gradFill" or "blipFill") ? own : groupFill, key, depth + 1);
                    Close(name, key, first);
                    break;
                case "graphicFrame": Frame(e, on, map, name, depth); break;
                case "contentPart": Note($"Ink is {LeftOut}."); break;
            }
            var made = _objects.Skip(first).ToList();
            foreach (var o in made.Where(o => o.Within.Length == 0)) o.Within = within ?? "";
            if (facts.A("id") is { } id && made.Count > 0) _byId[id] = made.Where(o => o.Within == (within ?? "")).ToList();
        }
    }

    /// <summary>Puts the objects from this place on in a group. One object needs none.</summary>
    void Close(string name, string key, int first)
    {
        var inside = _objects.Skip(first).Where(o => o.Within == key || o.Within.Length == 0).ToList();
        foreach (var o in inside) o.Within = inside.Count > 1 ? key : "";
        if (inside.Count > 1) _objects.Add(new() { Kind = CanvasKind.Group, Name = name, GroupKey = key, Shadow = false });
    }

    // ---- A shape and its words ----

    void Shape(XElement e, Sheet on, Map map, XElement? groupFill, string name)
    {
        var holder = e.E("nvSpPr", "nvPr", "ph");
        // A placeholder of a layout says where the words go. It is no object.
        if (holder is not null && on.Root.Name.LocalName != "sld") return;
        var above = holder is null ? [] : Placeholders(holder, on).ToList();
        var looks = above.Select(a => a.E("spPr")).Prepend(e.E("spPr")).ToList();
        if (looks.Select(l => PlaceOf(l.E("xfrm"))).FirstOrDefault(p => p is not null) is not { } raw) return;
        var place = map(raw);
        var style = e.E("style") ?? above.Select(a => a.E("style")).FirstOrDefault(s => s is not null);

        var paint = looks.Select(l => l.E("grpFill") is null ? PaintOf(l, on, null) : PaintOf(groupFill, on, null)).FirstOrDefault(p => p.Said);
        if (!paint.Said && style.E("fillRef") is { } named && (int)named.N("idx") is > 0 and var index)
            paint = (index > 1000 ? on.Theme.Backgrounds : on.Theme.Fills).ElementAtOrDefault(index % 1000 - 1) is { } ready ? PaintOf(ready, on, ColorIn(named, on), on.Theme.Part) : new(true, ColorIn(named, on) is { } plain ? FillUse.Of(plain) : null);
        var edge = EdgeOf(looks.Select(l => l.E("ln")).FirstOrDefault(l => l is not null), style, on);
        if (looks.Any(l => l.E("effectLst").Kids().Any() || l.E("sp3d") is not null)) Note($"Shadows, glows, reflections, and 3-D effects of shapes are {LeftOut}.");

        var form = looks.Select(l => l.Kids().FirstOrDefault(k => k.Name.LocalName is "prstGeom" or "custGeom")).FirstOrDefault(g => g is not null);
        var kind = form?.Name.LocalName == "custGeom" ? "custom" : form.A("prst") ?? "rect";
        if (kind is "line" or "straightConnector1") { if (edge is { } l) Stroke(place, l, name); return; }

        var body = e.E("txBody");
        var source = new Source(above.Select(a => a.E("txBody", "lstStyle")).Prepend(body.E("lstStyle")).ToList(), UsualText(holder, on),
            above.Select(a => a.E("txBody", "bodyPr")).Prepend(body.E("bodyPr")).ToList(), style.E("fontRef") is { } f ? ColorIn(f, on) : null, on);
        // A diagram says where its words go. Their turn is on top of the turn of the shape.
        var room = PlaceOf(e.E("txXfrm")) is { } other ? map(other with { Angle = other.Angle + raw.Angle }) : TextRoom(kind, place, form);
        int first = _objects.Count;
        bool plainBox = kind is "rect" or "roundRect" && edge is null && e.E("txXfrm") is null;
        double corner = kind == "roundRect" ? Corner(form, place) : 0;
        var words = Words(body, source, room, name, plainBox ? paint.Use : null, plainBox ? corner : 0);
        if ((paint.Use is not null || edge is not null) && !(plainBox && words is not null)) Drawn(kind, form, place, paint.Use, edge, name);
        if (words is null) return;
        // The group has the name of the shape.
        if (_objects.Count > first) (words.Name, _objects[^1].Name) = ($"{name}, words", $"{name}, form");
        _objects.Add(words);
        _texts.Add((words, holder.A("type") switch { "title" or "ctrTitle" => "title", "subTitle" or "body" or "obj" => "body", null => holder is null ? "other" : "body", _ => "small" }));
        if (_objects.Count - first > 1) Close(name, ObjectSelection.NewKey(), first);
    }

    /// <summary>The placeholders of the layout and the master that this one fills, the nearest first.</summary>
    static IEnumerable<XElement> Placeholders(XElement holder, Sheet on)
    {
        string type = holder.A("type") ?? "obj", index = holder.A("idx") ?? "";
        static string Kin(string type) => type switch { "ctrTitle" => "title", "subTitle" or "obj" or "tbl" or "chart" or "pic" or "media" or "clipArt" or "dgm" => "body", _ => type };
        for (var sheet = on.Under; sheet is not null; sheet = sheet.Under)
        {
            var all = sheet.Tree.All("sp").Concat(sheet.Tree.All("pic")).Select(s => (Shape: s, Holder: s.Kids().First().E("nvPr", "ph"))).Where(s => s.Holder is not null).ToList();
            bool layout = sheet.Root.Name.LocalName == "sldLayout";
            var found = (layout && index.Length > 0 ? all.Find(s => s.Holder.A("idx") == index).Shape : null) ?? all.Find(s => (s.Holder.A("type") ?? "obj") == type).Shape ?? all.Find(s => Kin(s.Holder.A("type") ?? "obj") == Kin(type)).Shape;
            if (found is null) continue;
            // The master is found by what the layout says that the place is for.
            if (layout && found.Kids().First().E("nvPr", "ph").A("type") is { } said) type = said;
            yield return found;
        }
    }

    /// <summary>What the master and the file say about the text of titles, bodies, and all others.</summary>
    List<XElement?> UsualText(XElement? holder, Sheet on)
    {
        var master = on;
        while (master.Under is not null) master = master.Under;
        var styles = master.Root.E("txStyles");
        return holder is null ? [_defaults, styles.E("otherStyle")]
            : [styles.E(holder.A("type") switch { "title" or "ctrTitle" => "titleStyle", "dt" or "ftr" or "sldNum" or "hdr" => "otherStyle", _ => "bodyStyle" }), _defaults];
    }

    /// <summary>The part of a form that its words can use.</summary>
    static Place TextRoom(string kind, Place p, XElement? form) => kind switch
    {
        "ellipse" or "flowChartConnector" or "wedgeEllipseCallout" or "cloud" or "cloudCallout" or "donut" => p.Inner(p.W * 0.146, p.H * 0.146, p.W * 0.146, p.H * 0.146),
        "roundRect" or "wedgeRoundRectCallout" when Math.Min(p.W, p.H) * Adjust(form, "adj", 16667) * 0.29 is var by => p.Inner(by, by, by, by),
        "diamond" or "flowChartDecision" => p.Inner(p.W / 4, p.H / 4, p.W / 4, p.H / 4),
        "triangle" or "flowChartExtract" => p.Inner(p.W / 4, p.H / 2, p.W / 4, 0),
        "rtTriangle" => p.Inner(p.W / 12, p.H * 7 / 12, p.W * 5 / 12, p.H / 12),
        "rightArrow" or "leftArrow" => p.Inner(0, p.H / 4, 0, p.H / 4), "upArrow" or "downArrow" => p.Inner(p.W / 4, 0, p.W / 4, 0),
        "star5" or "heart" or "hexagon" or "octagon" or "star8" or "star12" or "pentagon" => p.Inner(p.W * 0.2, p.H * 0.22, p.W * 0.2, p.H * 0.2),
        _ => p,
    };

    static double Adjust(XElement? form, string name, double usual)
    {
        var guide = form.E("avLst").All("gd").FirstOrDefault(g => g.A("name") == name || name == "adj" && g.A("name") == "adj1");
        return (guide.A("fmla") is { } f && f.StartsWith("val ", StringComparison.Ordinal) ? OfficeXml.Number(f[4..], usual) : usual) / 100_000;
    }

    double Corner(XElement? form, Place p) => Math.Round(Math.Min(p.W, p.H) * _k * Math.Clamp(Adjust(form, "adj", 16667), 0, 0.5), 1);

    // ---- The forms ----

    /// <summary>Adds a form with its fill and its border: one of the forms of the app when there is one, or else a picture of it.</summary>
    void Drawn(string kind, XElement? form, Place place, FillUse? fill, Edge? edge, string name)
    {
        var o = Box(name, default);
        double side = Math.Min(place.W, place.H);
        switch (kind)
        {
            case "rect" or "flowChartProcess" or "flowChartPredefinedProcess" or "actionButtonBlank": break;
            case "roundRect": o.CornerRadius = Corner(form, place); break;
            case "flowChartAlternateProcess": o.CornerRadius = side * _k / 6; break;
            case "flowChartTerminator": o.CornerRadius = side * _k / 2; break;
            case "ellipse" or "flowChartConnector": o.Form = ShapeForm.Ellipse; break;
            case "diamond" or "flowChartDecision" when Math.Abs(place.W - place.H) < side / 50: (o.Form, o.Points, place) = (ShapeForm.Polygon, 4, place with { Angle = place.Angle + 45 }); break;
            case "triangle" or "flowChartExtract" when Adjust(form, "adj", 50000) == 0.5: Points(ShapeForm.Polygon, 3); break;
            case "pentagon": Points(ShapeForm.Polygon, 5); break;
            case "heptagon": Points(ShapeForm.Polygon, 7); break;
            case "star4" or "star5" or "star6" or "star7" or "star8" or "star10" or "star12" or "star16" or "star24":
                int points = int.Parse(kind[4..], System.Globalization.CultureInfo.InvariantCulture);
                double usual = 0.9 * Math.Cos(Math.PI / points), inner = 2 * Adjust(form, "adj", points switch { 4 => 12500, 5 => 19098, 6 => 28868, 7 => 34601, 10 => 42533, _ => 37500 });
                Points(ShapeForm.Star, points);
                o.Depth = Math.Clamp((usual - inner) / (usual - 0.15), 0, 1);
                break;
            case "heart":
                o.Form = ShapeForm.Heart;
                place = Upright().Around(-0.9735, -0.88, 0.9735, 0.9);
                break;
            case "donut" when Math.Abs(place.W - place.H) < side / 50: (o.Form, o.Depth) = (ShapeForm.Ring, Math.Clamp((Adjust(form, "adj", 25000) - 0.04) / 0.44, 0, 1)); break;
            case "plus" or "mathPlus" when Math.Abs(place.W - place.H) < side / 50: (o.Form, o.Depth) = (ShapeForm.Cross, Math.Clamp((1 - 2 * Adjust(form, "adj", 25000) - 0.08) / 0.62, 0, 1)); break;
            case "trapezoid" when !place.FlipV: (o.Form, o.Depth) = (ShapeForm.Trapezoid, Math.Clamp(2 * Adjust(form, "adj", 25000) * side / place.W / 0.95, 0, 1)); break;
            case "parallelogram" or "flowChartInputOutput" when !place.FlipH && !place.FlipV:
                (o.Form, o.Depth) = (ShapeForm.Parallelogram, Math.Clamp((kind == "parallelogram" ? Adjust(form, "adj", 25000) * side / place.W : 0.2) / 0.9, 0, 1)); break;
            default:
                if (PathOf(kind, form, place) is { } path) { Draw(path, kind + form, place, fill, edge, name); return; }
                Note("A form that is not in this app shows as a box.");
                break;
        }
        To(o, place);
        Paint(o, fill);
        if (edge is { } line)
        {
            (o.StrokeWidth, o.StrokeColor, o.StrokePlace) = (Math.Round(line.Width, 1), line.Color, BorderPlace.Center);
            if (o.Form is ShapeForm.Box or ShapeForm.Ellipse) (o.StrokeDash, o.StrokeGap) = (Math.Round(line.Dash), Math.Round(line.Gap));
        }
        _objects.Add(o);

        void Points(ShapeForm which, int count)
        {
            (o.Form, o.Points) = (which, count);
            double wide = Enumerable.Range(0, count).Max(i => Math.Sin(2 * Math.PI * i / count)), low = Enumerable.Range(0, count).Max(i => -Math.Cos(2 * Math.PI * i / count));
            place = Upright();
            // A star of the app has a point at the top, and a polygon with an odd number of points has one at the bottom.
            place = which == ShapeForm.Star ? place.Around(-wide, -1, wide, low) : (place with { Angle = place.Angle + 180 }).Around(-wide, -low, wide, 1);
        }

        // These forms have the same left and right side, so one that hangs upside down has half a turn.
        Place Upright() => place with { Angle = place.FlipV ? place.Angle + 180 : place.Angle, FlipV = false };
    }

    // ---- Lines ----

    void Line(XElement e, Sheet on, Map map, string name)
    {
        var look = e.E("spPr");
        if (PlaceOf(look.E("xfrm")) is not { } raw || EdgeOf(look.E("ln"), e.E("style"), on) is not { } edge) return;
        var place = map(raw);
        var form = look.E("prstGeom");
        if (form.A("prst") is { } kind && kind is not ("line" or "straightConnector1") && PathOf(kind, form, place) is { } path) { Draw(path, kind + form, place, null, edge, name); return; }
        int first = _objects.Count;
        Stroke(place, edge, $"{name}, line");
        foreach (var (end, atEnd) in new[] { (look.E("ln", "headEnd"), false), (look.E("ln", "tailEnd"), true) })
            if (end.A("type") is { } type && type != "none") Tip(place, edge, name, atEnd, type is "oval" or "diamond");
        if (_objects.Count - first > 1) Close(name, ObjectSelection.NewKey(), first); else _objects[first].Name = name;
    }

    /// <summary>The two ends of a line in output pixels. It goes from corner to corner of its place.</summary>
    ((double X, double Y) From, (double X, double Y) To) Ends(Place p)
    {
        var box = new TurnedBox(p.X * _k, p.Y * _k, p.W * _k, p.H * _k, p.Angle);
        double x = p.FlipH ? box.W : 0, y = p.FlipV ? box.H : 0;
        return (box.Out(x, y), box.Out(box.W - x, box.H - y));
    }

    void Stroke(Place place, Edge edge, string name)
    {
        if (edge.Dash > 0) { Draw(new Pen().Part(false, true).M(0, 0).L(place.W * _k, place.H * _k), "line", place, null, edge, name); return; }
        var (a, b) = Ends(place);
        double long_ = Math.Max(1, Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)));
        AddBar((a.X + b.X) / 2, (a.Y + b.Y) / 2, long_, edge, Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI, name);
    }

    /// <summary>A line is a flat box. An object is at least 8 pixels high, so a thin line is a stripe in the middle of a box with no color.</summary>
    void AddBar(double x, double y, double length, Edge edge, double angle, string name)
    {
        var o = Box(name, default);
        double high = Math.Max(8, edge.Width);
        (o.W, o.H, o.Rotation) = (Math.Round(length, 1), Math.Round(high, 1), Math.Round(angle, 2));
        (o.X, o.Y) = (Math.Round(x - o.W / 2, 1), Math.Round(y - o.H / 2, 1));
        var clear = Color.FromArgb(0, edge.Color.R, edge.Color.G, edge.Color.B);
        double from = (1 - edge.Width / high) / 2;
        if (from <= 0) o.Fill = edge.Color;
        else o.Fills = new[] { new FillUse(FillKind.Linear) { Angle = 90, Stops = new ColorStop[] { new(0, clear), new(from, clear), new(from, edge.Color), new(1 - from, edge.Color), new(1 - from, clear), new(1, clear) } } };
        _objects.Add(o);
    }

    void Tip(Place place, Edge edge, string name, bool atEnd, bool round)
    {
        var (a, b) = Ends(place);
        if (!atEnd) (a, b) = (b, a);
        double size = Math.Max(10, edge.Width * 3), angle = Math.Atan2(b.Y - a.Y, b.X - a.X);
        var o = Box($"{name}, end", default);
        // A triangle fills three quarters of its square, its point is at the end of the line, and without a turn it points down.
        (o.Form, o.Points, o.Fill) = (round ? ShapeForm.Ellipse : ShapeForm.Polygon, 3, edge.Color);
        (o.W, o.H) = round ? (size, size) : (Math.Round(size / 0.866, 1), Math.Round(size / 0.75, 1));
        double back = round ? 0 : o.H / 2;
        (o.X, o.Y, o.Rotation) = (Math.Round(b.X - Math.Cos(angle) * back - o.W / 2, 1), Math.Round(b.Y - Math.Sin(angle) * back - o.H / 2, 1), Math.Round((angle * 180 / Math.PI + 270) % 360, 2));
        _objects.Add(o);
    }

    // ---- Tables, diagrams and charts ----

    void Frame(XElement e, Sheet on, Map map, string name, int depth)
    {
        var data = e.E("graphic", "graphicData");
        if (PlaceOf(e.E("xfrm")) is not { } raw) return;
        if (data.E("tbl") is { } table) { Table(table, on, map, raw, name); return; }
        if (data.E("relIds") is { } ids)
        {
            // The file keeps a drawing of a diagram beside its data.
            if (ids.Link("dm") is { } dm && on.Part.Links.TryGetValue(dm, out var link) && parts.Find(link.Target)?.Root.Descendants().FirstOrDefault(d => d.Name.LocalName == "dataModelExt").A("relId") is { } id
                && on.Part.Links.TryGetValue(id, out var drawn) && parts.Find(drawn.Target) is { } drawing)
            {
                int first = _objects.Count;
                var key = ObjectSelection.NewKey();
                Shapes(drawing.Root.E("spTree"), on with { Part = drawing with { Root = on.Root } }, p => map(p with { X = p.X + raw.X, Y = p.Y + raw.Y }), null, key, depth + 1);
                Close(name, key, first);
                return;
            }
            Note($"SmartArt that has no drawing in the file is {LeftOut}.");
            return;
        }
        if (data?.Descendants().FirstOrDefault(d => d.Name.LocalName == "pic") is { } still) { Image(still, on, map, name); return; }
        Note(data.A("uri")?.Contains("chart", StringComparison.OrdinalIgnoreCase) == true ? $"Charts are {LeftOut}. Save them in PowerPoint as pictures to keep them." : $"Objects of other programs are {LeftOut}.");
    }

    XElement? _tableStyles;

    /// <summary>A table is a group: a box with words for each cell, and lines on top of them.</summary>
    void Table(XElement table, Sheet on, Map map, Place at, string name)
    {
        var facts = table.E("tblPr");
        _tableStyles ??= parts.Find("ppt/tableStyles.xml")?.Root ?? new XElement("none");
        var style = _tableStyles.All("tblStyle").FirstOrDefault(s => s.A("styleId") == facts.E("tableStyleId")?.Value.Trim());
        double[] columns = table.E("tblGrid").All("gridCol").Select(c => Math.Max(1, c.N("w"))).ToArray();
        var rows = table.All("tr").ToList();
        if (columns.Length == 0 || rows.Count == 0 || columns.Length * rows.Count > 2000) return;
        double[] highs = rows.Select(r => Math.Max(1, r.N("h"))).ToArray();
        // A row is as high as its words need, and the file can say less than that.
        for (int r = 0; r < rows.Count; r++)
            foreach (var (cell, c) in rows[r].All("tc").Take(columns.Length).Select((cell, c) => (cell, c)).Where(p => p.cell.N("rowSpan", 1) <= 1 && p.cell.Yes("hMerge") != true && p.cell.Yes("vMerge") != true))
                if (WordsOf(cell, r, c, new(0, 0, columns.Skip(c).Take((int)Math.Clamp(cell.N("gridSpan", 1), 1, 100)).Sum(), 1), true) is { } needs) highs[r] = Math.Max(highs[r], needs.H / _k + cell.E("tcPr").N("marT", 45720) + cell.E("tcPr").N("marB", 45720));
        double X(int c) => at.X + columns.Take(c).Sum();
        double Y(int r) => at.Y + highs.Take(r).Sum();
        // The lines that lie between the cells: across[r, c] is above row r, and down[r, c] is left of column c.
        var across = new Edge?[rows.Count + 1, columns.Length];
        var down = new Edge?[rows.Count, columns.Length + 1];
        int first = _objects.Count;
        var key = ObjectSelection.NewKey();

        for (int r = 0; r < rows.Count; r++)
        {
            var cells = rows[r].All("tc").ToList();
            for (int c = 0; c < Math.Min(cells.Count, columns.Length); c++)
            {
                var cell = cells[c];
                if (cell.Yes("hMerge") == true || cell.Yes("vMerge") == true) continue;
                int wide = (int)Math.Clamp(cell.N("gridSpan", 1), 1, columns.Length - c), high = (int)Math.Clamp(cell.N("rowSpan", 1), 1, rows.Count - r);
                var own = cell.E("tcPr");
                var zones = ZonesOf(cell, r, c);
                var fill = FillOf(own, zones);
                Edge? Side(string mine, string outer, string inner, bool isOuter)
                {
                    if (own.E(mine) is { } line) return EdgeOf(line, null, on);
                    foreach (var z in zones)
                        if ((z.E("tcStyle", "tcBdr", isOuter ? outer : inner) ?? (z.E("tcStyle", "tcBdr", outer) is { } o && z?.Name.LocalName != "wholeTbl" ? o : null)) is { } b) return b.E("ln") is { } l ? EdgeOf(l, null, on) : EdgeOf(null, b, on);
                    return null;
                }
                for (int i = c; i < c + wide; i++) { across[r, i] = Side("lnT", "top", "insideH", r == 0) ?? across[r, i]; across[r + high, i] = Side("lnB", "bottom", "insideH", r + high == rows.Count); }
                for (int i = r; i < r + high; i++) { down[i, c] = Side("lnL", "left", "insideV", c == 0) ?? down[i, c]; down[i, c + wide] = Side("lnR", "right", "insideV", c + wide == columns.Length); }

                var place = map(new(X(c), Y(r), X(c + wide) - X(c), Y(r + high) - Y(r)));
                var words = WordsOf(cell, r, c, place, false);
                if (words is null)
                {
                    if (fill.Use is null) continue;
                    To(words = Box($"Row {r + 1}, column {c + 1}", default), place);
                    Paint(words, fill.Use);
                }
                else _texts.Add((words, "small"));
                _objects.Add(words);
            }
        }
        for (int r = 0; r <= rows.Count; r++) Bars(columns.Length, i => across[r, i], (a, b) => new(X(a), Y(r), X(b) - X(a), 0));
        for (int c = 0; c <= columns.Length; c++) Bars(rows.Count, i => down[i, c], (a, b) => new(X(c), Y(a), 0, Y(b) - Y(a)));
        Close(name, key, first);

        // What the style says for this place, the strongest first.
        List<XElement?> ZonesOf(XElement cell, int r, int c)
        {
            var zones = new List<XElement?>();
            void Zone(bool here, string zone) { if (here) zones.Add(style.E(zone)); }
            Zone(facts.Yes("firstRow") == true && r == 0, "firstRow");
            Zone(facts.Yes("lastRow") == true && r + Math.Max(1, cell.N("rowSpan", 1)) >= rows.Count, "lastRow");
            Zone(facts.Yes("firstCol") == true && c == 0, "firstCol");
            Zone(facts.Yes("lastCol") == true && c + Math.Max(1, cell.N("gridSpan", 1)) >= columns.Length, "lastCol");
            int band = r - (facts.Yes("firstRow") == true ? 1 : 0), column = c - (facts.Yes("firstCol") == true ? 1 : 0);
            Zone(facts.Yes("bandRow") == true && band >= 0, band % 2 == 0 ? "band1H" : "band2H");
            Zone(facts.Yes("bandCol") == true && column >= 0, column % 2 == 0 ? "band1V" : "band2V");
            zones.Add(style.E("wholeTbl"));
            return zones;
        }

        Paints FillOf(XElement? own, List<XElement?> zones)
        {
            var fill = PaintOf(own, on, null);
            foreach (var z in zones) if (!fill.Said) fill = PaintOf(z.E("tcStyle", "fill"), on, null);
            return fill;
        }

        CanvasObject? WordsOf(XElement cell, int r, int c, Place place, bool measure)
        {
            var own = cell.E("tcPr");
            var zones = ZonesOf(cell, r, c);
            var type = zones.Select(z => z.E("tcTxStyle")).ToList();
            var body = new XElement("bodyPr", new XAttribute("lIns", own.A("marL") ?? "91440"), new XAttribute("rIns", own.A("marR") ?? "91440"), new XAttribute("tIns", own.A("marT") ?? "45720"), new XAttribute("bIns", own.A("marB") ?? "45720"),
                new XAttribute("anchor", own.A("anchor") ?? "t"), new XAttribute("vert", own.A("vert") ?? "horz"));
            var bold = type.Select(t => t.A("b")).FirstOrDefault(b => b is not null) == "on"
                ? new XElement("lstStyle", Enumerable.Range(1, 9).Select(i => new XElement($"lvl{i}pPr", new XElement("defRPr", new XAttribute("b", "1"))))) : null;
            var source = new Source(new[] { bold }, UsualText(null, on), new[] { body }, type.Select(t => ColorIn(t, on)).FirstOrDefault(t => t is not null), on);
            return Words(cell.E("txBody"), source, place, $"Row {r + 1}, column {c + 1}", measure ? null : FillOf(own, zones).Use, 0);
        }

        // Pieces with the same look are one line.
        void Bars(int count, Func<int, Edge?> of, Func<int, int, Place> place)
        {
            for (int from = 0, to; from < count; from = to)
            {
                for (to = from + 1; to < count && of(to) == of(from); to++) { }
                if (of(from) is { } edge) Stroke(map(place(from, to)), edge, "Line");
            }
        }
    }
}
