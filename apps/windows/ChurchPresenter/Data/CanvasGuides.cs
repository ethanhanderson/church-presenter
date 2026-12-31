namespace ChurchPresenter.Data;

/// <summary>A line that a user puts on the canvases to place objects on. At is its X when it is upright, and its Y when it is level.</summary>
/// <param name="Set">The id of the layer set whose screens it is for; empty for all screens.</param>
/// <param name="Frame">The size of the slides that it is for, as <see cref="SlideSize.Key"/>; empty for the normal size.</param>
public sealed record CanvasGuide(double At, bool IsUpright, [property: SkipUsual("")] string Set = "", [property: SkipUsual("")] string Frame = "")
{
    /// <summary>The size of the frame in the direction in which the line moves.</summary>
    internal double Room => SlideSize.Parse(Frame) is { } size ? IsUpright ? size.W : size.H : -1;
}

/// <summary>
/// The guides of the open library. All editors have the same ones, so the slides, the themes and the props line up. Slides of another size
/// have guides of their own, and a version for the screens of a layer set has more. Ensures: each change by a user is one undo step.
/// </summary>
public static class CanvasGuides
{
    static IReadOnlyList<CanvasGuide> _all = [];
    static bool _isOn;

    public static IReadOnlyList<CanvasGuide> All { get => _all; private set { _all = value; Changed?.Invoke(); } }
    /// <summary>The canvases show the rulers and the guides, and objects snap to them.</summary>
    public static bool IsOn { get => _isOn; set { if (_isOn == value) return; _isOn = value; Changed?.Invoke(); } }
    public static event Action? Changed;

    /// <summary>What the library keeps of them.</summary>
    internal sealed record Setting(bool On, CanvasGuide[]? Guides);
    internal static Setting Now { get => new(IsOn, All.ToArray()); set { _isOn = value.On; All = (value.Guides ?? []).Where(g => g is not null && g.At >= 0 && g.At <= g.Room).ToArray(); } }

    /// <summary>The guides on a canvas that shows a version for a layer set, or with an empty id the whole slide.</summary>
    /// <param name="frame">The key of the size of the slide.</param>
    internal static IEnumerable<CanvasGuide> For(string set, string frame = "") => IsOn ? _all.Where(g => (g.Set.Length == 0 || g.Set == set) && g.Frame == frame) : [];

    /// <summary>Puts a guide in the place of another one. Without a new one it goes away, and without an old one it is another guide.</summary>
    internal static void Put(CanvasGuide? was, CanvasGuide? now)
    {
        if (was == now) return;
        var next = _all.Where(g => g != was && g != now).ToList();
        if (now is not null) next.Add(now);
        Step(was is null ? "Add guide" : now is null ? "Remove guide" : "Move guide", next.ToArray());
    }

    internal static void Clear(string set, string frame = "") => Step("Remove all guides", _all.Where(g => g.Frame != frame || g.Set.Length > 0 && g.Set != set).ToArray());

    static void Step(string name, IReadOnlyList<CanvasGuide> next)
    {
        var before = _all;
        if (!next.SequenceEqual(before)) UndoStack.Edit.Do(name, () => All = next, () => All = before);
    }
}
