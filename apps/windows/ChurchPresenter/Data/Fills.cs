using System.Text.Json.Serialization;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>What a fill is. Content stores the names. A material shows and bends what is behind the object, so only boxes and shapes can have it.</summary>
public enum FillKind { Color, Linear, Radial, Picture, Shader, Material }

/// <summary>Where a border is. Usual is inside for a box or a shape, and outside for words.</summary>
public enum BorderPlace { Usual, Inside, Center, Outside }

/// <summary>How a picture goes on an area. Content stores the names.</summary>
public enum PictureScale { Fill, Fit, Stretch }

/// <summary>One color of a gradient. At goes from 0 to 1.</summary>
public sealed record ColorStop(double At, Color Color);

/// <summary>
/// One fill of a box, of words or of a border. Several of them lie over each other, and the first one in a list is the lowest. It never
/// changes; an edit makes another one.
/// </summary>
public sealed record FillUse(FillKind Kind)
{
    /// <summary>For the kind Color.</summary>
    public Color? Color { get; init; }
    /// <summary>For the kinds Linear and Radial: two colors or more.</summary>
    [SkipEmpty] public IReadOnlyList<ColorStop> Stops { get; init; } = [];
    /// <summary>The direction of a linear gradient in degrees: 0 is to the right, 90 is down.</summary>
    [SkipUsual(0.0)] public double Angle { get; init; }
    /// <summary>How far a gradient goes: 1 is from edge to edge.</summary>
    [SkipUsual(1.0)] public double Reach { get; init; } = 1;
    /// <summary>The middle of a gradient, as a part of the width and of the height.</summary>
    [SkipUsual(0.5)] public double X { get; init; } = 0.5;
    [SkipUsual(0.5)] public double Y { get; init; } = 0.5;
    /// <summary>The media item, the background or the material. A background can be one of the library or one of the app. ContentLinks keeps it right after a rename.</summary>
    [SkipEmpty] public string Name { get; init; } = "";
    [SkipUsual(PictureScale.Fill)] public PictureScale Scale { get; init; }
    /// <summary>The values for the inputs of a shader or a material.</summary>
    [SkipEmpty] public ShaderValues Values { get; init; } = ShaderValues.None;
    [SkipUsual(1.0)] public double Opacity { get; init; } = 1;
    /// <summary>How it mixes with the fills below it.</summary>
    [SkipEmpty] public PictureBlend Blend { get; init; }
    [SkipUsual(true)] public bool IsOn { get; init; } = true;

    public static FillUse Of(Color color) => new(FillKind.Color) { Color = color };

    [JsonIgnore] public bool IsGradient => Kind is FillKind.Linear or FillKind.Radial;
    /// <summary>It needs no list, because an object has a place for one color.</summary>
    [JsonIgnore] internal bool IsOnlyColor => Kind == FillKind.Color && IsSimple && Color is { A: > 0 };
    [JsonIgnore] internal bool IsSimple => IsOn && Opacity == 1 && Blend == PictureBlend.Normal;

    /// <summary>The colors with the opacity in them, in their order.</summary>
    internal IEnumerable<ColorStop> Shown => Stops.OrderBy(s => s.At).Select(s => s with { Color = Weak(s.Color) });
    internal Color Weak(Color c) => Windows.UI.Color.FromArgb((byte)Math.Round(c.A * Math.Clamp(Opacity, 0, 1)), c.R, c.G, c.B);

    // A record compares a list by its reference.
    public bool Equals(FillUse? o) => o is not null && (ReferenceEquals(this, o) || Kind == o.Kind && Color.Equals(o.Color) && Stops.SequenceEqual(o.Stops) && Angle == o.Angle && Reach == o.Reach && X == o.X && Y == o.Y
        && Name == o.Name && Scale == o.Scale && Values.Equals(o.Values) && Opacity == o.Opacity && Blend == o.Blend && IsOn == o.IsOn);
    public override int GetHashCode() => HashCode.Combine(Kind, Color, Stops.Count, Angle, Name, Opacity, IsOn);

    /// <summary>What a list of fills calls it.</summary>
    [JsonIgnore] public string Title => Kind switch
    {
        FillKind.Color => Color is { } c ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : "",
        FillKind.Linear => "Linear gradient", FillKind.Radial => "Radial gradient",
        _ => Name.Length > 0 ? Name : Kind switch { FillKind.Picture => "No picture", FillKind.Shader => "No shader", _ => "No glass" },
    };
}

/// <summary>The three things of an object that can have fills.</summary>
enum PaintPart { Box, Words, Border }

/// <summary>How an object stores the fills of one part.</summary>
readonly record struct PaintState(Color Color, string Material, ShaderValues Values, IReadOnlyList<FillUse> More)
{
    public bool Equals(PaintState o) => Color == o.Color && Material == o.Material && Values.Equals(o.Values) && More.SequenceEqual(o.More);
    public override int GetHashCode() => HashCode.Combine(Color, Material, More.Count);
}

// An object has one plain color for its box, its words and its border. A list has what is over that color. Without a list the object is as
// it always was, so older content and a simple edit by an agent need no list.
public sealed partial class CanvasObject
{
    IReadOnlyList<FillUse> _fills = [], _textFills = [], _strokeFills = [];
    static IReadOnlyList<FillUse>? Other(IReadOnlyList<FillUse> now, IReadOnlyList<FillUse>? next) => now.SequenceEqual(next ?? []) ? null : next?.ToArray() ?? [];

    /// <summary>The fills of the box or the shape, over Fill or over the Material. The first one is the lowest.</summary>
    [SkipEmpty] public IReadOnlyList<FillUse> Fills { get => _fills; set { if (Other(_fills, value) is not { } next) return; _fills = next; Raise(nameof(Fills)); } }
    /// <summary>The fills of the words, over TextColor. A clear TextColor leaves only these, and its other three numbers are the color that shows when a fill cannot draw.</summary>
    [SkipEmpty] public IReadOnlyList<FillUse> TextFills { get => _textFills; set { if (Other(_textFills, value) is not { } next) return; _textFills = next; Raise(nameof(TextFills)); } }
    /// <summary>The fills of the border, over StrokeColor.</summary>
    [SkipEmpty] public IReadOnlyList<FillUse> StrokeFills { get => _strokeFills; set { if (Other(_strokeFills, value) is not { } next) return; _strokeFills = next; Raise(nameof(StrokeFills)); } }
    [SkipUsual(BorderPlace.Usual)] public BorderPlace StrokePlace { get; set => Set(ref field, value); }
    /// <summary>The length of a dash of the border, in output pixels. 0 is a full line. Only words, a box and an ellipse can have dashes.</summary>
    [SkipUsual(0.0)] public double StrokeDash { get; set => Set(ref field, Math.Clamp(value, 0, 400)); }
    /// <summary>The space between two dashes. 0 is as long as a dash.</summary>
    [SkipUsual(0.0)] public double StrokeGap { get; set => Set(ref field, Math.Clamp(value, 0, 400)); }

    /// <summary>One color for each part is not all that there is to draw.</summary>
    internal bool HasPaint => _fills.Count + _textFills.Count + _strokeFills.Count > 0 || StrokeWidth > 0 && (StrokePlace != BorderPlace.Usual || StrokeDash > 0 || Kind == CanvasKind.Text && TextColor.A < 255) || (Kind is CanvasKind.Media or CanvasKind.Shader || Kind == CanvasKind.Shape && Material.Length > 0) && (Kind != CanvasKind.Shape && Fill.A > 0 || StrokeWidth > 0);

    /// <summary>One of its numbers goes somewhere from the moment that it goes live.</summary>
    internal bool FollowsLive => Values.FollowsLive || Filters.Any(f => f is { IsOn: true, Values.FollowsLive: true }) || _fills.Concat(_textFills).Concat(_strokeFills).Any(f => f.Values.FollowsLive);

    /// <summary>All fills of a part, the lowest one first, with the plain color or the material of a shape as the first one.</summary>
    internal IReadOnlyList<FillUse> Paints(PaintPart part)
    {
        var (color, more) = part switch { PaintPart.Box => (Fill, _fills), PaintPart.Words => (TextColor, _textFills), _ => (StrokeColor, _strokeFills) };
        if (part == PaintPart.Box && ShaderCatalog.MaterialOf(this) is not null) return more.Prepend(new FillUse(FillKind.Material) { Name = Material, Values = Values }).ToArray();
        return color.A > 0 ? more.Prepend(FillUse.Of(color)).ToArray() : more;
    }

    internal PaintState StateOf(PaintPart part) => part switch
    {
        PaintPart.Box => new(Fill, Material, Values, _fills), PaintPart.Words => new(TextColor, "", ShaderValues.None, _textFills), _ => new(StrokeColor, "", ShaderValues.None, _strokeFills),
    };

    internal void Restore(PaintPart part, PaintState s)
    {
        if (part == PaintPart.Words) (TextColor, TextFills) = (s.Color, s.More);
        else if (part == PaintPart.Border) (StrokeColor, StrokeFills) = (s.Color, s.More);
        else
        {
            (Fill, Fills) = (s.Color, s.More);
            // Other objects have no material, and a shader layer has its own values.
            if (Kind == CanvasKind.Shape) (Material, Values) = (s.Material, s.Values);
        }
    }

    /// <summary>How this object stores these fills: a plain color or the material of a shape in its own place, and the rest in the list.</summary>
    internal PaintState With(PaintPart part, IReadOnlyList<FillUse> rows, PaintState was)
    {
        var rest = rows.Skip(1).ToArray();
        if (rows is [{ IsOnlyColor: true } plain, ..]) return new(plain.Color!.Value, "", ShaderValues.None, rest);
        var clear = Color.FromArgb(0, was.Color.R, was.Color.G, was.Color.B);
        if (part == PaintPart.Box && Kind == CanvasKind.Shape && rows is [{ Kind: FillKind.Material, IsSimple: true, Name.Length: > 0 } glass, ..]) return new(clear, glass.Name, glass.Values, rest);
        return new(clear, "", ShaderValues.None, rows);
    }
}
