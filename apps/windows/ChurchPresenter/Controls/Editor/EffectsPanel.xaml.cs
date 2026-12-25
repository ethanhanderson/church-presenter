using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The Effects tab of the inspector. It writes through the inspector, so a slider drag here is one undo step, as in the other tabs.
/// </summary>
public sealed partial class EffectsPanel : UserControl
{
    const string OwnCode = "Own code";

    /// <summary>The line of one filter: its switch, its values and its menu.</summary>
    sealed record Row(string Name, Expander Expander, CheckBox On, ShaderFields Fields, TextBlock Gone);
    readonly List<Row> _rows = [];
    bool _loading;

    public EffectsPanel() => InitializeComponent();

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
        LoadRows(t);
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

    // ---- Filters ----

    void LoadRows(CanvasObject t)
    {
        NoFilters.Text = t.Kind == CanvasKind.Filter ? "Without a filter this layer does nothing. Its filters change all that is below it." : "None. A filter changes how this object looks, and it can move.";
        NoFilters.Visibility = Ui.Vis(t.Filters.Count == 0);
        if (!_rows.Select(r => r.Name).SequenceEqual(t.Filters.Select(f => f.Name)))
        {
            _rows.Clear();
            Rows.Children.Clear();
            for (int i = 0; i < t.Filters.Count; i++) { _rows.Add(Make(t.Filters[i].Name, i)); Rows.Children.Add(_rows[i].Expander); }
        }
        foreach (var (row, use) in _rows.Zip(t.Filters))
        {
            row.On.IsChecked = use.IsOn;
            var effect = ShaderCatalog.FindEffect(ShaderUse.Filter, use.Name);
            row.Gone.Text = effect is null ? "This filter is not in the library any more." : effect.Inputs.Count == 0 ? "This filter has no values." : "";
            row.Gone.Visibility = Ui.Has(row.Gone.Text);
            row.Fields.Show(effect?.Inputs ?? [], use.Values);
        }
    }

    Row Make(string name, int at)
    {
        var on = new CheckBox { MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(on, $"{name} is on");
        AutomationProperties.SetAutomationId(on, $"FilterOn{at + 1}");
        on.Click += (_, _) => Set("Turn filter on or off", l => l[at] = l[at] with { IsOn = on.IsChecked == true });
        var title = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var more = new Button { Style = (Style)Application.Current.Resources["IconButtonStyle"], Content = new FontIcon { Glyph = "\uE712", FontSize = 14 } };
        AutomationProperties.SetName(more, $"More for {name}");
        AutomationProperties.SetAutomationId(more, $"FilterMore{at + 1}");
        var menu = new MenuFlyout();
        menu.Opening += (_, _) => FillMenu(menu.Items, name, at);
        more.Flyout = menu;
        var head = new Grid { ColumnSpacing = 4, ColumnDefinitions = { new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto } }, Children = { on, title, more } };
        Grid.SetColumn(title, 1);
        Grid.SetColumn(more, 2);
        var fields = new ShaderFields();
        fields.Changed += v => { if (!_loading) Set("Change filter values", l => l[at] = l[at] with { Values = v.Count > 0 ? v : null }, commit: false); };
        var gone = new TextBlock { Style = (Style)Application.Current.Resources["EditorHintTextStyle"] };
        var box = new Expander { Header = head, Content = new StackPanel { Children = { gone, fields } }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, IsExpanded = at == _added };
        AutomationProperties.SetName(box, name);
        AutomationProperties.SetAutomationId(box, $"Filter{at + 1}");
        return new(name, box, on, fields, gone);
    }

    /// <summary>The place of the filter that the user added last. It opens, because its values are what comes next.</summary>
    int _added = -1;

    void FillMenu(IList<MenuFlyoutItemBase> items, string name, int at)
    {
        items.Clear();
        int count = Target?.Filters.Count ?? 0;
        items.Add(BinMenu.Command("Move up", "\uE74A", at > 0, () => Move(at, at - 1)));
        items.Add(BinMenu.Command("Move down", "\uE74B", at < count - 1, () => Move(at, at + 1)));
        items.Add(new MenuFlyoutSeparator());
        if (ShaderCatalog.FindEffect(ShaderUse.Filter, name) is { } effect)
            items.Add(BinMenu.Command(effect.Category == ShaderCatalog.Mine ? "Edit this filter" : "Make my own copy", "\uE70F", true, () => EditFilter(effect, at)));
        items.Add(BinMenu.Command("Remove", "\uE74D", true, () => { _added = -1; Set("Remove filter", l => l.RemoveAt(at)); }));
    }

    void Move(int from, int to) { _added = -1; Set("Move filter", l => { var f = l[from]; l.RemoveAt(from); l.Insert(to, f); }); }

    /// <summary>A filter of the app cannot change, so the library gets a copy, and this object uses it.</summary>
    void EditFilter(Effect effect, int at)
    {
        var shader = ShaderCatalog.All.FirstOrDefault(s => s.Use == ShaderUse.Filter && s.Name == effect.Name);
        if (shader is null) { shader = ShaderCatalog.CopyOf(effect); Set("Use my own filter", l => l[at] = l[at] with { Name = shader.Name }); }
        EditPage.Open(shader);
    }

    void OnGalleryOpening(object? sender, object e) { Gallery.Selected = ""; Gallery.Fill(); }

    void OnPicked(Effect effect)
    {
        GalleryFlyout.Hide();
        _added = Target?.Filters.Count ?? 0;
        Set($"Add {effect.Name} filter", l => l.Add(new(effect.Name)));
    }

    void Set(string label, Action<List<FilterUse>> change, bool commit = true)
    {
        if (Target is not { } t) return;
        var list = t.Filters.ToList();
        change(list);
        Owner.Change<IReadOnlyList<FilterUse>>("filters", label, o => o.Filters, (o, v) => o.Filters = v, list.ToArray(), commit);
    }
}
