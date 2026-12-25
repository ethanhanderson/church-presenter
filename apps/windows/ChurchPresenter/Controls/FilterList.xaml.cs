using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// The filters on an object, a media item, a background or in a preset: add, set, order, turn off, take away, and save as a preset.
/// Ensures: Changed comes only from the user, with the name of the step, the new list, and false for a slider that still moves.
/// </summary>
public sealed partial class FilterList : UserControl
{
    /// <summary>The line of one filter: its switch, its values and its menu.</summary>
    sealed record Row(string Name, Expander Expander, CheckBox On, ShaderFields Fields, TextBlock Note, InfoBadge Slow);
    readonly List<Row> _rows = [];
    IReadOnlyList<FilterUse> _filters = [];
    /// <summary>The place of the filter that the user added last. It opens, because its values are what comes next.</summary>
    int _added = -1;
    bool _loading;

    public event Action<string, IReadOnlyList<FilterUse>, bool>? Changed;

    /// <summary>The user opens a filter in the editor, so a flyout that holds this list must close.</summary>
    public event Action? Leaves;

    public FilterList()
    {
        InitializeComponent();
        Loaded += (_, _) => { if (!_hears) { _hears = true; ShaderSpeed.Changed += OnSpeed; } ShowNotes(); };
        Unloaded += (_, _) => { if (_hears) { _hears = false; ShaderSpeed.Changed -= OnSpeed; } };
    }
    bool _hears;
    void OnSpeed() => DispatcherQueue.TryEnqueue(ShowNotes);

    /// <summary>False when the gallery is beside the list already.</summary>
    public bool ShowsAdd { get; set { field = value; AddFilter.Visibility = Ui.Vis(value); } } = true;

    /// <summary>The preset that this list belongs to; null for the filters of something else.</summary>
    public Shader? Preset { get => Gallery.Within; set => Gallery.Within = value; }

    /// <param name="hint">What to say when there is no filter.</param>
    public void Show(IReadOnlyList<FilterUse> filters, string hint)
    {
        _loading = true;
        _filters = filters;
        NoFilters.Text = hint;
        NoFilters.Visibility = Ui.Vis(filters.Count == 0);
        if (!_rows.Select(r => r.Name).SequenceEqual(filters.Select(f => f.Name)))
        {
            _rows.Clear();
            Rows.Children.Clear();
            for (int i = 0; i < filters.Count; i++) { _rows.Add(Make(filters[i].Name, i)); Rows.Children.Add(_rows[i].Expander); }
        }
        foreach (var (row, use) in _rows.Zip(filters))
        {
            row.On.IsChecked = use.IsOn;
            row.Fields.Show(ShaderCatalog.FindEffect(ShaderUse.Filter, use.Name)?.Inputs ?? [], use.Values);
        }
        ShowNotes();
        _loading = false;
    }

    /// <summary>What there is to know about each filter, also that it is slow on this graphics card.</summary>
    void ShowNotes()
    {
        foreach (var row in _rows)
        {
            var effect = ShaderCatalog.FindEffect(ShaderUse.Filter, row.Name);
            var text = effect is null ? "This filter is not in the library any more." : effect.IsPreset ? $"A preset: {string.Join(", ", effect.Filters.Select(f => f.Name))}. It is the same in every place that uses it."
                : effect.Inputs.Count == 0 ? "This filter has no values." : "";
            var slow = effect is null ? null : ShaderSpeed.Note(ShaderCatalog.CodesOf(effect));
            row.Note.Text = $"{text}{(text.Length > 0 && slow is not null ? "\n" : "")}{slow}";
            row.Note.Visibility = Ui.Has(row.Note.Text);
            row.Slow.Visibility = Ui.Vis(slow is not null);
            ToolTipService.SetToolTip(row.Slow, slow);
        }
    }

    public void Add(string name)
    {
        _added = _filters.Count;
        Set($"Add {name} filter", l => l.Add(new(name)));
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
        var slow = new InfoBadge { Style = (Style)Application.Current.Resources["CautionIconInfoBadgeStyle"], VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(slow, $"{name} is slow on this graphics card");
        var head = new Grid { ColumnSpacing = 4, ColumnDefinitions = { new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto } }, Children = { on, title, slow, more } };
        Grid.SetColumn(title, 1);
        Grid.SetColumn(slow, 2);
        Grid.SetColumn(more, 3);
        var fields = new ShaderFields();
        fields.Changed += v => { if (!_loading) Set("Change filter values", l => l[at] = l[at] with { Values = v.Count > 0 ? v : null }, done: false); };
        var note = new TextBlock { Style = (Style)Application.Current.Resources["EditorHintTextStyle"] };
        var box = new Expander { Header = head, Content = new StackPanel { Children = { note, fields } }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, IsExpanded = at == _added };
        AutomationProperties.SetName(box, name);
        AutomationProperties.SetAutomationId(box, $"Filter{at + 1}");
        return new(name, box, on, fields, note, slow);
    }

    void FillMenu(IList<MenuFlyoutItemBase> items, string name, int at)
    {
        items.Clear();
        items.Add(BinMenu.Command("Move up", "\uE74A", at > 0, () => Move(at, at - 1)));
        items.Add(BinMenu.Command("Move down", "\uE74B", at < _filters.Count - 1, () => Move(at, at + 1)));
        items.Add(new MenuFlyoutSeparator());
        if (ShaderCatalog.FindEffect(ShaderUse.Filter, name) is { } effect)
        {
            if (effect.IsPreset) items.Add(BinMenu.Command("Put its filters here", "\uE8FD", effect.Filters.Count > 0, () => { _added = -1; Set("Put the filters of the preset here", l => { l.RemoveAt(at); l.InsertRange(at, effect.Filters); }); }));
            items.Add(BinMenu.Command(effect.IsPreset ? "Edit this preset" : effect.Category == ShaderCatalog.Mine ? "Edit this filter" : "Make my own copy", "\uE70F", true, () => EditFilter(effect, at)));
        }
        items.Add(BinMenu.Command("Remove", "\uE74D", true, () => { _added = -1; Set("Remove filter", l => l.RemoveAt(at)); }));
    }

    void Move(int from, int to) { _added = -1; Set("Move filter", l => { var f = l[from]; l.RemoveAt(from); l.Insert(to, f); }); }

    /// <summary>A filter of the app cannot change, so the library gets a copy, and this place uses it.</summary>
    void EditFilter(Effect effect, int at)
    {
        var shader = ShaderCatalog.All.FirstOrDefault(s => s.Use == ShaderUse.Filter && s.Name == effect.Name);
        if (shader is null) { shader = ShaderCatalog.CopyOf(effect); Set("Use my own filter", l => l[at] = l[at] with { Name = shader.Name }); }
        Leaves?.Invoke();
        EditPage.Open(shader);
    }

    // ---- Presets ----

    void OnMoreOpening(object? sender, object e)
    {
        MoreMenu.Items.Clear();
        MoreMenu.Items.Add(BinMenu.Command("Save as preset…", "\uE74E", _filters.Count > 0, SavePreset));
        MoreMenu.Items.Add(BinMenu.Command("Remove all", "\uE74D", _filters.Count > 0, () => { _added = -1; Set("Remove all filters", l => l.Clear()); }));
    }

    void SavePreset() => Ask.Name(More, "Name of the preset", Library.FreeName("My look", ShaderCatalog.Taken(ShaderUse.Filter)), "Save", name =>
    {
        var preset = ShaderCatalog.Preset(name, _filters);
        ContentLists.Add($"Save {preset.Name}", preset);
        Gallery.Fill();
        PresetSaved?.Invoke();
        LiveState.Current.Announce($"{preset.Name} is with the filters, under {ShaderCatalog.Presets}");
    });

    /// <summary>A new preset is in the catalog, so a gallery beside this list must read it again.</summary>
    public event Action? PresetSaved;

    // ---- Changes ----

    void OnGalleryOpening(object? sender, object e) => Gallery.Fill();

    void OnPicked(EffectTile tile)
    {
        GalleryFlyout.Hide();
        Add(tile.Name);
    }

    void Set(string label, Action<List<FilterUse>> change, bool done = true)
    {
        var list = _filters.ToList();
        change(list);
        Changed?.Invoke(label, list.ToArray(), done);
    }
}
