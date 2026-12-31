using System.Xml.Linq;
using Windows.UI;

namespace ChurchPresenter.Data;

// Colors, fills, lines and fonts, and where a shape takes them from.
sealed partial class PowerPointReader
{
    /// <summary>The theme of a PowerPoint file: its colors, its two fonts and its ready-made fills and lines.</summary>
    sealed record OfficeTheme(PowerPointParts.Part? Part, IReadOnlyDictionary<string, Color> Colors, string Major, string Minor, IReadOnlyList<XElement> Fills, IReadOnlyList<XElement> Lines, IReadOnlyList<XElement> Backgrounds)
    {
        public static readonly OfficeTheme Usual = new(null, new Dictionary<string, Color>
        {
            ["dk1"] = Hex("000000"), ["lt1"] = Hex("FFFFFF"), ["dk2"] = Hex("44546A"), ["lt2"] = Hex("E7E6E6"), ["accent1"] = Hex("4472C4"), ["accent2"] = Hex("ED7D31"), ["accent3"] = Hex("A5A5A5"),
            ["accent4"] = Hex("FFC000"), ["accent5"] = Hex("5B9BD5"), ["accent6"] = Hex("70AD47"), ["hlink"] = Hex("0563C1"), ["folHlink"] = Hex("954F72"),
        }, "Calibri Light", "Calibri", [], [], []);
    }

    readonly Dictionary<string, OfficeTheme> _themes = new(StringComparer.OrdinalIgnoreCase);

    OfficeTheme ThemeOf(PowerPointParts.Part part)
    {
        if (_themes.TryGetValue(part.Name, out var known)) return known;
        var e = part.Root.E("themeElements");
        var colors = new Dictionary<string, Color>(OfficeTheme.Usual.Colors);
        foreach (var c in e.E("clrScheme").Kids()) if (Plain(c.Kids().FirstOrDefault()) is { } color) colors[c.Name.LocalName] = color;
        string Font(string which, string usual) => e.E("fontScheme", which, "latin").A("typeface") is { Length: > 0 } f && f[0] != '+' ? f : usual;
        List<XElement> List(string name) => e.E("fmtScheme", name).Kids().ToList();
        return _themes[part.Name] = new(part, colors, Font("majorFont", OfficeTheme.Usual.Major), Font("minorFont", OfficeTheme.Usual.Minor), List("fillStyleLst"), List("lnStyleLst"), List("bgFillStyleLst"));
    }

    // ---- Colors ----

    static Color Hex(string s) => s.Length == 6 && uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var v) ? Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v) : Color.FromArgb(255, 0, 0, 0);

    /// <summary>A color that needs no theme; null for one that does.</summary>
    static Color? Plain(XElement? c) => c?.Name.LocalName switch
    {
        "srgbClr" => Hex(c.A("val") ?? ""),
        "sysClr" => c.A("lastClr") is { } last ? Hex(last) : c.A("val") == "window" ? White : Black,
        "scrgbClr" => Color.FromArgb(255, ToByte(FromLinear(c.Part("r"))), ToByte(FromLinear(c.Part("g"))), ToByte(FromLinear(c.Part("b")))),
        "hslClr" => FromHsl(c.N("hue") / 60000 / 360, c.Part("sat"), c.Part("lum")),
        "prstClr" => Named(c.A("val") ?? "black"),
        _ => null,
    };

    static readonly Lazy<Dictionary<string, Color>> Names = new(() => typeof(Microsoft.UI.Colors).GetProperties().Where(p => p.PropertyType == typeof(Color)).ToDictionary(p => p.Name, p => (Color)p.GetValue(null)!, StringComparer.OrdinalIgnoreCase));
    /// <summary>Office writes "dkBlue", "ltGray" and "medPurple" for the names of the web.</summary>
    static Color Named(string name)
    {
        foreach (var (few, all) in new[] { ("dk", "dark"), ("lt", "light"), ("med", "medium") })
            if (name.Length > few.Length && name.StartsWith(few, StringComparison.Ordinal) && char.IsUpper(name[few.Length])) { name = all + name[few.Length..]; break; }
        return Names.Value.TryGetValue(name.Replace("Grey", "Gray"), out var c) ? c : Black;
    }

    /// <summary>The color in an element such as solidFill, or null when it has none.</summary>
    /// <param name="own">The color that a ready-made fill of the theme leaves open.</param>
    static Color? ColorIn(XElement? holder, Sheet on, Color? own = null)
    {
        var e = holder.Kids().FirstOrDefault(c => c.Name.LocalName.EndsWith("Clr", StringComparison.Ordinal));
        if (e is null) return null;
        Color? color = Plain(e);
        if (e.Name.LocalName == "schemeClr")
        {
            var name = e.A("val") ?? "";
            color = name == "phClr" ? own : on.Theme.Colors.TryGetValue(on.Colors.GetValueOrDefault(name) ?? name, out var c) ? c : null;
        }
        return color is { } found ? Changed(found, e.Kids()) : null;
    }

    static Color Changed(Color color, IEnumerable<XElement> changes)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0, a = color.A / 255.0;
        void Hsl(Func<(double H, double S, double L), (double H, double S, double L)> change)
        {
            var (h, s, l) = change(ToHsl(r, g, b));
            var c = FromHsl(h, Math.Clamp(s, 0, 1), Math.Clamp(l, 0, 1));
            (r, g, b) = (c.R / 255.0, c.G / 255.0, c.B / 255.0);
        }
        void Light(Func<double, double> change) => (r, g, b) = (FromLinear(change(ToLinear(r))), FromLinear(change(ToLinear(g))), FromLinear(change(ToLinear(b))));
        foreach (var e in changes)
        {
            double v = e.Part("val", 1);
            switch (e.Name.LocalName)
            {
                case "alpha": a = v; break;
                case "alphaMod": a *= v; break;
                case "alphaOff": a += v; break;
                case "lumMod": Hsl(c => (c.H, c.S, c.L * v)); break;
                case "lumOff": Hsl(c => (c.H, c.S, c.L + v)); break;
                case "lum": Hsl(c => (c.H, c.S, v)); break;
                case "satMod": Hsl(c => (c.H, c.S * v, c.L)); break;
                case "satOff": Hsl(c => (c.H, c.S + v, c.L)); break;
                case "sat": Hsl(c => (c.H, v, c.L)); break;
                case "hueMod": Hsl(c => (c.H * v, c.S, c.L)); break;
                case "hueOff": Hsl(c => (c.H + e.N("val") / 60000 / 360, c.S, c.L)); break;
                case "shade": Light(c => c * v); break;
                case "tint": Light(c => c * v + 1 - v); break;
                case "inv": Light(c => 1 - c); break;
                case "gray": double y = 0.2126 * r + 0.7152 * g + 0.0722 * b; (r, g, b) = (y, y, y); break;
            }
        }
        return Color.FromArgb(ToByte(a), ToByte(r), ToByte(g), ToByte(b));
    }

    static byte ToByte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
    static double ToLinear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    static double FromLinear(double v) => (v = Math.Clamp(v, 0, 1)) <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;

    static (double H, double S, double L) ToHsl(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min;
        if (d < 1e-9) return (0, 0, l);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h / 6, l > 0.5 ? d / (2 - max - min) : d / (max + min), l);
    }

    static Color FromHsl(double h, double s, double l)
    {
        h -= Math.Floor(h);
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        double Of(double t) => (t -= Math.Floor(t)) < 1 / 6.0 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2 / 3.0 ? p + (q - p) * (2 / 3.0 - t) * 6 : p;
        return Color.FromArgb(255, ToByte(Of(h + 1 / 3.0)), ToByte(Of(h)), ToByte(Of(h - 1 / 3.0)));
    }

    static Color Mixed(Color a, Color b, double part) => Color.FromArgb((byte)(a.A + (b.A - a.A) * part), (byte)(a.R + (b.R - a.R) * part), (byte)(a.G + (b.G - a.G) * part), (byte)(a.B + (b.B - a.B) * part));

    // ---- Fills ----

    /// <summary>What an element says about its fill. Said is false when it says nothing, and then another place counts. No Use with Said is no fill.</summary>
    readonly record struct Paints(bool Said, FillUse? Use)
    {
        public Color? Color => Use?.Color ?? (Use?.Stops is { Count: > 0 } s ? s[0].Color : null);
    }

    /// <param name="holder">What has the fill as a child, or the fill itself.</param>
    /// <param name="part">The part that a picture comes from; null for the one of the sheet.</param>
    Paints PaintOf(XElement? holder, Sheet on, Color? own, PowerPointParts.Part? part = null)
    {
        static bool Is(XElement e) => e.Name.LocalName is "solidFill" or "gradFill" or "blipFill" or "pattFill" or "noFill";
        var e = holder is not null && Is(holder) ? holder : holder.Kids().FirstOrDefault(Is);
        switch (e?.Name.LocalName)
        {
            case "solidFill": return new(true, ColorIn(e, on, own) is { A: > 0 } c ? FillUse.Of(c) : null);
            case "pattFill": return new(true, FillUse.Of(Mixed(ColorIn(e.E("bgClr"), on, own) ?? White, ColorIn(e.E("fgClr"), on, own) ?? Black, 0.5)));
            case "gradFill":
                var stops = e.E("gsLst").All("gs").Select(s => new ColorStop(Math.Clamp(s.Part("pos"), 0, 1), ColorIn(s, on, own) ?? White)).OrderBy(s => s.At).ToArray();
                if (stops.Length == 0) return new(true, null);
                if (stops.Length == 1) return new(true, FillUse.Of(stops[0].Color));
                if (e.E("path") is not { } path) return new(true, new(FillKind.Linear) { Stops = stops, Angle = Math.Round(e.E("lin").N("ang") / 60000, 1) });
                var to = path.E("fillToRect");
                // The two sides can say different points, and then the first one counts.
                static double Middle(double from, double end) => end < from ? from : (from + end) / 2;
                double x = Middle(to.Part("l"), 1 - to.Part("r")), y = Middle(to.Part("t"), 1 - to.Part("b"));
                // From the middle to the farthest side.
                return new(true, new(FillKind.Radial) { Stops = stops, X = Math.Clamp(x, 0, 1), Y = Math.Clamp(y, 0, 1), Reach = Math.Round(Math.Sqrt(2) * 2 * Math.Max(Math.Max(x, 1 - x), Math.Max(y, 1 - y)), 2) });
            case "blipFill":
                if (Picture(e, part ?? on.Part, on, own) is not { } picture) return new(true, null);
                return new(true, new(FillKind.Picture) { Name = picture.Key, Scale = e.E("tile") is null ? PictureScale.Stretch : PictureScale.Fill, Opacity = OpacityOf(e) });
            case "noFill": return new(true, null);
            default: return default;
        }
    }

    /// <summary>Gives a box or a text object its fill.</summary>
    static void Paint(CanvasObject o, FillUse? fill)
    {
        if (fill is null) return;
        if (fill.IsOnlyColor) o.Fill = fill.Color!.Value; else o.Fills = new[] { fill };
    }

    /// <summary>A line or a border: its width in output pixels, its color, and its dashes.</summary>
    readonly record struct Edge(double Width, Color Color, double Dash, double Gap);

    /// <summary>The border of a shape, or null for none. The shape says it itself, or takes one of the theme by its number.</summary>
    Edge? EdgeOf(XElement? line, XElement? style, Sheet on)
    {
        var named = style.E("lnRef");
        int index = (int)named.N("idx") - 1;
        var ready = index >= 0 && index < on.Theme.Lines.Count ? on.Theme.Lines[index] : null;
        var paint = PaintOf(line, on, null);
        if (!paint.Said && index >= 0) paint = ready is null ? new(true, ColorIn(named, on) is { } c ? FillUse.Of(c) : null) : PaintOf(ready, on, ColorIn(named, on));
        if (paint.Color is not { A: > 0 } color) return null;
        double width = Math.Clamp(line.N("w", ready.N("w", 9525)) * _k, 1, 200);
        var dash = (line.E("prstDash") ?? ready.E("prstDash")).A("val");
        double on_ = dash switch { null or "solid" => 0, "dot" or "sysDot" => width, "lgDash" or "lgDashDot" or "lgDashDotDot" => 8 * width, "dash" or "dashDot" => 4 * width, _ => 3 * width };
        return new(width, color, on_, on_ == 0 ? 0 : dash is "dot" or "sysDot" or "sysDash" or "sysDashDot" ? width : 3 * width);
    }

    readonly HashSet<string> _fonts = new(StringComparer.OrdinalIgnoreCase);

    static string FontOf(string face, Sheet on) => face.StartsWith("+mj", StringComparison.Ordinal) ? on.Theme.Major : face.StartsWith('+') ? on.Theme.Minor : face;
}
