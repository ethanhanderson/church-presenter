using ChurchPresenter.Data;
using Microsoft.UI.Xaml;

namespace ChurchPresenter.Controls.Editor;

// How the objects of a slide come in after it and go out before it.
public sealed partial class ObjectInspector
{
    /// <summary>The objects are on slides, so they can have builds.</summary>
    public bool HasBuilds { get; set; }

    /// <summary>One way of a build: its section, and where an object keeps it.</summary>
    sealed record Way(PanelSection Section, BuildFields Fields, string Name, Func<CanvasObject, ObjectBuild?> Get, Action<CanvasObject, ObjectBuild?> Set);

    Way[] _ways = [];

    void MakeBuildTable()
    {
        _ways = [new(ComesSection, ComesFields, "build in", o => o.ComesIn, (o, b) => o.ComesIn = b), new(GoesSection, GoesFields, "build out", o => o.GoesOut, (o, b) => o.GoesOut = b)];
        foreach (var way in _ways)
        {
            way.Section.Added += () => Add(way);
            way.Section.Removed += () => Change(way.Name, $"Remove {way.Name}", Unit, way.Get, way.Set, (_, _) => null, true);
            way.Fields.Changed += (key, change, done) => { Change($"{way.Name} {key}", $"Change {way.Name}", Unit, way.Get, way.Set, (_, was) => was is null ? null : change(was), done); Later(); };
            way.Fields.MoveAsked += at => PickMove(way, at);
        }
    }

    void ShowBuilds()
    {
        foreach (var way in _ways)
        {
            var on = _units.Where(o => way.Get(o) is not null).ToList();
            way.Section.Visibility = Ui.Vis(HasBuilds && _units.Count > 0);
            way.Section.IsEmpty = on.Count == 0;
            way.Fields.Show(on.Select(o => way.Get(o)!).ToList(), on.Exists(IsText));
        }
    }

    /// <summary>The new build is the last one of the slide. Several objects come together with one click.</summary>
    void Add(Way way)
    {
        int last = Selection?.Objects?.Select(o => o.Whole).SelectMany(o => new[] { o.ComesIn, o.GoesOut }).Max(b => b?.Order) ?? -1;
        var all = _units.ToList();
        Change(way.Name, $"Add {way.Name}", Unit, way.Get, way.Set, (o, was) => was ?? new(all.IndexOf(o) == 0 ? BuildStart.Click : BuildStart.With, Order: last + 1 + all.IndexOf(o)), true);
    }

    /// <summary>The whole visit to the picker is one undo step.</summary>
    void PickMove(Way way, FrameworkElement at)
    {
        var on = _units.Where(o => way.Get(o) is not null).ToList();
        if (on.Count == 0) return;
        var before = on.Select(way.Get).ToList();
        void Put(IReadOnlyList<ObjectBuild?> to) { for (int i = 0; i < on.Count; i++) way.Set(on[i], to[i]); }
        var place = new TransitionPlace($"Transition of the {way.Name}", () => way.Get(on[0])?.Move, t => { foreach (var o in on) if (way.Get(o) is { } b) way.Set(o, b with { Move = t }); }, () => (ObjectBuild.Usual, "the default for builds"));
        TransitionPicker.Open(at, place, () =>
        {
            var after = on.Select(way.Get).ToList();
            if (!after.SequenceEqual(before)) UndoStack.Edit.Record($"Change {way.Name}", () => Put(after), () => Put(before));
            Later();
        }, Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Left);
    }
}
