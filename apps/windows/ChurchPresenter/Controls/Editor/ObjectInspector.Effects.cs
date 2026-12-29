using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

// What an object is made of: the form of a shape, its fills, the code of a shader layer, the filters, and what a live picture shows.
public sealed partial class ObjectInspector
{
    // ---- Shape ----

    void ShowShape(List<CanvasObject> on)
    {
        var t = on[^1];
        InsPoints.Visibility = Ui.Vis(on.Exists(HasPoints));
        InsDepth.Visibility = Ui.Vis(on.Exists(HasDepth));
        FormPanel.Visibility = Ui.Vis(on.Exists(HasPoints) || on.Exists(HasDepth));
        Grid.SetColumn(InsDepth, on.Exists(HasPoints) ? 1 : 0);
        InsPoints.Label = t.Form == ShapeForm.Polygon ? "Corners" : t.Form == ShapeForm.Flower ? "Petals" : "Points";
        InsDepth.Label = t.Form switch { ShapeForm.Ring or ShapeForm.Cross => "Thickness", ShapeForm.Arc => "Length", ShapeForm.Trapezoid or ShapeForm.Parallelogram => "Slant", _ => "Depth" };
        (InsPoints.Sign, InsDepth.Sign) = (InsPoints.Label[..1], InsDepth.Label[..1]);
    }

    // ---- Fills ----

    static IReadOnlyList<FillUse> PaintsOf(CanvasObject o, PaintPart part) => part == PaintPart.Border && o.StrokeWidth <= 0 ? [] : o.Paints(part);

    /// <summary>The fills of a part, with the width of the border: a border without a fill has no width.</summary>
    static (PaintState, double) StateOf(CanvasObject o, PaintPart part) => (o.StateOf(part), part == PaintPart.Border ? o.StrokeWidth : 0);

    void Fill(FillList list, PaintPart part, string key, Func<CanvasObject, bool> on)
    {
        void Put(string step, IReadOnlyList<FillUse> rows, bool done) => Change(key, step, on, o => StateOf(o, part), (o, v) => { o.Restore(part, v.Item1); if (part == PaintPart.Border) o.StrokeWidth = v.Item2; },
            (o, was) => part == PaintPart.Border && rows.Count == 0 ? (was.Item1 with { More = Array.Empty<FillUse>() }, 0) : (o.With(part, rows, was.Item1), part == PaintPart.Border && was.Item2 <= 0 ? 4 : was.Item2), done);
        list.Changed += Put;
        list.Closed += Later;
        _table.Add(new(on, all => list.Show(PaintsOf(all[^1], part), all.Exists(o => !PaintsOf(o, part).SequenceEqual(PaintsOf(all[^1], part))))));
        _adds[part] = () =>
        {
            if (_shown.FindLast(o => on(o)) is not { } t || !Fields.IsEnabled) return;
            bool first = PaintsOf(t, part).Count == 0;
            // The color of a fill that is gone stays in the object, so "+" brings it back.
            var c = part switch { PaintPart.Box => t.Fill, PaintPart.Words => t.TextColor, _ => t.StrokeColor };
            var color = !first ? Color.FromArgb(0x66, 255, 255, 255) : part != PaintPart.Box || c is not { R: 0, G: 0, B: 0 } ? Color.FromArgb(255, c.R, c.G, c.B) : IsText(t) ? Color.FromArgb(0x99, 0, 0, 0) : Color.FromArgb(255, 255, 255, 255);
            list.OpenNext();
            Put(first ? $"Add {list.Thing.ToLowerInvariant()}" : "Add fill", PaintsOf(t, part).Append(FillUse.Of(color)).ToArray(), true);
        };
    }
    readonly Dictionary<PaintPart, Action> _adds = [];

    void OnColorAdded() => _adds[PaintPart.Words]();
    void OnFillAdded() => _adds[PaintPart.Box]();
    void OnBorderAdded() => _adds[PaintPart.Border]();

    void ShowBorder(List<CanvasObject> on)
    {
        InsDash.Visibility = Ui.Vis(on.Exists(HasDashes));
        InsGap.Visibility = Ui.Vis(on.Exists(o => HasDashes(o) && o.StrokeDash > 0));
    }

    /// <summary>The code that draws the other forms has no dashes.</summary>
    static bool HasDashes(CanvasObject o) => HasBorder(o) && (!IsShape(o) || o.Form is ShapeForm.Box or ShapeForm.Ellipse);

    static BorderPlace UsualPlace(CanvasObject o) => IsText(o) ? BorderPlace.Outside : BorderPlace.Inside;
    static int PlaceOf(CanvasObject o) => (int)(o.StrokePlace == BorderPlace.Usual ? UsualPlace(o) : o.StrokePlace) - 1;
    static void PlaceAt(CanvasObject o, int at) => o.StrokePlace = (BorderPlace)(at + 1) is var place && place == UsualPlace(o) ? BorderPlace.Usual : place;

    // ---- Shader layer ----

    const string OwnCode = "Own code";

    void ShowShader(List<CanvasObject> on)
    {
        var t = on[^1];
        bool same = Same(on, o => (o.Shader, o.Code));
        // A background cannot show itself, also not through another one.
        var names = ShaderCatalog.Backgrounds.Where(b => Within is not { } within || b != within && !ShaderCatalog.IsLoop(within.Name, b.Layers)).Select(b => b.Name).Prepend(OwnCode).ToList();
        if (t.Code.Length == 0 && t.Shader.Length > 0 && !names.Contains(t.Shader)) names.Add(t.Shader);
        InsShader.PlaceholderText = same ? "" : "Mixed";
        Choose(InsShader, names, !same ? -1 : t.Code.Length > 0 ? 0 : names.IndexOf(t.Shader));
        SourceValues.Show(same ? ShaderCatalog.InputsOf(t) : [], t.Values);
        var named = t.Code.Length == 0 ? ShaderCatalog.Find(t.Shader) : null;
        EditCode.Content = t.Code.Length > 0 ? Canvas?.ShowsCode == true ? "Hide code" : "Edit code" : $"Edit {t.Shader}";
        EditCode.Visibility = Ui.Vis(on.Count == 1 && (t.Code.Length > 0 ? CanShowCode : named is not null));
    }

    /// <summary>The Shader editor has a place of its own for the code.</summary>
    bool CanShowCode => Within is null && Canvas is not null;

    void OnShader(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || InsShader.SelectedItem is not string name) return;
        // The code of a layer starts with what the background looked like. The values of the old shader have no use for another one.
        Change("source", "Change shader", IsShader, o => (o.Shader, o.Code, o.Values), (o, v) => (o.Shader, o.Code, o.Values) = v, (o, was) =>
            name != OwnCode ? (name, "", ShaderValues.None) : was.Code.Length > 0 ? was : ("", ShaderCatalog.CodeOf(o) is { Length: > 0 } now ? now : ShaderCatalog.StarterCode(ShaderUse.Background), was.Values), true);
    }

    void OnShaderValues(ShaderValues values) => Change("values", "Change shader values", IsShader, o => o.Values, (o, v) => o.Values = v, (_, _) => values, false);

    void OnEditCode(object sender, RoutedEventArgs e)
    {
        if (Target is not { } t) return;
        if (t.Code.Length == 0) { if (ShaderCatalog.Find(t.Shader) is { } s) EditPage.Open(s); return; }
        if (Canvas is not { } canvas) return;
        canvas.ShowsCode = !canvas.ShowsCode;
        Refresh();
    }

    // ---- Filters ----

    void ShowFilters(CanvasObject t)
    {
        FiltersMixed.Visibility = Ui.Vis(_units.Exists(o => !o.Filters.SequenceEqual(t.Filters)));
        Filters.Show(t.Filters, t.Kind == CanvasKind.Filter ? "Without a filter this layer does nothing. Its filters change all that is below it." : t.Kind == CanvasKind.Group ? "None. A filter changes the whole group as one picture." : "None. A filter changes how this object looks, and it can move.");
    }

    void OnFilters(string step, IReadOnlyList<FilterUse> filters, bool done) => Change("filters", step, Unit, o => o.Filters, (o, v) => o.Filters = v, (_, _) => filters, done);

    // ---- What changes with the show ----

    /// <summary>The values of the choices in InsSource and InsShowFor, in their order.</summary>
    List<string> _sources = [], _showsFor = [];

    void ShowSource(CanvasObject t)
    {
        _sources = [.. IsForSlide ? [] : new[] { LiveParts.CurrentSlide, LiveParts.NextSlide }, .. LiveState.Current.Screens.Select(s => LiveParts.ScreenPrefix + s.Key)];
        if (!_sources.Contains(t.Source)) _sources.Add(t.Source);
        Choose(InsSource, _sources.Select(LiveParts.NameOf), _sources.IndexOf(t.Source));
    }

    void ShowRules(List<CanvasObject> on)
    {
        bool same = Same(on, o => o.Show);
        var t = on[0];
        InsShow.PlaceholderText = InsShowFor.PlaceholderText = "Mixed";
        InsShow.SelectedIndex = same ? (int)t.Show : -1;
        bool which = same && t.Show is ShowRule.TimerRuns or ShowRule.Captures;
        InsShowFor.Visibility = Ui.Vis(which);
        if (!which) return;
        bool timers = t.Show == ShowRule.TimerRuns;
        _showsFor = ["", .. timers ? LiveState.Current.Timers.Select(x => x.Name) : Captures.All.Select(x => x.Name)];
        foreach (var o in on) if (!_showsFor.Contains(o.ShowFor)) _showsFor.Add(o.ShowFor);
        Choose(InsShowFor, _showsFor.Select(n => n.Length > 0 ? n : timers ? "Any timer" : "Any recording or stream"), Same(on, o => o.ShowFor) ? _showsFor.IndexOf(t.ShowFor) : -1);
    }

    /// <summary>New items close an open list, so they come only when they are other ones.</summary>
    static void Choose(ComboBox box, IEnumerable<string> names, int at)
    {
        var all = names.ToList();
        if ((box.ItemsSource as List<string>)?.SequenceEqual(all) != true) box.ItemsSource = all;
        box.SelectedIndex = at;
    }

    void OnSource(object s, SelectionChangedEventArgs e)
    {
        if (_loading || _shown is not [var t] || InsSource.SelectedIndex < 0 || _sources[InsSource.SelectedIndex] is not { } source || source == t.Source) return;
        var name = LiveParts.NameFor(t, source, (Canvas?.Objects ?? []).Where(o => o != t).Select(o => o.Name));
        Change("source", "Change what it shows", Unit, o => (o.Source, o.Name), (o, v) => (o.Source, o.Name) = v, (_, _) => (source, name), true);
    }

    void OnShow(object s, SelectionChangedEventArgs e)
    {
        if (InsShow.SelectedIndex is >= 0 and var v) Change("show", "Change when it shows", Unit, o => (o.Show, o.ShowFor), (o, x) => (o.Show, o.ShowFor) = x, (_, _) => ((ShowRule)v, ""), true);
    }

    void OnShowFor(object s, SelectionChangedEventArgs e)
    {
        if (!_loading && InsShowFor.SelectedIndex >= 0 && _showsFor[InsShowFor.SelectedIndex] is { } name) Change("show for", "Change when it shows", Unit, o => o.ShowFor, (o, v) => o.ShowFor = v, (_, _) => name, true);
    }
}
