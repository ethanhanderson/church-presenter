using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

// What an object is made of: the material of a shape, the code of a shader layer, the filters, and what a live picture shows.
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
        bool same = Same(on, o => o.Material);
        var material = same && t.Material.Length > 0 ? ShaderCatalog.FindEffect(ShaderUse.Shape, t.Material) : null;
        InsMaterial.Content = !same ? "Mixed" : t.Material.Length > 0 ? t.Material : "Plain color";
        MaterialGone.Visibility = Ui.Vis(same && t.Material.Length > 0 && material is null);
        MaterialValues.Show(material?.Inputs ?? [], t.Values);
        MaterialValues.Visibility = EditMaterial.Visibility = Ui.Vis(material is not null);
        EditMaterial.Content = material?.Category == ShaderCatalog.Mine ? "Edit this material" : "Make my own copy";
    }

    void OnMaterialValues(ShaderValues values) => Change("material values", "Change material values", IsShape, o => o.Values, (o, v) => o.Values = v, (_, _) => values, false);

    void OnMaterialOpening(object? s, object e)
    {
        Materials.Selected = _shown.FindLast(IsShape)?.Material is { Length: > 0 } now ? now : ShaderCatalog.PlainShape.Name;
        Materials.Fill();
    }

    void OnMaterial(EffectTile tile)
    {
        MaterialFlyout.Hide();
        string name = tile.Effect == ShaderCatalog.PlainShape ? "" : tile.Name;
        // The values of the old material have no use for another one.
        Change("material", "Change material", IsShape, o => (o.Material, o.Values), (o, v) => (o.Material, o.Values) = v, (_, _) => (name, ShaderValues.None), true);
    }

    /// <summary>A material of the app cannot change, so the library gets a copy, and the shapes use it.</summary>
    void OnEditMaterial(object s, RoutedEventArgs e)
    {
        if (_shown.FindLast(IsShape) is not { IsLocked: false } t || ShaderCatalog.FindEffect(ShaderUse.Shape, t.Material) is not { } effect) return;
        var shader = ShaderCatalog.All.FirstOrDefault(x => x.Use == ShaderUse.Shape && x.Name == effect.Name);
        if (shader is null)
        {
            shader = ShaderCatalog.CopyOf(effect);
            string name = shader.Name;
            Change("material", "Use my own material", IsShape, o => o.Material, (o, v) => o.Material = v, (_, _) => name, true);
        }
        EditPage.Open(shader);
    }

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
        FiltersMixed.Visibility = Ui.Vis(_shown.Exists(o => !o.Filters.SequenceEqual(t.Filters)));
        Filters.Show(t.Filters, t.Kind == CanvasKind.Filter ? "Without a filter this layer does nothing. Its filters change all that is below it." : "None. A filter changes how this object looks, and it can move.");
    }

    void OnFilters(string step, IReadOnlyList<FilterUse> filters, bool done) => Change("filters", step, All, o => o.Filters, (o, v) => o.Filters = v, (_, _) => filters, done);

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
        Change("source", "Change what it shows", All, o => (o.Source, o.Name), (o, v) => (o.Source, o.Name) = v, (_, _) => (source, name), true);
    }

    void OnShow(object s, SelectionChangedEventArgs e)
    {
        if (InsShow.SelectedIndex is >= 0 and var v) Change("show", "Change when it shows", All, o => (o.Show, o.ShowFor), (o, x) => (o.Show, o.ShowFor) = x, (_, _) => ((ShowRule)v, ""), true);
    }

    void OnShowFor(object s, SelectionChangedEventArgs e)
    {
        if (!_loading && InsShowFor.SelectedIndex >= 0 && _showsFor[InsShowFor.SelectedIndex] is { } name) Change("show for", "Change when it shows", All, o => o.ShowFor, (o, v) => o.ShowFor = v, (_, _) => name, true);
    }
}
