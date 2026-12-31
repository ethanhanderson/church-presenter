using System.Numerics;
using System.Xml.Linq;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Data;

// Forms that no object of the app has: arrows, callouts, triangles with a right angle, and drawings by hand. They become pictures.
sealed partial class PowerPointReader
{
    /// <summary>The lines of a form, in output pixels from the top left corner of its place.</summary>
    sealed class Pen
    {
        readonly List<(char Op, double[] At)> _steps = [];
        readonly List<(int From, bool Fills, bool Strokes)> _parts = [(0, true, true)];
        double _x, _y, _startX, _startY;
        /// <summary>For a form that is written in units of its own.</summary>
        public Vector2 Scale { get; set; } = Vector2.One;

        /// <summary>What comes next is filled, has a line, or both.</summary>
        public Pen Part(bool fills, bool strokes) { if (_parts[^1].From == _steps.Count) _parts.RemoveAt(_parts.Count - 1); _parts.Add((_steps.Count, fills, strokes)); return this; }
        public Pen M(double x, double y) { (_startX, _startY) = (x, y); return Step('M', x, y); }
        public Pen L(params double[] at) { for (int i = 0; i + 1 < at.Length; i += 2) Step('L', at[i], at[i + 1]); return this; }
        public Pen C(double a, double b, double c, double d, double x, double y) => Step('C', a, b, c, d, x, y);
        public Pen Q(double a, double b, double x, double y) => Step('Q', a, b, x, y);
        public Pen Z() { Step('Z', _startX, _startY); return this; }

        /// <summary>An arc from the last point. The angles are in degrees and go as the hands of a clock.</summary>
        public Pen A(double rx, double ry, double start, double sweep)
        {
            if (rx <= 0 || ry <= 0 || sweep == 0) return this;
            // Office measures an angle as the eye sees it, and an ellipse is drawn by the angle in its circle.
            double Of(double degrees) { double a = degrees * Math.PI / 180, turns = Math.Round(a / (2 * Math.PI)) * 2 * Math.PI; return Math.Atan2(rx * Math.Sin(a), ry * Math.Cos(a)) + turns; }
            double from = Of(start), to = Of(start + sweep), by = to - from;
            by = Math.Abs(sweep) >= 360 ? Math.Sign(sweep) * 2 * Math.PI : by - Math.Round((by - sweep * Math.PI / 180) / (2 * Math.PI)) * 2 * Math.PI;
            double cx = _x - rx * Math.Cos(from), cy = _y - ry * Math.Sin(from);
            _steps.Add(('A', [cx, cy, rx, ry, from, by]));
            (_x, _y) = (cx + rx * Math.Cos(from + by), cy + ry * Math.Sin(from + by));
            return this;
        }

        Pen Step(char op, params double[] at) { _steps.Add((op, at)); (_x, _y) = (at[^2], at[^1]); return this; }

        public IEnumerable<(CanvasGeometry Form, bool Fills, bool Strokes)> Make(CanvasDevice device)
        {
            for (int i = 0; i < _parts.Count; i++)
            {
                using var path = new CanvasPathBuilder(device);
                bool open = false;
                double x = 0, y = 0;
                foreach (var (op, at) in _steps.Take(i + 1 < _parts.Count ? _parts[i + 1].From : _steps.Count).Skip(_parts[i].From))
                {
                    Vector2 P(int n) => new((float)at[n], (float)at[n + 1]);
                    if (op == 'Z') { if (open) path.EndFigure(CanvasFigureLoop.Closed); open = false; (x, y) = (at[0], at[1]); continue; }
                    if (op == 'M') { if (open) path.EndFigure(CanvasFigureLoop.Open); path.BeginFigure(P(0)); open = true; continue; }
                    if (!open) { path.BeginFigure((float)x, (float)y); open = true; }
                    if (op == 'L') path.AddLine(P(0));
                    else if (op == 'C') path.AddCubicBezier(P(0), P(2), P(4));
                    else if (op == 'Q') path.AddQuadraticBezier(P(0), P(2));
                    else path.AddArc(P(0), (float)at[2], (float)at[3], (float)at[4], (float)at[5]);
                }
                if (open) path.EndFigure(CanvasFigureLoop.Open);
                using var form = CanvasGeometry.CreatePath(path);
                yield return (form.Transform(Matrix3x2.CreateScale(Scale)), _parts[i].Fills, _parts[i].Strokes);
            }
        }
    }

    /// <summary>The path of a form by its name in Office, or null for one that is not here.</summary>
    Pen? PathOf(string kind, XElement? form, Place place)
    {
        double w = place.W * _k, h = place.H * _k, s = Math.Min(w, h);
        double Adj(int number, double usual) => Adjust(form, $"adj{number}", usual);
        var p = new Pen();
        switch (kind)
        {
            case "custom": return Custom(form!, place);
            case "triangle" or "flowChartExtract": return p.M(0, h).L(w * Math.Clamp(Adjust(form, "adj", 50000), 0, 1), 0, w, h).Z();
            case "flowChartMerge": return p.M(0, 0).L(w, 0, w / 2, h).Z();
            case "rtTriangle": return p.M(0, h).L(0, 0, w, h).Z();
            case "parallelogram" or "flowChartInputOutput": { double x = kind == "parallelogram" ? s * Adjust(form, "adj", 25000) : w / 5; return p.M(0, h).L(x, 0, w, 0, w - x, h).Z(); }
            case "trapezoid" or "flowChartManualOperation":
                if (kind != "trapezoid") return p.M(0, 0).L(w, 0, w * 0.8, h, w * 0.2, h).Z();
                { double x = s * Adjust(form, "adj", 25000); return p.M(0, h).L(x, 0, w - x, 0, w, h).Z(); }
            case "hexagon" or "flowChartPreparation": { double x = kind == "hexagon" ? s * Adjust(form, "adj", 25000) : w / 5; return p.M(0, h / 2).L(x, 0, w - x, 0, w, h / 2, w - x, h, x, h).Z(); }
            case "octagon" or "plaque" or "snip2DiagRect" or "snip2SameRect" or "snip1Rect" or "round1Rect" or "round2SameRect" or "round2DiagRect":
            {
                // Each corner is square, cut or round.
                double a = s * (kind == "octagon" ? Adjust(form, "adj", 29289) : kind is "plaque" or "snip1Rect" or "round1Rect" ? Adjust(form, "adj", 16667) : Adj(1, kind == "snip2DiagRect" ? 0 : 16667)), b = s * Adj(2, kind == "snip2DiagRect" ? 16667 : 0);
                bool round = kind.StartsWith("round", StringComparison.Ordinal);
                var (tl, tr, br, bl) = kind switch { "octagon" or "plaque" => (a, a, a, a), "snip1Rect" or "round1Rect" => (0, a, 0, 0), "snip2DiagRect" or "round2DiagRect" => (a, b, a, b), _ => (a, a, b, b) };
                void Corner(double r, double x, double y, double toX, double toY, double start) { p.L(x, y); if (r <= 0) return; if (round) p.A(r, r, start, 90); else if (kind == "plaque") p.A(r, r, start - 90, -90); else p.L(toX, toY); }
                p.M(0, h - bl);
                Corner(tl, 0, tl, tl, 0, 180); Corner(tr, w - tr, 0, w, tr, 270); Corner(br, w, h - br, w - br, h, 0); Corner(bl, bl, h, 0, h - bl, 90);
                return p.Z();
            }
            case "homePlate" or "flowChartOffpageConnector":
                if (kind != "homePlate") return p.M(0, 0).L(w, 0, w, h * 0.8, w / 2, h, 0, h * 0.8).Z();
                { double x = w - s * Adjust(form, "adj", 50000); return p.M(0, 0).L(x, 0, w, h / 2, x, h, 0, h).Z(); }
            case "diamond" or "flowChartDecision": return p.M(0, h / 2).L(w / 2, 0, w, h / 2, w / 2, h).Z();
            case "donut" or "noSmoking":
            {
                double thick = s * Adjust(form, "adj", kind == "donut" ? 25000 : 18750), rx = w / 2 - thick, ry = h / 2 - thick;
                p.M(0, h / 2).A(w / 2, h / 2, 180, 360).Z();
                if (kind == "donut") return p.M(thick, h / 2).A(rx, ry, 180, -360).Z();
                // The bar goes from corner to corner, so the hole has two halves.
                double way = Math.Atan2(h, w), half = Math.Asin(Math.Clamp(thick / 2 / Math.Min(rx, ry), 0, 1));
                foreach (double at in new[] { way + half, way + Math.PI + half })
                {
                    double a = at * 180 / Math.PI, t = Real(a, rx, ry), sweep = 180 - 2 * half * 180 / Math.PI;
                    p.M(w / 2 + rx * Math.Cos(t), h / 2 + ry * Math.Sin(t)).A(rx, ry, a, sweep).Z();
                }
                return p;
            }
            case "cube" or "bevel":
            {
                double d = s * Adjust(form, "adj", kind == "cube" ? 25000 : 12500);
                if (kind == "cube") return p.M(0, d).L(d, 0, w, 0, w, h - d, w - d, h, 0, h).Z().Part(false, true).M(0, d).L(w - d, d, w - d, h).M(w - d, d).L(w, 0);
                return p.M(0, 0).L(w, 0, w, h, 0, h).Z().Part(false, true).M(d, d).L(w - d, d, w - d, h - d, d, h - d).Z().M(0, 0).L(d, d).M(w, 0).L(w - d, d).M(w, h).L(w - d, h - d).M(0, h).L(d, h - d);
            }
            case "smileyFace":
                p.M(0, h / 2).A(w / 2, h / 2, 180, 360).Z().Part(false, true);
                foreach (double x in new[] { 0.35, 0.65 }) p.M(w * (x - 0.052), h * 0.35).A(w * 0.052, h * 0.052, 180, 360).Z();
                return p.M(w * 0.23, h * (0.765 - 0.04653)).Q(w / 2, h * (0.765 + 0.14), w * 0.77, h * (0.765 - 0.04653));
            case "sun":
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    (double X, double Y) At(double r, double turn) => (w / 2 * (1 + r * Math.Cos(a + turn)), h / 2 * (1 + r * Math.Sin(a + turn)));
                    var (tip, one, two) = (At(1, 0), At(0.62, -0.22), At(0.62, 0.22));
                    p.M(tip.X, tip.Y).L(one.X, one.Y, two.X, two.Y).Z();
                }
                return p.M(w / 4, h / 2).A(w / 4, h / 4, 180, 360).Z();
            case "wave": { double d = h * Adj(1, 12500); return p.M(0, d).C(w / 3, d - d * 10 / 3, w * 2 / 3, d + d * 10 / 3, w, d).L(w, h - d).C(w * 2 / 3, h - d + d * 10 / 3, w / 3, h - d - d * 10 / 3, 0, h - d).Z(); }
            case "quadArrow":
            {
                double shaft = s * Adj(1, 22500) / 2, head = s * Adj(2, 22500), tip = s * Adj(3, 22500), x = w / 2, y = h / 2;
                return p.M(0, y).L(tip, y - head, tip, y - shaft, x - shaft, y - shaft, x - shaft, tip, x - head, tip, x, 0, x + head, tip, x + shaft, tip, x + shaft, y - shaft, w - tip, y - shaft, w - tip, y - head)
                    .L(w, y, w - tip, y + head, w - tip, y + shaft, x + shaft, y + shaft, x + shaft, h - tip, x + head, h - tip, x, h, x - head, h - tip, x - shaft, h - tip, x - shaft, y + shaft, tip, y + shaft, tip, y + head).Z();
            }
            case "borderCallout1" or "accentCallout1" or "callout1" or "accentBorderCallout1":
                p.Part(true, kind.Contains("order", StringComparison.Ordinal)).M(0, 0).L(w, 0, w, h, 0, h).Z().Part(false, true).M(w * Adj(2, -8333), h * Adj(1, 18750)).L(w * Adj(4, -38333), h * Adj(3, 112500));
                return kind.StartsWith("accent", StringComparison.Ordinal) ? p.M(w * Adj(2, -8333), 0).L(w * Adj(2, -8333), h) : p;
            case "chevron": { double x = s * Adjust(form, "adj", 50000); return p.M(0, 0).L(w - x, 0, w, h / 2, w - x, h, 0, h, x, h / 2).Z(); }
            case "rightArrow" or "leftArrow" or "upArrow" or "downArrow" or "notchedRightArrow" or "leftRightArrow" or "upDownArrow":
            {
                bool tall = kind is "upArrow" or "downArrow" or "upDownArrow", both = kind is "leftRightArrow" or "upDownArrow";
                double l = tall ? h : w, t = tall ? w : h, head = Math.Min(s * Adj(2, 50000), both ? l / 2 : l), half = t * Math.Clamp(Adj(1, 50000), 0, 1) / 2, notch = kind == "notchedRightArrow" ? half * head / (t / 2) : 0;
                // The arrow that goes to the right; the others are the same one with other sides.
                var at = new List<(double X, double Y)>();
                if (both) at.AddRange(new[] { (0, t / 2), (head, 0), (head, t / 2 - half) }); else at.Add((0, t / 2 - half));
                at.AddRange(new[] { (l - head, t / 2 - half), (l - head, 0), (l, t / 2), (l - head, t), (l - head, t / 2 + half) });
                if (both) at.AddRange(new[] { (head, t / 2 + half), (head, t) }); else at.Add((0, t / 2 + half));
                if (notch > 0) at.Add((notch, t / 2));
                var turned = at.Select(q => kind switch { "leftArrow" => (l - q.X, q.Y), "downArrow" => (q.Y, q.X), "upArrow" => (q.Y, l - q.X), "upDownArrow" => (q.Y, q.X), _ => q }).ToList();
                p.M(turned[0].Item1, turned[0].Item2);
                foreach (var (x, y) in turned.Skip(1)) p.L(x, y);
                return p.Z();
            }
            case "wedgeRectCallout" or "wedgeRoundRectCallout" or "wedgeEllipseCallout":
            {
                double tx = w * (0.5 + Adj(1, -20833)), ty = h * (0.5 + Adj(2, 62500));
                if (kind == "wedgeEllipseCallout")
                {
                    // The tail starts 11 degrees to each side of the way to its end.
                    double way = Math.Atan2((ty - h / 2) * w, (tx - w / 2) * h) * 180 / Math.PI, from = way + 11, a = from * Math.PI / 180;
                    double Seen(double t) => Math.Atan2(h * Math.Sin(t), w * Math.Cos(t)) * 180 / Math.PI;
                    double first = Seen(a), last = Seen((way - 11) * Math.PI / 180), sweep = (last - first + 720) % 360;
                    return p.M(tx, ty).L(w / 2 * (1 + Math.Cos(a)), h / 2 * (1 + Math.Sin(a))).A(w / 2, h / 2, first, sweep).Z();
                }
                double r = kind == "wedgeRectCallout" ? 0 : s * Adj(3, 16667), dx = tx - w / 2, dy = ty - h / 2;
                bool flat = Math.Abs(dx * h) > Math.Abs(dy * w);
                double x0 = dx < 0 ? w / 6 : w * 7 / 12, x1 = dx < 0 ? w * 5 / 12 : w * 5 / 6, y0 = dy < 0 ? h / 6 : h * 7 / 12, y1 = dy < 0 ? h * 5 / 12 : h * 5 / 6;
                p.M(0, r).A(r, r, 180, 90);
                if (!flat && dy < 0) p.L(x0, 0, tx, ty, x1, 0);
                p.L(w - r, 0).A(r, r, 270, 90);
                if (flat && dx > 0) p.L(w, y0, tx, ty, w, y1);
                p.L(w, h - r).A(r, r, 0, 90);
                if (!flat && dy >= 0) p.L(x1, h, tx, ty, x0, h);
                p.L(r, h).A(r, r, 90, 90);
                if (flat && dx <= 0) p.L(0, y1, tx, ty, 0, y0);
                return p.Z();
            }
            case "frame": { double x = s * Adjust(form, "adj1", 12500); return p.M(0, 0).L(w, 0, w, h, 0, h).Z().M(x, x).L(x, h - x, w - x, h - x, w - x, x).Z(); }
            case "halfFrame": { double a = s * Adj(1, 33333), b = s * Adj(2, 33333); return p.M(0, 0).L(w, 0, w - a * w / h, a, b, a, b, h - b * h / w, 0, h).Z(); }
            case "corner": { double a = s * Adj(1, 50000), b = s * Adj(2, 50000); return p.M(0, 0).L(b, 0, b, h - a, w, h - a, w, h, 0, h).Z(); }
            case "plus" or "mathPlus": { double x = kind == "plus" ? s * Adjust(form, "adj", 25000) : s * 0.38, y = x; return p.M(0, y).L(x, y, x, 0, w - x, 0, w - x, y, w, y, w, h - y, w - x, h - y, w - x, h, x, h, x, h - y, 0, h - y).Z(); }
            case "mathMinus": return p.M(w * 0.13, h * 0.38).L(w * 0.87, h * 0.38, w * 0.87, h * 0.62, w * 0.13, h * 0.62).Z();
            case "mathEqual": return p.M(w * 0.13, h * 0.2).L(w * 0.87, h * 0.2, w * 0.87, h * 0.44, w * 0.13, h * 0.44).Z().M(w * 0.13, h * 0.56).L(w * 0.87, h * 0.56, w * 0.87, h * 0.8, w * 0.13, h * 0.8).Z();
            case "lightningBolt": return Scaled(p.M(8472, 0).L(12860, 6080, 11050, 6797, 16577, 12007, 14767, 12877, 21600, 21600, 10012, 14915, 12222, 13987, 5022, 9705, 7602, 8382, 0, 3890).Z(), w / 21600, h / 21600);
            case "arc":
            {
                // The line is only the arc, and the fill goes to the middle.
                double a = Angle(1, 270), b = Angle(2, 0);
                p.Part(true, false);
                Start(a).A(w / 2, h / 2, a, Sweep(a, b)).L(w / 2, h / 2).Z().Part(false, true);
                return Start(a).A(w / 2, h / 2, a, Sweep(a, b));
            }
            case "pie" or "pieWedge" or "chord":
            {
                if (kind == "pieWedge") return p.M(0, h).A(w, h, 180, 90).L(w, h).Z();
                double a = Angle(1, kind == "pie" ? 0 : 45), b = Angle(2, 270);
                Start(a).A(w / 2, h / 2, a, Sweep(a, b));
                return kind == "pie" ? p.L(w / 2, h / 2).Z() : p.Z();
            }
            case "blockArc":
            {
                double a = Angle(1, 180), b = Angle(2, 0), thick = s * Math.Clamp(Adj(3, 25000), 0, 0.5), sweep = Sweep(a, b), end = Real(b, w / 2 - thick, h / 2 - thick);
                Start(a).A(w / 2, h / 2, a, sweep);
                return p.L(w / 2 + (w / 2 - thick) * Math.Cos(end), h / 2 + (h / 2 - thick) * Math.Sin(end)).A(w / 2 - thick, h / 2 - thick, b, -sweep).Z();
            }
            case "can" or "flowChartMagneticDisk":
            {
                double r = kind == "can" ? s * Adjust(form, "adj", 25000) / 2 : h / 6;
                return p.M(0, r).A(w / 2, r, 180, -180).L(w, h - r).A(w / 2, r, 0, 180).Z().M(0, r).A(w / 2, r, 180, 180).A(w / 2, r, 0, 180).Z();
            }
            case "flowChartDelay": return p.M(0, 0).L(w / 2, 0).A(w / 2, h / 2, 270, 180).L(0, h).Z();
            case "flowChartDocument": return p.M(0, 0).L(w, 0, w, h * 0.802).C(w / 2, h * 0.802, w / 2, h * 1.1, 0, h * 0.934).Z();
            case "foldedCorner": { double x = s * Adjust(form, "adj", 16667); return p.M(0, 0).L(w, 0, w, h - x, w - x, h, 0, h).Z().M(w - x, h).L(w - x * 0.8, h - x * 0.8, w, h - x); }
            case "cloud" or "cloudCallout":
                p.M(3900, 14370);
                foreach (var (rx, ry, a, b) in new[] { (6753, 9190, -11429249, 7426832), (5333, 7267, -8646143, 5396714), (4365, 5945, -8748475, 5983381), (4857, 6595, -7859164, 7034504), (5333, 7273, -4722533, 6541615), (6775, 9220, -2776035, 7816140), (5785, 7867, 37501, 6842000), (6752, 9215, 1347096, 6910353), (7720, 10543, 3974558, 4542661), (4360, 5918, -16496525, 8804134), (4345, 5945, -14809710, 9151131) }) p.A(rx, ry, a / 60000.0, b / 60000.0);
                return Scaled(p.Z(), w / 43200, h / 43200);
            case "leftBracket" or "rightBracket" or "bracketPair":
            {
                double r = kind == "bracketPair" ? s * Adjust(form, "adj", 16667) : Math.Min(h / 2, s * Adjust(form, "adj", 8333)), rx = kind == "bracketPair" ? r : w;
                p.Part(false, true);
                if (kind != "rightBracket") p.M(rx, h).A(rx, r, 90, 90).L(0, r).A(rx, r, 180, 90);
                if (kind != "leftBracket") p.M(w - rx, 0).A(rx, r, 270, 90).L(w, h - r).A(rx, r, 0, 90);
                return p;
            }
            case "leftBrace" or "rightBrace":
            {
                double r = Math.Min(h / 4, s * Adj(1, 8333)), m = h * Adj(2, 50000);
                p.Part(false, true);
                return kind == "leftBrace" ? p.M(w, h).A(w / 2, r, 90, 90).L(w / 2, m + r).A(w / 2, r, 0, -90).A(w / 2, r, 90, -90).L(w / 2, r).A(w / 2, r, 180, 90)
                    : p.M(0, 0).A(w / 2, r, 270, 90).L(w / 2, m - r).A(w / 2, r, 180, -90).A(w / 2, r, 270, -90).L(w / 2, h - r).A(w / 2, r, 0, 90);
            }
            case "teardrop": return p.M(0, h / 2).A(w / 2, h / 2, 180, 90).Q(w * 0.75, 0, w, 0).Q(w, h * 0.25, w, h / 2).A(w / 2, h / 2, 0, 90).A(w / 2, h / 2, 90, 90).Z();
            case "moon": { double x = w * Adjust(form, "adj", 50000); return p.M(w, h).A(w, h / 2, 90, 180).C(w - (w - x) * 1.33, h * 0.25, w - (w - x) * 1.33, h * 0.75, w, h).Z(); }
            case "bentConnector2": return p.Part(false, true).M(0, 0).L(w, 0, w, h);
            case "bentConnector3" or "bentConnector4" or "bentConnector5": { double x = w * Adj(1, 50000); return p.Part(false, true).M(0, 0).L(x, 0, x, h, w, h); }
            case "curvedConnector2": return p.Part(false, true).M(0, 0).C(w / 2, 0, w, h / 2, w, h);
            case "curvedConnector3" or "curvedConnector4" or "curvedConnector5": { double x = w * Adj(1, 50000); return p.Part(false, true).M(0, 0).C(x / 2, 0, x, h / 4, x, h / 2).C(x, h * 0.75, (w + x) / 2, h, w, h); }
        }
        return null;

        double Angle(int number, double usual) => Adj(number, usual * 60000) * 100_000 / 60000;
        static double Sweep(double a, double b) => (b - a + 720) % 360 is var way && way == 0 ? 360 : way;
        static double Real(double degrees, double rx, double ry) { double a = degrees * Math.PI / 180; return Math.Atan2(rx * Math.Sin(a), ry * Math.Cos(a)); }
        Pen Start(double a) { double t = Real(a, w / 2, h / 2); return p.M(w / 2 * (1 + Math.Cos(t)), h / 2 * (1 + Math.Sin(t))); }
        static Pen Scaled(Pen pen, double x, double y) { pen.Scale = new((float)x, (float)y); return pen; }
    }

    // ---- Forms that the file draws itself ----

    /// <summary>A path of the file. Its numbers can be formulas with the size of the shape.</summary>
    Pen? Custom(XElement form, Place place)
    {
        double w = place.W, h = place.H, s = Math.Min(w, h), l = Math.Max(w, h);
        var known = new Dictionary<string, double>
        {
            ["l"] = 0, ["t"] = 0, ["w"] = w, ["r"] = w, ["h"] = h, ["b"] = h, ["hc"] = w / 2, ["vc"] = h / 2, ["ss"] = s, ["ls"] = l, ["cd4"] = 5400000, ["cd2"] = 10800000, ["3cd4"] = 16200000, ["cd8"] = 2700000, ["3cd8"] = 8100000, ["5cd8"] = 13500000, ["7cd8"] = 18900000,
        };
        foreach (int n in new[] { 2, 3, 4, 5, 6, 8, 10, 12, 16, 32 }) (known[$"wd{n}"], known[$"hd{n}"], known[$"ssd{n}"]) = (w / n, h / n, s / n);
        double V(string? word) => word is null ? 0 : known.TryGetValue(word, out var v) ? v : OfficeXml.Number(word, 0);
        foreach (var g in form.E("avLst").All("gd").Concat(form.E("gdLst").All("gd")).Take(5000))
        {
            var f = (g.A("fmla") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double A(int n) => V(f.ElementAtOrDefault(n));
            double Turn(double a) => a / 60000 * Math.PI / 180;
            double made = f.ElementAtOrDefault(0) switch
            {
                "val" => A(1), "*/" => A(1) * A(2) / A(3), "+-" => A(1) + A(2) - A(3), "+/" => (A(1) + A(2)) / A(3), "?:" => A(1) > 0 ? A(2) : A(3), "abs" => Math.Abs(A(1)), "max" => Math.Max(A(1), A(2)), "min" => Math.Min(A(1), A(2)),
                "pin" => A(2) < A(1) ? A(1) : A(2) > A(3) ? A(3) : A(2), "mod" => Math.Sqrt(A(1) * A(1) + A(2) * A(2) + A(3) * A(3)), "sqrt" => Math.Sqrt(A(1)), "sin" => A(1) * Math.Sin(Turn(A(2))), "cos" => A(1) * Math.Cos(Turn(A(2))), "tan" => A(1) * Math.Tan(Turn(A(2))),
                "at2" => Math.Atan2(A(2), A(1)) * 180 / Math.PI * 60000, "cat2" => A(1) * Math.Cos(Math.Atan2(A(3), A(2))), "sat2" => A(1) * Math.Sin(Math.Atan2(A(3), A(2))), _ => 0,
            };
            if (g.A("name") is { } name) known[name] = double.IsFinite(made) ? made : 0;
        }
        var pen = new Pen();
        int steps = 0;
        foreach (var path in form.E("pathLst").All("path"))
        {
            // A path can have a size of its own.
            double kx = path.N("w") is > 0 and var pw ? w / pw * _k : _k, ky = path.N("h") is > 0 and var ph ? h / ph * _k : _k;
            pen.Part(path.A("fill") != "none", path.Yes("stroke") != false);
            foreach (var step in path.Kids())
            {
                if (++steps > 100_000) return null;
                var at = step.All("pt").SelectMany(p => new[] { V(p.A("x")) * kx, V(p.A("y")) * ky }).ToArray();
                switch (step.Name.LocalName)
                {
                    case "moveTo" when at.Length == 2: pen.M(at[0], at[1]); break;
                    case "lnTo" when at.Length == 2: pen.L(at); break;
                    case "cubicBezTo" when at.Length == 6: pen.C(at[0], at[1], at[2], at[3], at[4], at[5]); break;
                    case "quadBezTo" when at.Length == 4: pen.Q(at[0], at[1], at[2], at[3]); break;
                    case "arcTo": pen.A(V(step.A("wR")) * kx, V(step.A("hR")) * ky, V(step.A("stAng")) / 60000, V(step.A("swAng")) / 60000); break;
                    case "close": pen.Z(); break;
                }
            }
        }
        return steps > 0 ? pen : null;
    }

    // ---- From a path to a picture ----

    /// <summary>The pictures of forms by all that they are drawn from, and how far each one goes over the sides of its place: less than 0 is out at the left and the top.</summary>
    readonly Dictionary<string, (string Key, double Left, double Top, double Right, double Bottom)> _forms = [];
    /// <summary>The largest side of a picture of a form, in pixels.</summary>
    const double LargestForm = 3840;

    void Draw(Pen path, string key, Place place, FillUse? fill, Edge? edge, string name)
    {
        if (fill is null && edge is null) return;
        double w = place.W * _k, h = place.H * _k;
        // The same form is often on each slide.
        key = FormattableString.Invariant($"{key}|{w:0.#}|{h:0.#}|{place.FlipH}|{place.FlipV}|{edge}|{fill?.Kind}|{fill?.Color}|{fill?.Angle}|{fill?.X}|{fill?.Y}|{fill?.Reach}|{fill?.Name}|{fill?.Opacity}|{string.Join(',', fill?.Stops ?? [])}");
        if (!_forms.TryGetValue(key, out var made))
        {
            var device = CanvasDevice.GetSharedDevice();
            var all = path.Make(device).ToList();
            // The tail of a callout goes out of the place of its shape, and half of a line is outside too.
            double room = Math.Ceiling((edge?.Width ?? 0) * 0.75) + 1, left = 0, top = 0, right = w, bottom = h;
            foreach (var b in all.Select(a => a.Form.ComputeBounds())) (left, top, right, bottom) = (Math.Min(left, b.Left), Math.Min(top, b.Top), Math.Max(right, b.Right), Math.Max(bottom, b.Bottom));
            // The numbers of a file can be anything.
            (left, top, right, bottom) = (Math.Max(left, -SlideSize.Most) - room, Math.Max(top, -SlideSize.Most) - room, Math.Min(right, w + SlideSize.Most) + room, Math.Min(bottom, h + SlideSize.Most) + room);
            if (place.FlipH) (left, right) = (w - right, w - left);
            if (place.FlipV) (top, bottom) = (h - bottom, h - top);
            double scale = Math.Min(2, LargestForm / Math.Max(right - left, bottom - top));
            using var target = new CanvasRenderTarget(device, (float)Math.Max(1, right - left), (float)Math.Max(1, bottom - top), (float)(96 * scale));
            using (var ds = target.CreateDrawingSession())
            {
                ds.Clear(Color.FromArgb(0, 0, 0, 0));
                ds.Transform = Matrix3x2.CreateScale(place.FlipH ? -1 : 1, place.FlipV ? -1 : 1, new((float)w / 2, (float)h / 2)) * Matrix3x2.CreateTranslation((float)-left, (float)-top);
                using var picture = fill is { Kind: FillKind.Picture } && _media.Find(m => m.Key == fill.Name) is { Kind: MediaKind.Image } file ? Load(file.Path) : null;
                using ICanvasBrush? brush = fill is null ? null : BrushOf(device, fill, w, h, picture);
                foreach (var (form, fills, strokes) in all)
                    using (form)
                    {
                        if (fills && brush is not null) ds.FillGeometry(form, brush);
                        if (!strokes || edge is not { } line) continue;
                        using var style = new CanvasStrokeStyle { LineJoin = CanvasLineJoin.Round };
                        if (line.Dash > 0) style.CustomDashStyle = [(float)(line.Dash / line.Width), (float)(line.Gap / line.Width)];
                        ds.DrawGeometry(form, line.Color, (float)line.Width, style);
                    }
            }
            made = _forms[key] = (Save(target).Key, left, top, right - w, bottom - h);
        }
        var o = new CanvasObject { Kind = CanvasKind.Media, Name = name, MediaFile = made.Key, Shadow = false };
        To(o, place.Inner(made.Left / _k, made.Top / _k, -made.Right / _k, -made.Bottom / _k));
        _objects.Add(o);
    }

    static ICanvasBrush BrushOf(CanvasDevice device, FillUse fill, double w, double h, CanvasBitmap? picture)
    {
        if (picture is not null) return new CanvasImageBrush(device, picture) { SourceRectangle = picture.Bounds, Transform = Matrix3x2.CreateScale((float)(w / picture.Bounds.Width), (float)(h / picture.Bounds.Height)), Opacity = (float)fill.Opacity, Interpolation = CanvasImageInterpolation.HighQualityCubic };
        if (!fill.IsGradient) return new CanvasSolidColorBrush(device, fill.Color ?? Color.FromArgb(0, 0, 0, 0));
        var stops = fill.Stops.Select(s => new CanvasGradientStop((float)s.At, s.Color)).ToArray();
        var middle = new Vector2((float)(w * fill.X), (float)(h * fill.Y));
        if (fill.Kind == FillKind.Radial) return new CanvasRadialGradientBrush(device, stops) { Center = middle, RadiusX = (float)(w / 2 * fill.Reach), RadiusY = (float)(h / 2 * fill.Reach) };
        double a = fill.Angle * Math.PI / 180, x = Math.Cos(a), y = Math.Sin(a);
        var way = new Vector2((float)x, (float)y) * (float)((Math.Abs(w * x) + Math.Abs(h * y)) / 2);
        return new CanvasLinearGradientBrush(device, stops) { StartPoint = middle - way, EndPoint = middle + way };
    }
}
