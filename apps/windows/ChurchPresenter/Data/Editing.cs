using System.Collections.ObjectModel;
using Windows.UI;

namespace ChurchPresenter.Data;

public enum CanvasKind { Text, Shape, Media }
public enum TextAlign { Left, Center, Right }

/// <summary>
/// One object on an editor canvas: a slide, a prop or a theme slide. Coordinates are output pixels on a 1920×1080 frame.
/// The words of a slide live in its first text object; that object writes them back to <see cref="Owner"/>, so the Show page,
/// the outputs and Reflow see every edit.
/// Ensures: W and H stay at least 8; Opacity stays in 0..1.
/// </summary>
public sealed class CanvasObject : Observable
{
    CanvasKind _kind;
    string _name = "", _text = "", _font = "Segoe UI Variable Display", _media = "";
    double _x, _y, _w = 400, _h = 200, _rotation, _opacity = 1, _fontSize = 96, _radius, _stroke;
    bool _locked, _hidden, _bold = true, _caps, _fit = true, _shadow = true;
    TextAlign _align = TextAlign.Center;
    Color _textColor = Color.FromArgb(255, 255, 255, 255), _fill = Color.FromArgb(0, 0, 0, 0);

    public CanvasKind Kind { get => _kind; set => Set(ref _kind, value); }
    public string Name { get => _name; set => Set(ref _name, value); }
    public double X { get => _x; set => Set(ref _x, value); }
    public double Y { get => _y; set => Set(ref _y, value); }
    public double W { get => _w; set => Set(ref _w, Math.Max(8, value)); }
    public double H { get => _h; set => Set(ref _h, Math.Max(8, value)); }
    public double Rotation { get => _rotation; set => Set(ref _rotation, value); }
    public double Opacity { get => _opacity; set => Set(ref _opacity, Math.Clamp(value, 0, 1)); }
    /// <summary>Locked objects cannot be selected on the canvas or changed in the inspector, as in ProPresenter.</summary>
    public bool IsLocked { get => _locked; set => Set(ref _locked, value); }
    /// <summary>Hidden in the editor only. The screens still draw it.</summary>
    public bool IsHidden { get => _hidden; set => Set(ref _hidden, value); }

    public string Text
    {
        get => _text;
        set { if (Set(ref _text, value) && Owner is not null && IsSlideText) Owner.Text = value; }
    }
    public string FontFamily { get => _font; set => Set(ref _font, value); }
    public double FontSize { get => _fontSize; set => Set(ref _fontSize, Math.Max(8, value)); }
    public bool Bold { get => _bold; set => Set(ref _bold, value); }
    public TextAlign Align { get => _align; set => Set(ref _align, value); }
    public Color TextColor { get => _textColor; set => Set(ref _textColor, value); }
    public bool AllCaps { get => _caps; set => Set(ref _caps, value); }
    /// <summary>Shrink the words until they fit the box.</summary>
    public bool ScaleToFit { get => _fit; set => Set(ref _fit, value); }
    public bool Shadow { get => _shadow; set => Set(ref _shadow, value); }
    public double StrokeWidth { get => _stroke; set => Set(ref _stroke, Math.Max(0, value)); }

    /// <summary>The box fill. Transparent by default for text.</summary>
    public Color Fill { get => _fill; set => Set(ref _fill, value); }
    public double CornerRadius { get => _radius; set => Set(ref _radius, Math.Max(0, value)); }
    /// <summary>A media object's file name.</summary>
    public string MediaFile { get => _media; set => Set(ref _media, value); }

    /// <summary>The slide whose words this object holds; null for other objects.</summary>
    public Slide? Owner { get; set; }
    /// <summary>True for the one text object that holds the slide's words.</summary>
    public bool IsSlideText { get; set; }

    public string Glyph => Kind switch { CanvasKind.Text => "\uE8D2", CanvasKind.Shape => "\uE739", _ => "\uEB9F" };

    /// <summary>A copy with no owner and no listeners.</summary>
    public CanvasObject Clone() => throw new NotImplementedException();

    /// <summary>Copies the text and box style (font, size, weight, alignment, colors, caps, fit, shadow, stroke, fill, radius) and, if <paramref name="geometry"/>, X, Y, W and H. Never copies Text or Name.</summary>
    public void CopyStyleFrom(CanvasObject other, bool geometry) => throw new NotImplementedException();

    /// <summary>The words as the screen shows them: upper case when AllCaps.</summary>
    public string ShownText => AllCaps ? Text.ToUpperInvariant() : Text;

    public static CanvasObject SlideText(Slide owner) => throw new NotImplementedException();
}

/// <summary>A named order of a song's groups. Groups may repeat.</summary>
public sealed class SongArrangement : Observable
{
    string _name = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    public ObservableCollection<string> Order { get; } = [];
}

/// <summary>
/// Edits to a song or presentation's slides. Every edit renumbers the item, rebuilds the live slide list (the live slide keeps
/// its place) and raises <see cref="ServiceItem.SlidesChanged"/>.
/// </summary>
public static class SongEdit
{
    /// <summary>The words as Reflow shows them: "[Group]" lines start a group, a blank line between slides.</summary>
    public static string ToReflow(ServiceItem item) => throw new NotImplementedException();

    /// <summary>
    /// Rebuilds the slides from Reflow text. A "[Name]" line starts a group; a blank line starts a slide; other lines are words.
    /// Text before any group line goes in a group named "Verse 1" if the item has no group yet.
    /// Ensures: existing slides are reused in order, so their style, notes and media stay; a known group keeps its color and a new
    /// group takes the next palette color; empty slides are dropped.
    /// </summary>
    public static void ApplyReflow(ServiceItem item, string text) => throw new NotImplementedException();

    /// <summary>Splits a slide at a caret position in its words. Requires: 0 &lt; caret &lt; Text.Length. Returns the new slide.</summary>
    public static Slide Split(ServiceItem item, Slide slide, int caret) => throw new NotImplementedException();

    /// <summary>Joins a slide's words onto the slide before it and removes it. Requires: slide is not the first. Returns the slide kept.</summary>
    public static Slide MergeWithPrevious(ServiceItem item, Slide slide) => throw new NotImplementedException();

    public static Slide Duplicate(ServiceItem item, Slide slide) => throw new NotImplementedException();
    /// <summary>Inserts an empty slide after <paramref name="after"/> (or at the end), in the same group.</summary>
    public static Slide InsertAfter(ServiceItem item, Slide? after) => throw new NotImplementedException();
    /// <summary>Requires: the item keeps at least one slide.</summary>
    public static void Remove(ServiceItem item, Slide slide) => throw new NotImplementedException();
    /// <summary>Moves a slide by <paramref name="delta"/> places, clamped to the list.</summary>
    public static void Move(ServiceItem item, Slide slide, int delta) => throw new NotImplementedException();
    /// <summary>The slides of an item, their order, words and groups, for undo.</summary>
    public sealed record Snapshot(IReadOnlyList<Slide> Slides, IReadOnlyList<(string Text, string Group, Color GroupColor, string Label, bool Enabled)> State);
    public static Snapshot Take(ServiceItem item) => throw new NotImplementedException();
    /// <summary>Puts the item back as the snapshot had it: the same slide objects, in that order, with those words and groups.</summary>
    public static void Restore(ServiceItem item, Snapshot snapshot) => throw new NotImplementedException();
    /// <summary>Moves a slide to a group; an existing group's color is reused, a new group takes the next palette color.</summary>
    public static void SetGroup(ServiceItem item, Slide slide, string group) => throw new NotImplementedException();

    /// <summary>The group names of the item, in first-use order.</summary>
    public static IReadOnlyList<string> Groups(ServiceItem item) => throw new NotImplementedException();
    /// <summary>The color a group has in this item, or the next free palette color for a new group.</summary>
    public static Color GroupColor(ServiceItem item, string group) => throw new NotImplementedException();

    /// <summary>Slides that have a line longer than <paramref name="maxChars"/> or more than <paramref name="maxLines"/> lines.</summary>
    public static IReadOnlyList<Slide> TooLong(ServiceItem item, int maxChars, int maxLines) => throw new NotImplementedException();
    /// <summary>Breaks every line longer than <paramref name="maxChars"/> at the space nearest its middle. Returns the lines changed.</summary>
    public static int SplitLongLines(ServiceItem item, int maxChars) => throw new NotImplementedException();

    /// <summary>Creates the item's arrangements on first use: "Default" is the slide order's groups, as runs.</summary>
    public static void EnsureArrangements(ServiceItem item) => throw new NotImplementedException();

    /// <summary>The slides an arrangement plays, in order (a group's slides each time the group appears).</summary>
    public static IReadOnlyList<Slide> SlidesOf(ServiceItem item, SongArrangement arrangement) => throw new NotImplementedException();
}

/// <summary>
/// Undo and redo for the Edit page. Each step is a pair of actions; Do runs the redo action once.
/// Ensures: a new step clears the redo list; CanUndo and CanRedo raise change notifications.
/// </summary>
public sealed class UndoStack : Observable
{
    public static UndoStack Edit { get; } = new();

    public bool CanUndo => throw new NotImplementedException();
    public bool CanRedo => throw new NotImplementedException();
    /// <summary>The name of the step Undo would undo, for the tooltip.</summary>
    public string UndoName => throw new NotImplementedException();
    public string RedoName => throw new NotImplementedException();

    public void Do(string name, Action redo, Action undo) => throw new NotImplementedException();
    /// <summary>Records a step that already happened (an edit typed in a field).</summary>
    public void Record(string name, Action redo, Action undo) => throw new NotImplementedException();
    public void Undo() => throw new NotImplementedException();
    public void Redo() => throw new NotImplementedException();
    /// <summary>Raised after Do, Record, Undo or Redo, so pages redraw.</summary>
    public event Action? Changed;
    void RaiseChanged() => Changed?.Invoke();
}
