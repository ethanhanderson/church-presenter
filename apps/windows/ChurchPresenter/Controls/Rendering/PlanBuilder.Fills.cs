using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using static ChurchPresenter.Data.ShaderCatalog;
using Microsoft.UI;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering;

// The fills of a box, of words and of a border. A color and a gradient stand still, so they become part of one texture. A picture, a video
// and a shader draw on an area, and then the form of the thing cuts them.
sealed partial class PlanBuilder
{
    /// <summary>Something that can have fills.</summary>
    /// <param name="Area">What a picture or a shader covers.</param>
    /// <param name="Flat">The thing in one color or in a gradient, or null when it cannot have the gradient itself. In white it is what cuts a picture.</param>
    sealed record Surface(Rect Area, Func<Color, Ramp?, PlanItem?> Flat)
    {
        /// <summary>The corners of a plain box, which needs nothing to cut a picture.</summary>
        public double? Radius { get; init; }
        /// <summary>The step of a material; null for something that cannot have one.</summary>
        public Func<Effect, ShaderValues, EffectStep>? Glass { get; init; }
        /// <summary>The color that shows when no fill can draw; null for nothing.</summary>
        public Color? Safe { get; init; }
    }

    static Rect Wider(Rect r, double by) => new(r.X - by, r.Y - by, Math.Max(0, r.Width + 2 * by), Math.Max(0, r.Height + 2 * by));

    /// <summary>An object with fills in lists, or with a border that is not a plain one, from the back to the front.</summary>
    /// <param name="content">The picture, the shader or the live picture of the object. It is over the fills and under the border.</param>
    /// <param name="words">The words with their plain look; null when there are none.</param>
    /// <param name="bare">The words without the fills of their box.</param>
    /// <param name="alarm">The one color of words that must be seen, such as a timer that is over.</param>
    List<PlanItem> Painted(CanvasObject o, Rect area, List<PlanItem> content, TextItem? words, Color? alarm, int depth, bool bare = false)
    {
        var parts = new List<PlanItem>(bare ? [] : Layers(o.Paints(PaintPart.Box), BoxOf(o, area), depth));
        parts.AddRange(content);
        if (o.Kind != CanvasKind.Text)
        {
            // A live picture can be smaller than its box.
            if (o.StrokeWidth > 0) parts.AddRange(Layers(o.Paints(PaintPart.Border), BorderOf(o, content is [FrameItem f] ? f.Area : area), depth));
            return parts;
        }
        if (words is null) return parts;
        var plain = words with { Color = Colors.Transparent, Outline = 0, OutlineColor = default, Shadow = default, ShadowX = 0, ShadowY = 0, ShadowBlur = 0, Marks = [.. NoColor(words.Marks)] };
        if (words.Shadow.A > 0) parts.Add(words with { Color = Colors.Transparent, Outline = 0, OutlineColor = default, Marks = plain.Marks });
        var fills = alarm is { } red ? new[] { FillUse.Of(red) } : o.Paints(PaintPart.Words);
        bool full = fills.Any(IsFull);
        if (words.Outline > 0)
        {
            double k = words.Outline / o.StrokeWidth;
            var line = plain with { Outline = words.Outline, OutlinePlace = o.StrokePlace, Dash = (o.StrokeDash * k, GapOf(o) * k), IsHollow = !full };
            parts.AddRange(Layers(o.Paints(PaintPart.Border), new(Wider(area, words.Outline), (c, ramp) => line with { OutlineColor = c, OutlineRamp = ramp }), depth));
        }
        var safe = Color.FromArgb(255, o.TextColor.R, o.TextColor.G, o.TextColor.B);
        parts.AddRange(Layers(fills, new(area, (c, ramp) => plain with { Color = c, Ramp = ramp }) { Safe = fills.Any(f => f.Kind is FillKind.Color or FillKind.Linear or FillKind.Radial && IsFull(f)) ? null : safe }, depth));
        // Words with a color of their own are over the fills of the rest.
        if (words.Marks.Any(m => m.Color is not null)) parts.Add(plain with { Marks = words.Marks });
        return parts;
    }

    /// <summary>Nothing below this fill shows.</summary>
    static bool IsFull(FillUse f) => f.IsSimple && f.Kind switch { FillKind.Color => f.Color is { A: 255 }, FillKind.Linear or FillKind.Radial => f.Stops.Count > 0 && f.Stops.All(s => s.Color.A == 255), _ => f.Name.Length > 0 };

    static double GapOf(CanvasObject o) => o.StrokeGap > 0 ? o.StrokeGap : o.StrokeDash;

    /// <summary>A shape that Windows cannot draw. The code of a shape draws it.</summary>
    static bool IsForm(CanvasObject o) => o.Kind == CanvasKind.Shape && o.Form is not (ShapeForm.Box or ShapeForm.Ellipse);
    static bool IsRound(CanvasObject o) => o is { Kind: CanvasKind.Shape, Form: ShapeForm.Ellipse };

    /// <summary>A form in one color, with a line around it. The object that holds it draws the turn.</summary>
    static EffectItem Form(CanvasObject o, Rect area, Color fill, Color line, double width, double outside)
    {
        var box = Wider(area, 4 + width);
        return new(box, box, [new(box, null, ShaderCatalog.PlainShape.Code, Plain(fill, line, width, outside)) { Box = area, Shape = ShapeOf(o), HoldsEdge = true }]);
    }

    static ShaderValues Plain(Color fill, Color line, double width, double outside)
    {
        var values = ShaderValues.None.With("Fill", ContentJson.ColorOf(fill)).With("Line", ContentJson.ColorOf(line)).With("Width", Number(width));
        return outside > 0 ? values.With("Out", Number(outside)) : values;
        static string Number(double n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    static StepShape ShapeOf(CanvasObject o) => new(o.Kind == CanvasKind.Shape ? o.Form : ShapeForm.Box, o.Points, o.Depth, o.CornerRadius, 0);

    static Surface BoxOf(CanvasObject o, Rect area)
    {
        bool round = IsRound(o);
        EffectStep Glass(Effect e, ShaderValues values) => new(Wider(area, FilterRoom), null, e.Code, values) { Box = area, Shape = ShapeOf(o), Sees = ReadsBelow(e.Code), HoldsEdge = true };
        if (IsForm(o)) return new(area, (c, ramp) => ramp is null ? Form(o, area, c, default, 0, 0) : null) { Glass = Glass };
        double radius = round ? 0 : o.CornerRadius;
        return new(area, (c, ramp) => new BoxItem(area, new(c), radius) { IsRound = round, Ramp = ramp }) { Radius = round ? null : radius, Glass = Glass };
    }

    static Surface BorderOf(CanvasObject o, Rect area)
    {
        double w = o.StrokeWidth, outside = o.StrokePlace switch { BorderPlace.Center => 0.5, BorderPlace.Outside => 1, _ => 0 };
        var wide = Wider(area, w * outside);
        if (IsForm(o)) return new(wide, (c, ramp) => ramp is null ? Form(o, area, default, c, w, outside) : null);
        bool round = IsRound(o);
        return new(wide, (c, ramp) => new BoxItem(area, new(Colors.Transparent), round ? 0 : o.CornerRadius, w, c) { IsRound = round, BorderRamp = ramp, Place = o.StrokePlace, Dash = (o.StrokeDash, GapOf(o)) });
    }

    /// <summary>The fills of a surface, the lowest one first. Fills that mix with each other make one picture.</summary>
    IEnumerable<PlanItem> Layers(IReadOnlyList<FillUse> fills, Surface on, int depth)
    {
        var shown = fills.Where(f => f.IsOn && f.Opacity > 0).ToList();
        var made = shown.Select(f => (Item: Layer(f, on, depth), f.Blend)).Where(m => m.Item is not null).ToList();
        if (made.Count == 0) return shown.Count > 0 && on.Safe is { } safe && on.Flat(safe, null) is { } plain ? new[] { plain } : Array.Empty<PlanItem>();
        if (made.TrueForAll(m => m.Blend == PictureBlend.Normal)) return made.Select(m => m.Item!);
        // The shadow of a glass goes over the edge.
        var room = shown.Exists(f => f.Kind == FillKind.Material) ? Wider(on.Area, FilterRoom) : on.Area;
        return new[] { new EffectItem(room, room, [.. made.Select(m => new EffectStep(room, [m.Item!], "", ShaderValues.None) { Blend = m.Blend })]) };
    }

    PlanItem? Layer(FillUse f, Surface on, int depth)
    {
        switch (f.Kind)
        {
            case FillKind.Color: return f.Weak(f.Color ?? Colors.White) is { A: > 0 } color ? on.Flat(color, null) : null;
            case FillKind.Linear or FillKind.Radial:
                if (RampOf(f) is not { } ramp) return null;
                return on.Flat(Colors.White, ramp) ?? Cut(new BoxItem(on.Area, new(Colors.White)) { Ramp = ramp }, on);
            case FillKind.Material:
                return on.Glass is { } glass && FindEffect(ShaderUse.Shape, f.Name) is { } material && glass(material, f.Values.From(Since)) is { } step ? new EffectItem(step.Area, step.Area, [step]) { Opacity = f.Opacity } : null;
        }
        double radius = on.Radius ?? 0;
        var item = f.Kind == FillKind.Picture ? Media(f.Name, on.Area, f.Scale, radius, Flip.None) : Scene(f, on.Area, depth) is { } scene ? scene with { Radius = radius } : null;
        if (item is null) return null;
        if (on.Radius is null) item = Cut(item, on);
        return f.Opacity >= 1 ? item : item is EffectItem e ? e with { Opacity = f.Opacity } : new GroupItem(on.Area, 0, f.Opacity, [item]);
    }

    /// <summary>A picture that shows only where the thing is.</summary>
    static EffectItem Cut(PlanItem picture, Surface on) => new(on.Area, on.Area,
        [new(on.Area, [picture], "", ShaderValues.None), new(on.Area, on.Flat(Colors.White, null) is { } form ? [form] : [], "", ShaderValues.None) { Cuts = true }])
        { Instead = on.Safe is { } safe ? on.Flat(safe, null) : null };

    /// <summary>A background of the library, or else one of the app with this name.</summary>
    EffectItem? Scene(FillUse f, Rect area, int depth)
    {
        if (ShaderCatalog.Find(f.Name) is not null) return Background(f.Name, area, f.Values, depth) is [EffectItem scene] ? scene : null;
        return FindEffect(ShaderUse.Background, f.Name) is { } e ? new(area, area, [new(area, null, e.Code, f.Values.From(Since))]) : null;
    }

    /// <summary>The colors of a gradient, or null when it has none that shows.</summary>
    internal static Ramp? RampOf(FillUse f) => f.Shown.ToArray() is { Length: > 0 } stops && Array.Exists(stops, s => s.Color.A > 0) ? new(f.Kind == FillKind.Radial, f.Angle, f.Reach, f.X, f.Y, [.. stops]) : null;
}
