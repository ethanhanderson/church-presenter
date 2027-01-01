using System.Numerics;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Windows.Foundation;
using Windows.UI.Text;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// The words of a TextItem in their lines, with the signs of a list. The painter draws them, and an editor asks where a letter is, so the
/// two always agree. Places are in the block: the words with the margin around them. Place says where the block is in the picture.
/// Each line that the writer made is a layout of its own. So it can have a sign, room below it, and larger letters.
/// </summary>
sealed partial class WordsLayout : IDisposable
{
    /// <summary>One line that the writer made. It can fill several lines on the screen.</summary>
    /// <param name="Start">The place of its first letter in all words.</param>
    sealed record Piece(CanvasTextLayout Layout, int Start, int Length, double Y, CanvasTextLayout? Sign, double SignX);

    /// <summary>One line on the screen. End is the last place of the cursor in it.</summary>
    internal readonly record struct Line(int Start, int End, double Top, double High);

    readonly ICanvasResourceCreator _device;
    readonly TextItem _t;
    readonly List<Piece> _pieces = [];
    /// <summary>The lines that the painter draws.</summary>
    IEnumerable<Piece> Shown => _t.Only is { } only ? _pieces.Take(only.To).Skip(only.From) : _pieces;
    readonly double _left, _indent;

    /// <summary>The size of the block before it gets smaller.</summary>
    public double Wide { get; }
    public double High { get; }
    /// <summary>The block is higher than its area, and it may not get smaller.</summary>
    public bool IsOver { get; }
    public Matrix3x2 Place { get; }

    public WordsLayout(ICanvasResourceCreator device, TextItem t)
    {
        (_device, _t, Wide, _left) = (device, t, t.Area.Width, t.Margin.Left);
        // A text of one line has its line breaks as the painter always had them.
        string[] lines = t.OneLine ? [t.Words] : t.Words.Split('\n');
        var signs = new CanvasTextLayout?[lines.Length];
        if (t.List != TextList.None)
        {
            int number = 0;
            for (int i = 0; i < lines.Length; i++)
                if (lines[i].Trim().Length > 0) signs[i] = Set(t.List == TextList.Bullets ? "•" : $"{++number}.", 0, CanvasWordWrapping.NoWrap, CanvasHorizontalAlignment.Left);
            double widest = signs.Max(s => s?.LayoutBounds.Width ?? 0);
            if (widest > 0) _indent = widest + t.Size * 0.35;
        }
        double room = Math.Max(1, Wide - t.Margin.Left - t.Margin.Right - _indent), y = t.Margin.Top;
        for (int i = 0, start = 0; i < lines.Length; start += lines[i].Length + 1, i++)
        {
            var layout = Set(lines[i], room, t.OneLine ? CanvasWordWrapping.NoWrap : CanvasWordWrapping.Wrap,
                t.Align switch { TextAlign.Left => CanvasHorizontalAlignment.Left, TextAlign.Right => CanvasHorizontalAlignment.Right, TextAlign.Justify => CanvasHorizontalAlignment.Justified, _ => CanvasHorizontalAlignment.Center });
            double pitch = Look(layout, start, lines[i].Length);
            if (signs[i] is { } sign) (sign.LineSpacing, sign.LineSpacingBaseline) = (layout.LineSpacing, layout.LineSpacingBaseline);
            _pieces.Add(new(layout, start, lines[i].Length, y, signs[i], signs[i] is { } s ? layout.GetCaretPosition(0, false).X - t.Size * 0.35 - s.LayoutBounds.Width : 0));
            y += Math.Max(1, layout.LineCount) * pitch + (i < lines.Length - 1 ? t.LineRoom : 0);
        }
        // The block gets smaller as one piece.
        High = y + t.Margin.Bottom;
        double fit = t.Shrink ? Math.Min(1, t.Area.Height / High) : 1;
        IsOver = !t.Shrink && High > t.Area.Height;
        double left = t.Area.X + Wide * (1 - fit) * t.Align switch { TextAlign.Left or TextAlign.Justify => 0, TextAlign.Right => 1, _ => 0.5 };
        double top = t.Area.Y + (IsOver && t.Cut ? TextVAlign.Top : t.VAlign) switch { TextVAlign.Top => 0, TextVAlign.Bottom => t.Area.Height - High * fit, _ => (t.Area.Height - High * fit) / 2 };
        Place = Matrix3x2.CreateScale((float)fit) * Matrix3x2.CreateTranslation((float)left, (float)top);
    }

    CanvasTextLayout Set(string words, double room, CanvasWordWrapping wrap, CanvasHorizontalAlignment align)
    {
        using var format = new CanvasTextFormat
        {
            FontFamily = Editor.FontFacts.DrawnAs(_t.Face.Family), FontSize = (float)_t.Size, FontWeight = new(_t.Face.Weight), FontStyle = _t.Face.Italic ? FontStyle.Italic : FontStyle.Normal, FontStretch = (FontStretch)_t.Face.Width,
            HorizontalAlignment = align, WordWrapping = wrap, LineSpacingMode = CanvasLineSpacingMode.Uniform, LineSpacing = (float)_t.Pitch, LineSpacingBaseline = (float)_t.Baseline,
        };
        if (_t.OneLine) (format.TrimmingGranularity, format.TrimmingSign) = (CanvasTextTrimmingGranularity.Character, CanvasTrimmingSign.Ellipsis);
        return new(_device, words, format, (float)room, 0);
    }

    /// <summary>Gives a piece all that can be different in a line but for the colors. Returns the height of its lines.</summary>
    double Look(CanvasTextLayout layout, int start, int length)
    {
        if (length == 0) return _t.Pitch;
        if (_t.Spacing != 0) layout.SetCharacterSpacing(0, length, 0, (float)_t.Spacing, 0);
        if (_t.Underline) layout.SetUnderline(0, length, true);
        if (_t.Strike) layout.SetStrikethrough(0, length, true);
        if (_t.Features.Count > 0)
        {
            using var type = new CanvasTypography();
            foreach (var f in _t.Features) if (FontFeatures.Read(f) is { } feature) type.AddFeature(feature);
            layout.SetTypography(0, length, type);
        }
        double largest = 1;
        foreach (var (m, at, count) in In(start, length))
        {
            if (m.Weight is { } weight) layout.SetFontWeight(at, count, new((ushort)Math.Clamp(weight, 1, 999)));
            if (m.Italic is { } italic) layout.SetFontStyle(at, count, italic ? FontStyle.Italic : FontStyle.Normal);
            if (m.Underline is { } under) layout.SetUnderline(at, count, under);
            if (m.Strike is { } strike) layout.SetStrikethrough(at, count, strike);
            if (m.Size is > 0 and not 1) { layout.SetFontSize(at, count, (float)(_t.Size * m.Size)); largest = Math.Max(largest, m.Size); }
        }
        // Larger letters would go into the line above.
        if (largest > 1) (layout.LineSpacing, layout.LineSpacingBaseline) = ((float)(_t.Pitch * largest), (float)(_t.Baseline * largest));
        return _t.Pitch * largest;
    }

    IEnumerable<(TextMark Mark, int At, int Count)> In(int start, int length)
    {
        foreach (var m in _t.Marks)
            if (Math.Max(m.Start, start) is var from && Math.Min(m.End, start + length) is var to && to > from) yield return (m, from - start, to - from);
    }

    // ---- For the painter ----

    /// <summary>The box around the words and the signs.</summary>
    public Rect Bounds
    {
        get
        {
            var all = Rect.Empty;
            foreach (var p in _pieces)
            {
                var b = p.Layout.LayoutBounds;
                double x = p.Sign is null ? b.X : Math.Min(b.X, p.SignX);
                all.Union(new Rect(_left + _indent + x, p.Y + b.Y, b.Right - x, b.Height));
            }
            return all;
        }
    }

    public void Draw(CanvasDrawingSession ds, double dx, double dy, ICanvasBrush brush)
    {
        foreach (var p in Shown)
        {
            float x = (float)(_left + _indent + dx), y = (float)(p.Y + dy);
            if (p.Sign is { } sign) ds.DrawTextLayout(sign, x + (float)p.SignX, y, brush);
            if (p.Length > 0) ds.DrawTextLayout(p.Layout, x, y, brush);
        }
    }

    /// <summary>From now on, the marks with a color draw in it and not in the brush. A shadow or an outline comes before.</summary>
    public void Color()
    {
        foreach (var p in _pieces) foreach (var (m, at, count) in In(p.Start, p.Length)) if (m.Color is { } color) p.Layout.SetColor(at, count, color);
    }

    public CanvasGeometry Letters()
    {
        var all = new List<CanvasGeometry>();
        void Add(CanvasTextLayout layout, double x, double y)
        {
            using var letters = CanvasGeometry.CreateText(layout);
            all.Add(letters.Transform(Matrix3x2.CreateTranslation((float)x, (float)y)));
        }
        foreach (var p in Shown)
        {
            if (p.Sign is { } sign) Add(sign, _left + _indent + p.SignX, p.Y);
            if (p.Length > 0) Add(p.Layout, _left + _indent, p.Y);
        }
        try { return CanvasGeometry.CreateGroup(_device, all.ToArray(), CanvasFilledRegionDetermination.Winding); }
        finally { foreach (var g in all) g.Dispose(); }
    }

    // ---- For an editor ----

    /// <summary>The lines on the screen, from the top.</summary>
    internal IReadOnlyList<Line> Lines { get => field ??= FindLines(); private set; }

    List<Line> FindLines()
    {
        var lines = new List<Line>();
        foreach (var p in _pieces)
        {
            double high = p.Layout.LineSpacing;
            int at = p.Start, end = p.Start + p.Length;
            var each = p.Layout.LineMetrics;
            for (int i = 0; i < Math.Max(1, each.Length); i++)
            {
                int next = i < each.Length ? at + each[i].CharacterCount : end;
                // After the last letter of a line that goes on, the cursor is already in the next line.
                lines.Add(new(at, next >= end ? end : Math.Max(at, next - 1), p.Y + i * high, high));
                at = next;
            }
        }
        return lines;
    }

    /// <summary>The number of the line that has the cursor when it is before this letter.</summary>
    internal int LineOf(int index)
    {
        int line = 0;
        for (int i = 0; i < Lines.Count; i++) if (Lines[i].Start <= index) line = i;
        return line;
    }

    Piece PieceOf(int index) => _pieces.FindLast(p => p.Start <= index) ?? _pieces[0];

    /// <summary>The cursor before the letter at an index: a box with no width.</summary>
    internal Rect Cursor(int index)
    {
        index = Math.Clamp(index, 0, _t.Words.Length);
        var p = PieceOf(index);
        int at = index - p.Start;
        double x = at > 0 && at == p.Length ? p.Layout.GetCaretPosition(at - 1, true).X : p.Layout.GetCaretPosition(at, false).X;
        var line = Lines[LineOf(index)];
        return new(_left + _indent + x, line.Top, 0, line.High);
    }

    /// <summary>The place in the words that is nearest to a point.</summary>
    internal int IndexAt(double x, double y)
    {
        int line = 0;
        for (int i = 1; i < Lines.Count; i++) if (Lines[i].Top <= y) line = i;
        return IndexIn(line, x);
    }

    internal int IndexIn(int number, double x)
    {
        var line = Lines[number];
        var p = PieceOf(line.Start);
        if (p.Length == 0) return p.Start;
        p.Layout.HitTest((float)(x - _left - _indent), (float)(line.Top - p.Y + line.High / 2), out var region, out bool after);
        return Math.Clamp(p.Start + region.CharacterIndex + (after ? region.CharacterCount : 0), line.Start, line.End);
    }

    /// <summary>The boxes behind some letters, one for each line.</summary>
    internal IEnumerable<Rect> Behind(int start, int count)
    {
        int end = start + count;
        foreach (var p in _pieces)
        {
            int from = Math.Max(start, p.Start) - p.Start, to = Math.Min(end, p.Start + p.Length) - p.Start;
            if (to > from)
                foreach (var r in p.Layout.GetCharacterRegions(from, to - from)) yield return new(_left + _indent + r.LayoutBounds.X, p.Y + r.LayoutBounds.Y, r.LayoutBounds.Width, r.LayoutBounds.Height);
            // A line break that is in the selection shows, also in an empty line.
            if (start <= p.Start + p.Length && end > p.Start + p.Length && p != _pieces[^1] && Cursor(p.Start + p.Length) is var c) yield return new(c.X, c.Y, _t.Size * 0.2, c.Height);
        }
    }

    public void Dispose()
    {
        foreach (var p in _pieces) { p.Layout.Dispose(); p.Sign?.Dispose(); }
        _pieces.Clear();
    }
}

/// <summary>The OpenType names of the choices that a font can have.</summary>
static class FontFeatures
{
    /// <summary>Reads "tnum" or "liga=0"; null for a text that is no such name.</summary>
    internal static CanvasTypographyFeature? Read(string text)
    {
        var (name, value) = text.Split('=') switch { [var n] => (n.Trim(), 1u), [var n, var v] when uint.TryParse(v, out var number) => (n.Trim(), number), _ => ("", 0u) };
        return name.Length == 4 && name.All(char.IsAscii) ? new() { Name = (CanvasTypographyFeatureName)(name[0] | name[1] << 8 | name[2] << 16 | name[3] << 24), Parameter = value } : null;
    }

    internal static string NameOf(CanvasTypographyFeatureName name) => (uint)name is var n ? string.Concat(new[] { (char)(n & 255), (char)(n >> 8 & 255), (char)(n >> 16 & 255), (char)(n >> 24) }) : "";
}
