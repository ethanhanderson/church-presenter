using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The Effects tab of the inspector. It writes through the inspector, so a slider drag here is one undo step, as in the other tabs.
/// </summary>
public sealed partial class EffectsPanel : UserControl
{
    const string OwnCode = "Own code";

    bool _loading;

    public EffectsPanel() => InitializeComponent();

    internal bool ShowBlend { set => BlendBox.Visibility = Ui.Vis(value); }
    internal ObjectInspector Owner { get; set; } = null!;
    CanvasObject? Target => Owner.Target;

    public void Load(CanvasObject t)
    {
        _loading = true;
        IsEnabled = !t.IsLocked;
        bool code = t.Kind == CanvasKind.Shader;
        SourcePanel.Visibility = Ui.Vis(code);
        if (code) LoadSource(t);
        BlendBox.SelectedIndex = (int)t.Blend;
        Filters.Show(t.Filters, t.Kind == CanvasKind.Filter ? "Without a filter this layer does nothing. Its filters change all that is below it." : "None. A filter changes how this object looks, and it can move.");
        _loading = false;
    }

    void LoadSource(CanvasObject t)
    {
        // A background cannot show itself, also not through another one.
        var names = ShaderCatalog.Backgrounds.Where(b => Owner.Within is not { } within || b != within && !ShaderCatalog.IsLoop(within.Name, b.Layers)).Select(b => b.Name).Prepend(OwnCode).ToList();
        if (t.Code.Length == 0 && t.Shader.Length > 0 && !names.Contains(t.Shader)) names.Add(t.Shader);
        if (Source.ItemsSource is not List<string> old || !old.SequenceEqual(names)) Source.ItemsSource = names;
        Source.SelectedItem = t.Code.Length > 0 ? OwnCode : t.Shader;
        Values.Show(ShaderCatalog.InputsOf(t), t.Values);
        var named = t.Code.Length == 0 ? ShaderCatalog.Find(t.Shader) : null;
        EditCode.Content = t.Code.Length > 0 ? Owner.Canvas?.ShowsCode == true ? "Hide code" : "Edit code" : $"Edit {t.Shader}";
        EditCode.Visibility = Ui.Vis(t.Code.Length > 0 ? Owner.Canvas is not null : named is not null);
    }

    void OnSource(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || Target is not { } t || Source.SelectedItem is not string name) return;
        var to = name == OwnCode ? (Shader: "", Code: ShaderCatalog.CodeOf(t) is { Length: > 0 } now ? now : ShaderCatalog.StarterCode(ShaderUse.Background)) : (Shader: name, Code: "");
        // The values of the old shader have no use for another one. The code of a layer starts with what the background looked like.
        var values = name == OwnCode ? t.Values : ShaderValues.None;
        Owner.Change("source", "Change shader", o => (o.Shader, o.Code, o.Values), (o, v) => (o.Shader, o.Code, o.Values) = v, (to.Shader, to.Code, values), true);
    }

    void OnValues(ShaderValues values) { if (!_loading) Owner.Change("values", "Change shader values", o => o.Values, (o, v) => o.Values = v, values, false); }
    void OnBlend(object sender, SelectionChangedEventArgs e) { if (!_loading) Owner.Change("blend", "Change mix", o => o.Blend, (o, v) => o.Blend = v, (PictureBlend)Math.Max(0, BlendBox.SelectedIndex), true); }

    void OnEditCode(object sender, RoutedEventArgs e)
    {
        if (Target is not { } t) return;
        if (t.Code.Length == 0) { if (ShaderCatalog.Find(t.Shader) is { } s) EditPage.Open(s); return; }
        if (Owner.Canvas is not { } canvas) return;
        canvas.ShowsCode = !canvas.ShowsCode;
        Load(t);
    }

    void OnFilters(string step, IReadOnlyList<FilterUse> filters, bool done) => Owner.Change("filters", step, o => o.Filters, (o, v) => o.Filters = v, filters, done);
}
