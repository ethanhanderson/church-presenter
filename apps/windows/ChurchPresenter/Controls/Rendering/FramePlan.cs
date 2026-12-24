using System.Collections;
using System.Runtime.CompilerServices;
using ChurchPresenter.Data;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// What one screen shows, as plain values: sizes, colors, words, file names. The UI thread makes it from the live state, and the
/// output threads draw it. Ensures: it has no object that can change later, and nothing that belongs to a graphics card, so each
/// output can draw it at any time, and draw it again after it lost its card.
/// </summary>
/// <param name="Width">The size of the picture that the layers use, normally 1920×1080.</param>
/// <param name="FrameWidth">The size of the whole frame, which has the shape of the display. Fit says how the picture goes on it.</param>
/// <param name="Time">When this became the picture, on the clock of <see cref="FrameClock"/>. A fade starts then, on every display.</param>
sealed record FramePlan(double Width, double Height, double FrameWidth, double FrameHeight, PictureFit Fit, Color Background, Items<PlanLayer> Layers, double Time);

/// <summary>
/// One layer, or one element of a stage layout. The items draw first to last. Fade is the seconds that a change of the opacity takes.
/// The builder gives the same Items object while the content is equal, so the object itself tells if a layer must draw again.
/// </summary>
sealed record PlanLayer(string Key, double Opacity, double Fade, Items<PlanItem> Items);

/// <summary>A list that cannot change and that is equal to another list with equal items.</summary>
[CollectionBuilder(typeof(ItemsBuilder), nameof(ItemsBuilder.Create))]
sealed class Items<T>(T[] list) : IReadOnlyList<T>, IEquatable<Items<T>>
{
    public T this[int index] => list[index];
    public int Count => list.Length;
    public ReadOnlySpan<T> Span => list;
    public bool Equals(Items<T>? other) => other is not null && (ReferenceEquals(this, other) || list.AsSpan().SequenceEqual(other.Span));
    public override bool Equals(object? obj) => Equals(obj as Items<T>);
    public override int GetHashCode() { var h = new HashCode(); foreach (var x in list) h.Add(x); return h.ToHashCode(); }
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)list).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => list.GetEnumerator();
}

static class ItemsBuilder { public static Items<T> Create<T>(ReadOnlySpan<T> items) => new(items.ToArray()); }

/// <summary>One thing to draw, in the units of the picture.</summary>
abstract record PlanItem;

/// <summary>One color, or two that go from the top left corner to the bottom right one.</summary>
readonly record struct Paint(Color A, Color? B = null);

/// <summary>A box. The border is inside Area, and the fill is inside the border.</summary>
sealed record BoxItem(Rect Area, Paint Fill, double Radius = 0, double Border = 0, Color BorderColor = default) : PlanItem;

sealed record LineItem(double X1, double Y1, double X2, double Y2, double Thick, Color Color) : PlanItem;

/// <summary>A circle or an ellipse with no fill. The line is inside Area.</summary>
sealed record RingItem(Rect Area, double Thick, Color Color) : PlanItem;

enum PictureScale { Fill, Fit, Stretch }

/// <summary>A picture from a file. File is a full path.</summary>
sealed record PictureItem(Rect Area, string File, PictureScale Scale, double Radius = 0) : PlanItem;

/// <summary>A shader of <see cref="ShaderCatalog"/>. It moves all the time.</summary>
sealed record ShaderItem(Rect Area, string File, Color A, Color B) : PlanItem;

/// <summary>A video that plays. Video is its number in <see cref="VideoDeck"/>. Until its first frame is there, Still shows, or else the paint.</summary>
sealed record VideoItem(Rect Area, int Video, string Still, Paint Paint, PictureScale Scale, double Radius = 0) : PlanItem;

/// <summary>Items that turn around the middle of Area and share one opacity.</summary>
sealed record GroupItem(Rect Area, double Angle, double Opacity, Items<PlanItem> Items) : PlanItem;

/// <summary>Weight is the number that fonts use: 400 is regular, 600 is semibold, 700 is bold.</summary>
readonly record struct FontFace(string Family, ushort Weight, bool Italic = false);

/// <summary>The natural height of a line and the place of its baseline, for size 1. The app's own controls measure them.</summary>
readonly record struct FontMetrics(double High, double Baseline);

readonly record struct Edges(double Left, double Top, double Right, double Bottom);

/// <summary>
/// Words in an area. Pitch is the height of a line, and Baseline is where the words stand in it. Margin is free space around the
/// words; it belongs to the plate and shrinks with the words.
/// </summary>
sealed record TextItem(string Words, FontFace Face, double Size, double Pitch, double Baseline, Color Color, Rect Area, TextAlign Align = TextAlign.Center, TextVAlign VAlign = TextVAlign.Middle) : PlanItem
{
    public Edges Margin { get; init; }
    /// <summary>Words that are too high get smaller. Otherwise they start at the top.</summary>
    public bool Shrink { get; init; }
    /// <summary>Words that are too high end at the end of the area.</summary>
    public bool Cut { get; init; }
    /// <summary>One line, with "…" when it is too long.</summary>
    public bool OneLine { get; init; }
    /// <summary>The box behind the words. It is as high as they are.</summary>
    public Color Plate { get; init; }
    public double PlateRadius { get; init; }
    /// <summary>The plate is only as wide as the words, and not as wide as the area.</summary>
    public bool PlateHugs { get; init; }
    public double ShadowX { get; init; }
    public double ShadowY { get; init; }
    public Color Shadow { get; init; }
    public double Outline { get; init; }
    public Color OutlineColor { get; init; }
}

/// <summary>One output: the picture, the part of it that this display shows, and how the display must change it.</summary>
/// <param name="Slice">See <see cref="PictureSlice"/>. It is not used for a window.</param>
/// <param name="IsWindow">A window shows the whole picture, with bars when it has another shape.</param>
sealed record OutputPlan(FramePlan Frame, PictureSlice Slice, bool IsWindow, double Curve, CornerPin? Corners, OutputColor? Color);

/// <summary>The one clock of all that moves on the outputs, in seconds.</summary>
static class FrameClock
{
    static readonly long Start = System.Diagnostics.Stopwatch.GetTimestamp();
    public static double Now => System.Diagnostics.Stopwatch.GetElapsedTime(Start).TotalSeconds;
}
