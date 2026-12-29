using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>A sign in front of each line of the words. An empty line has none.</summary>
public enum TextList { None, Bullets, Numbers }

/// <summary>
/// Some of the words of a text object that do not look as the rest. What is null here is as in the rest. A mark never changes; an edit
/// makes another one.
/// </summary>
public sealed record TextMark(int Start, int Length)
{
    /// <summary>From 1 to 999: 400 is regular, 700 is bold.</summary>
    public int? Weight { get; init; }
    public bool? Italic { get; init; }
    public bool? Underline { get; init; }
    public bool? Strike { get; init; }
    public Color? Color { get; init; }
    /// <summary>The size as a part of the size of the rest.</summary>
    [SkipUsual(1.0)] public double Size { get; init; } = 1;

    internal static readonly TextMark Plain = new(0, 0);
    internal int End => Start + Length;
    /// <summary>The look alone, with no place.</summary>
    internal TextMark Look => Start == 0 && Length == 0 ? this : this with { Start = 0, Length = 0 };
}

/// <summary>
/// The marks of some words. Ensures: the lists that come from here are in the order of the words, no two marks cover the same letter, and
/// none is plain. A list from a file can have anything, so a mark that goes past the words is cut, and a later mark wins.
/// </summary>
static class TextMarks
{
    /// <summary>The look of each letter.</summary>
    static TextMark[] Spread(IReadOnlyList<TextMark> marks, int length)
    {
        var looks = new TextMark[length];
        Array.Fill(looks, TextMark.Plain);
        foreach (var m in marks)
        {
            var look = m.Look;
            for (int i = Math.Max(0, m.Start), end = (int)Math.Min(length, (long)m.Start + m.Length); i < end; i++) looks[i] = look;
        }
        return looks;
    }

    static IReadOnlyList<TextMark> Gather(TextMark[] looks)
    {
        var marks = new List<TextMark>();
        for (int i = 0, next; i < looks.Length; i = next)
        {
            next = i + 1;
            while (next < looks.Length && looks[next].Equals(looks[i])) next++;
            if (!looks[i].Equals(TextMark.Plain)) marks.Add(looks[i] with { Start = i, Length = next - i });
        }
        return marks.ToArray();
    }

    internal static IReadOnlyList<TextMark> Clean(IReadOnlyList<TextMark> marks, int length) => marks.Count == 0 ? marks : Gather(Spread(marks, length));

    /// <summary>
    /// The marks after an edit of the words. New letters look like the ones in whose place they come, or else like the letter before them.
    /// </summary>
    internal static IReadOnlyList<TextMark> After(IReadOnlyList<TextMark> marks, string was, string now)
    {
        // A file can give the marks before the words.
        if (marks.Count == 0 || was.Length == 0 || was == now) return marks;
        var old = Spread(marks, was.Length);
        int same = Math.Min(was.Length, now.Length), start = 0, end = 0;
        while (start < same && was[start] == now[start]) start++;
        while (end < same - start && was[^(end + 1)] == now[^(end + 1)]) end++;
        int gone = was.Length - start - end, added = now.Length - start - end;
        var looks = new TextMark[now.Length];
        old.AsSpan(0, start).CopyTo(looks);
        old.AsSpan(was.Length - end).CopyTo(looks.AsSpan(now.Length - end));
        for (int i = 0; i < added; i++) looks[start + i] = gone == added ? old[start + i] : gone > 0 ? old[start] : start > 0 ? old[start - 1] : TextMark.Plain;
        return Gather(looks);
    }

    /// <summary>The marks after some letters get another look.</summary>
    internal static IReadOnlyList<TextMark> With(IReadOnlyList<TextMark> marks, int length, int start, int count, Func<TextMark, TextMark> change)
    {
        var looks = Spread(marks, length);
        for (int i = Math.Max(0, start); i < Math.Min(length, start + count); i++) looks[i] = change(looks[i]).Look;
        return Gather(looks);
    }

    /// <summary>The looks that some letters have, each one once.</summary>
    internal static IReadOnlyList<TextMark> LooksIn(IReadOnlyList<TextMark> marks, int length, int start, int count) =>
        Spread(marks, length).Skip(start).Take(count).Distinct().ToList();

    /// <summary>The marks of a part of the words, for words of their own.</summary>
    internal static IReadOnlyList<TextMark> Part(IReadOnlyList<TextMark> marks, int length, int start, int count) => Gather(Spread(marks, length)[start..(start + count)]);

    /// <summary>The marks of words that come after other ones.</summary>
    internal static IReadOnlyList<TextMark> Later(IReadOnlyList<TextMark> marks, int by) => marks.Select(m => m with { Start = m.Start + by }).ToArray();

    /// <summary>The marks when parts of the words are other words: where each part was, how long it was, and how long it is now.</summary>
    internal static IReadOnlyList<TextMark> Filled(IReadOnlyList<TextMark> marks, int length, IEnumerable<(int At, int Was, int Now)> parts)
    {
        var old = Spread(marks, length);
        var looks = new List<TextMark>();
        int from = 0;
        foreach (var (at, was, now) in parts)
        {
            looks.AddRange(old[from..at]);
            looks.AddRange(Enumerable.Repeat(old[at], now));
            from = at + was;
        }
        looks.AddRange(old[from..]);
        return Gather(looks.ToArray());
    }
}

// How the words of an object are set, and which of them have a look of their own.
public sealed partial class CanvasObject
{
    /// <summary>The weight of the letters from 1 to 999, for one that is not Bold or regular. 0 is by Bold.</summary>
    [SkipUsual(0)] public int Weight { get; set => Set(ref field, Math.Clamp(value, 0, 999)); }
    /// <summary>The width of the letters from 1, the narrowest, to 9. 5 is normal. Few fonts have others.</summary>
    [SkipUsual(5)] public int FontWidth { get; set => Set(ref field, Math.Clamp(value, 1, 9)); } = 5;
    [SkipUsual(false)] public bool Underline { get; set => Set(ref field, value); }
    [SkipUsual(false)] public bool Strike { get; set => Set(ref field, value); }
    [SkipUsual(TextList.None)] public TextList List { get; set => Set(ref field, value); }
    /// <summary>More room between two lines that the writer made, in output pixels. It is on top of the line spacing.</summary>
    [SkipUsual(0.0)] public double ParagraphSpacing { get; set => Set(ref field, Math.Clamp(value, 0, 400)); }

    IReadOnlyList<string> _features = [];
    /// <summary>Choices of the font by their OpenType names, such as "tnum" for figures that are all as wide. "liga=0" turns one off.</summary>
    [SkipEmpty] public IReadOnlyList<string> Features { get => _features; set { if (_features.SequenceEqual(value ?? [])) return; _features = value?.ToArray() ?? []; Raise(nameof(Features)); } }

    IReadOnlyList<TextMark> _marks = [];
    /// <summary>The words that do not look as the rest. They go with the words: an edit of Text moves them, and they are the same on every screen.</summary>
    [SkipEmpty] public IReadOnlyList<TextMark> Marks { get => _marks; set { if (_marks.SequenceEqual(value ?? [])) return; _marks = value?.ToArray() ?? []; Raise(nameof(Marks)); } }

    /// <summary>The weight that the screens draw.</summary>
    internal int ShownWeight
    {
        get => Weight > 0 ? Weight : Bold ? 600 : 400;
        // Older content knows only these two.
        set => (Bold, Weight) = (value >= 600, value is 400 or 600 ? 0 : value);
    }

    /// <summary>The words and their marks, which an undo step takes back together.</summary>
    internal (string Text, IReadOnlyList<TextMark> Marks) Said { get => (Text, Marks); set => (Text, Marks) = value; }
}
