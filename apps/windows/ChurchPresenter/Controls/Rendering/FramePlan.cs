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
sealed record PlanLayer(string Key, double Opacity, double Fade, Items<PlanItem> Items)
{
    /// <summary>What the layer shows: a slide, a cue. While it is the same, other items are an edit, and they come without a transition.</summary>
    public string Id { get; init; } = "";
    /// <summary>How something else comes on this layer. Null for a layer with no transitions: it changes at once, and its opacity fades.</summary>
    public PlanMove? Enter { get; init; }
    /// <summary>Seconds of a soft change to other items of the same thing, such as new live words in a shader. 0 is at once.</summary>
    public double Refresh { get; init; }
    /// <summary>The part of the picture that the layer covers, or null for all of it. Its items are then on a frame of the size Width × Height.</summary>
    public Rect? Place { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    /// <summary>How the layer mixes with the layers below it.</summary>
    public PictureBlend Blend { get; init; }
    /// <summary>The layer shows only where these items are, or only where they are not. They are on a frame of 1920×1080 that covers the layer.</summary>
    public Items<PlanItem>? Mask { get; init; }
    public bool IsInverted { get; init; }
}

/// <summary>A transition: the code of its shader, or no code for a cut.</summary>
sealed record PlanMove(string Code, ShaderValues Values, double Seconds)
{
    public static PlanMove Cut { get; } = new("", ShaderValues.None, 0);
    public static PlanMove Dissolve(double seconds) => new(ShaderCatalog.DissolveCode, ShaderValues.None, seconds);
}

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

/// <summary>Colors that go over into each other: along a line through X and Y, or out of that place. Those are parts of the width and the height of the thing that it fills.</summary>
/// <param name="Reach">1 goes from edge to edge.</param>
sealed record Ramp(bool IsRadial, double Angle, double Reach, double X, double Y, Items<ColorStop> Stops);

/// <summary>A box. The border is inside Area, and the fill is inside the border.</summary>
sealed record BoxItem(Rect Area, Paint Fill, double Radius = 0, double Border = 0, Color BorderColor = default) : PlanItem
{
    /// <summary>It is an ellipse, and not a box.</summary>
    public bool IsRound { get; init; }
    /// <summary>In place of Fill and of BorderColor.</summary>
    public Ramp? Ramp { get; init; }
    public Ramp? BorderRamp { get; init; }
    /// <summary>A border in the middle of the edge or outside of it leaves the fill as large as Area.</summary>
    public BorderPlace Place { get; init; }
    /// <summary>The length of a dash of the border, and of the space after it. 0 is a full line.</summary>
    public (double On, double Off) Dash { get; init; }
}

sealed record LineItem(double X1, double Y1, double X2, double Y2, double Thick, Color Color) : PlanItem;

/// <summary>A circle or an ellipse with no fill. The line is inside Area.</summary>
sealed record RingItem(Rect Area, double Thick, Color Color) : PlanItem;


/// <summary>A picture from a file. File is a full path.</summary>
sealed record PictureItem(Rect Area, string File, PictureScale Scale, double Radius = 0, Flip Flip = Flip.None) : PlanItem;

/// <summary>
/// A picture that shader code makes or changes. The steps work on one picture, the first one first, and then the picture goes on Area.
/// </summary>
/// <param name="Inner">The part of the units of the steps that Area shows.</param>
sealed record EffectItem(Rect Area, Rect Inner, Items<EffectStep> Steps) : PlanItem
{
    /// <summary>It has words or edges, so it needs all lines of the output. Code alone draws soft light, and 1080 lines are enough.</summary>
    public bool IsFull => Steps.Any(s => s.Content is not null || s.Shape is not null);
    /// <summary>Degrees around the middle of Area.</summary>
    public double Angle { get; init; }
    public double Opacity { get; init; } = 1;
    public double Radius { get; init; }
    /// <summary>The most lines that the picture is made with. A filter on a video with 1080 lines shows nothing more with 2160.</summary>
    public int Lines { get; init; } = 2160;
    /// <summary>A step shows what is behind the whole item, such as glass over the media of the layer below.</summary>
    public bool Sees { get; } = Steps.Any(s => s.Sees || s.Content?.Any(SeesBelow) == true);
    static bool SeesBelow(PlanItem i) => i is EffectItem { Sees: true } || i is GroupItem g && g.Items.Any(SeesBelow) || i is StayItem s && s.Items.Any(SeesBelow);
    /// <summary>What shows when a code or a picture in it cannot draw, for something that must never be missing, such as words. Null for nothing.</summary>
    public PlanItem? Instead { get; init; }
}

/// <summary>Draws items on the picture, or runs code. Area and Box are in the units of the steps.</summary>
sealed record EffectStep(Rect Area, Items<PlanItem>? Content, string Code, ShaderValues Values)
{
    /// <summary>The code changes what is there. Otherwise its picture goes over it.</summary>
    public bool Changes { get; init; }
    /// <summary>The picture stays only where this step draws, as with a mask. The step stands still.</summary>
    public bool Cuts { get; init; }
    /// <summary>What the code knows as its box: the object, without the room around it.</summary>
    public Rect Box { get; init; } = Area;
    /// <summary>The picture goes on after its edge, because the thing that the code changes has no edge there.</summary>
    public bool HoldsEdge { get; init; }
    public double Opacity { get; init; } = 1;
    public PictureBlend Blend { get; init; }
    /// <summary>For the code of a shape: its form.</summary>
    public StepShape? Shape { get; init; }
    /// <summary>It has words or edges, or it works on a picture that can have them. Other code makes soft light, and 1080 lines are enough for it.</summary>
    public bool IsFull => Content is not null || Shape is not null || Changes || ShaderCatalog.ReadsBelow(Code);
    /// <summary>The picture that the code reads is not only what the steps before it made, but also what is behind the item.</summary>
    public bool Sees { get; init; }
    /// <summary>For a step of code: it comes and leaves with its strength. Null for one that is always there.</summary>
    public Stay? Stay { get; init; }
}

/// <summary>
/// When a thing is there, on the clock of <see cref="FrameClock"/>. In comes from From on, and Out from To on. From is the end of all time for a
/// thing that waits for a click, and To for a thing that stays.
/// </summary>
sealed record Stay(double From, PlanMove In, double To, PlanMove Out)
{
    public bool IsLater => double.IsPositiveInfinity(From);
    /// <summary>The transition that runs now, how far it is, and whether the thing leaves with it. Null while it stands still.</summary>
    public (PlanMove Move, double Progress, bool Goes)? At(double time) =>
        time >= To ? time < To + Out.Seconds ? (Out, (time - To) / Out.Seconds, true) : null
        : time >= From && time < From + In.Seconds ? (In, (time - From) / In.Seconds, false) : null;
    public bool Shows(double time) => time >= From && time < To + Out.Seconds;
    /// <summary>Something will still change by itself.</summary>
    public bool Moves(double time) => !IsLater && time < From + In.Seconds || !double.IsPositiveInfinity(To) && time < To + Out.Seconds;
    /// <summary>From 0 to 1, for what can only get stronger and weaker.</summary>
    public double Strength(double time) => !Shows(time) ? 0 : At(time) is not { } now ? 1 : now.Goes ? 1 - now.Progress : now.Progress;
}

/// <summary>A part of a slide that comes after the slide or leaves before it. Area is what its transitions work on.</summary>
sealed record StayItem(Rect Area, Items<PlanItem> Items, Stay Stay) : PlanItem;

/// <summary>The form of the box of a step; see <see cref="ShapeForm"/>. Corner is in units of the picture, and Angle in degrees.</summary>
sealed record StepShape(ShapeForm Form, int Points, double Depth, double Corner, double Angle);

/// <summary>A transition between two sample pictures, for the gallery. Progress is null for one that runs again and again.</summary>
sealed record MixItem(Rect Area, Items<PlanItem> From, Items<PlanItem> To, PlanMove Move, double? Progress) : PlanItem;

/// <summary>A video that plays. Video is its number in <see cref="VideoDeck"/>. Until its first frame is there, Still shows, or else the paint.</summary>
sealed record VideoItem(Rect Area, int Video, string Still, Paint Paint, PictureScale Scale, double Radius = 0, Flip Flip = Flip.None) : PlanItem;

/// <summary>
/// A whole picture of something else on an area: another screen, or a slide. It has the shape of the area. Its layers change and fade as they do
/// there. Key tells the painter that a new item is the same picture with a change.
/// </summary>
sealed record FrameItem(Rect Area, string Key, FramePlan Frame, double Radius = 0) : PlanItem;

/// <summary>Items that turn around the middle of Area and share one opacity.</summary>
sealed record GroupItem(Rect Area, double Angle, double Opacity, Items<PlanItem> Items) : PlanItem;

/// <summary>Weight is the number that fonts use: 400 is regular, 600 is semibold, 700 is bold.</summary>
/// <param name="Width">From 1 to 9, and 5 is normal.</param>
readonly record struct FontFace(string Family, ushort Weight, bool Italic = false, int Width = 5);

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
    /// <summary>How soft the edge of the shadow is. 0 is a hard edge.</summary>
    public double ShadowBlur { get; init; }
    /// <summary>More room between the letters, or less.</summary>
    public double Spacing { get; init; }
    public double Outline { get; init; }
    public Color OutlineColor { get; init; }
    /// <summary>In place of Color and of OutlineColor. It goes over the block of all words.</summary>
    public Ramp? Ramp { get; init; }
    public Ramp? OutlineRamp { get; init; }
    /// <summary>Usual is outside of the letters.</summary>
    public BorderPlace OutlinePlace { get; init; }
    /// <summary>The outline leaves the letters free, because one can see through them.</summary>
    public bool IsHollow { get; init; }
    public (double On, double Off) Dash { get; init; }
    public bool Underline { get; init; }
    public bool Strike { get; init; }
    public TextList List { get; init; }
    /// <summary>Only these lines of the writer show, from the first to the one before To. The others keep their place. Null for all.</summary>
    public (int From, int To)? Only { get; init; }
    /// <summary>More room between two lines that the writer made.</summary>
    public double LineRoom { get; init; }
    /// <summary>The choices of the font; see <see cref="FontFeatures"/>.</summary>
    public Items<string> Features { get; init; } = [];
    /// <summary>The words that do not look as the rest. A color here comes before Color and Ramp.</summary>
    public Items<TextMark> Marks { get; init; } = [];
}

/// <summary>One output: the picture, the part of it that this display shows, and how the display must change it.</summary>
/// <param name="Slice">See <see cref="PictureSlice"/>. It is not used for a window.</param>
/// <param name="IsWindow">A window shows the whole picture, with bars when it has another shape.</param>
/// <param name="View">For an editor: how the picture is enlarged and moved.</param>
sealed record OutputPlan(FramePlan Frame, PictureSlice Slice, bool IsWindow, double Curve, CornerPin? Corners, OutputColor? Color, OutputKey Key = OutputKey.None, PictureView? View = null);

/// <summary>A picture under a zoom: it is drawn with W×H pixels, and then it goes to X and Y of the output, Scale times as large, with a color around it.</summary>
readonly record struct PictureView(int W, int H, double X, double Y, double Scale, Color Around)
{
    /// <summary>The most pixels of a line, as on a 4K screen. More of them would only cost graphics power.</summary>
    const double Most = 3840;

    /// <param name="scale">The pixels of the output for one unit of the frame.</param>
    /// <param name="size">The size of the frame.</param>
    /// <param name="drawn">The view before, to keep its pixels while the zoom moves, or null to draw as sharp as it can.</param>
    public static PictureView Of(double x, double y, double scale, Color around, SlideSize size, PictureView? drawn = null)
    {
        double wide = size.W * scale, high = size.H * scale, k = Math.Min(1, Most / Math.Max(wide, high));
        var (w, h) = drawn is { } d ? (d.W, d.H) : ((int)Math.Max(Math.Round(wide * k), 9), (int)Math.Max(Math.Round(high * k), 9));
        return new(w, h, Math.Round(x), Math.Round(y), k >= 1 && drawn is null ? 1 : wide / w, around);
    }
}

/// <summary>The one clock of all that moves on the outputs, in seconds.</summary>
static class FrameClock
{
    static readonly long Start = System.Diagnostics.Stopwatch.GetTimestamp();
    public static double Now => System.Diagnostics.Stopwatch.GetElapsedTime(Start).TotalSeconds;
}
