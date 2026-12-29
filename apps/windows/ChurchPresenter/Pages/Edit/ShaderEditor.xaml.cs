using System.ComponentModel;
using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The editor for the shaders of the library. A background is a canvas with layers, as a slide is. A filter, a transition and a
/// material show a sample over their code. A preset shows a sample and its filters. A change shows on the screens at once when the shader is live.
/// </summary>
public sealed partial class ShaderEditor : UserControl, IEditorView
{
    static readonly PlanBuilder Builder = new(XamlFonts.Measure, _ => 0);

    readonly ObjectWatch _layers;
    Shader? _shader;
    CanvasObject? _selected;
    /// <summary>The values that the sample of a filter or a transition shows. The library does not keep them.</summary>
    ShaderValues _try = ShaderValues.None;
    bool _hooked;
    /// <summary>The filters before a slider moved, until the step is on the undo stack.</summary>
    (Shader Shader, string Step, IReadOnlyList<FilterUse> Before)? _changing;
    readonly DispatcherTimer _rest;

    public ShaderEditor()
    {
        InitializeComponent();
        _layers = new(OnLayers);
        // Words without a slide on the screens show a sample, so an empty layer is not a riddle.
        Canvas.Behind = _ => PlanBuilder.Empty();
        ShaderName.LostFocus += (_, _) => CommitName();
        ShaderName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitName(); };
        ShaderNote.LostFocus += (_, _) => { if (_shader is { } s && s.Note != ShaderNote.Text) { var (to, from) = (ShaderNote.Text, s.Note); ContentLists.Edit("Change shader note", s, () => s.Note = to, () => s.Note = from); } };
        LayerName.LostFocus += (_, _) => CommitLayerName();
        LayerName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitLayerName(); };
        LayerDone.Click += (_, _) => Select(null);
        Canvas.SelectionChanged += (_, o) => Select(o);
        Canvas.DeleteSelected = LayerList.DeleteSelected;
        Canvas.EditWords = Ins.EditWords;
        LayerList.SelectionChanged += (_, o) => Select(o);
        ShaderFlyout.Opening += (_, _) => { ShaderGallery.Within = _shader; ShaderGallery.Fill(); };
        ShaderGallery.Picked += t => { ShaderFlyout.Hide(); Add(InsertMenus.Layer(t)); };
        ShaderGallery.OwnClicked += () => { ShaderFlyout.Hide(); Add(InsertMenus.NewCode()); };
        MediaMenu.Opening += (_, _) => InsertMenus.Media(MediaMenu.Items, i => { var o = Full(CanvasKind.Media, i.Name); o.MediaFile = i.Name; Add(o); });
        TextMenu.Opening += (_, _) => FillTextMenu();
        FilterFlyout.Opening += (_, _) => FilterGallery.Fill();
        FilterGallery.Picked += t => { FilterFlyout.Hide(); Add(ShaderCatalog.FilterLayer(t.Name)); };
        ShapeFlyout.Opening += (_, _) => ShapeGallery.Fill();
        ShapeGallery.Picked += t => { ShapeFlyout.Hide(); Add(ShaderCatalog.ShapeOf(t.Effect)); };
        AllFilters.Changed += OnFilters;
        _rest = Ui.Pause(500, KeepFilters);
        EdUndo.Click += (_, _) => UndoStack.Edit.Undo();
        EdRedo.Click += (_, _) => UndoStack.Edit.Redo();
        TryFields.Changed += v => { _try = v; ShowSample(); };
        Loaded += (_, _) => Hook();
        Unloaded += (_, _) => Unhook();
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => { if (Visibility == Visibility.Collapsed) Code.Leave(); });
    }

    void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        UndoStack.Edit.Changed += Refresh;
        UndoStack.Edit.Settling += KeepFilters;
        Follow(_shader);
    }

    void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        UndoStack.Edit.Changed -= Refresh;
        UndoStack.Edit.Settling -= KeepFilters;
        KeepFilters();
        Follow(null);
    }

    Shader? _followed;
    void Follow(Shader? s)
    {
        if (_followed is not null) _followed.PropertyChanged -= OnShader;
        _followed = s;
        if (s is not null) s.PropertyChanged += OnShader;
        _layers.Objects = s?.Layers;
    }

    public ShaderEditor Open(Shader shader)
    {
        if (ReferenceEquals(shader, _shader)) return this;
        Code.Leave();
        KeepFilters();
        (_shader, _try) = (shader, ShaderValues.None);
        _selected = shader.Layers.Count == 1 ? shader.Layers[0] : null;
        Ins.Within = shader;
        ShaderName.Text = shader.Name;
        Follow(shader);
        return this;
    }

    public void Activated() { Hook(); Refresh(); }

    // ---- Refresh ----

    /// <summary>A layer changed, also during a drag: the screens that show this background follow.</summary>
    void OnLayers() { LiveState.Current.NotifyOutput(); ShowCode(); }

    void OnShader(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Shader.Filters)) ShowFilters();
        else if (e.PropertyName != nameof(Shader.Code)) return;
        ShowSample();
        ShowCode();
        LiveState.Current.NotifyOutput();
    }

    void Refresh()
    {
        if (_shader is not { } s) return;
        if (_selected is not null && !s.Layers.Contains(_selected)) _selected = null;
        bool layers = s.Use == ShaderUse.Background;
        var kind = s.Use switch { ShaderUse.Filter => "Filter", ShaderUse.Transition => "Transition", ShaderUse.Shape => "Shape material", _ => "Shader" };
        if (s.IsPreset) kind = "Preset of filters";
        if (ShaderName.FocusState == FocusState.Unfocused) ShaderName.Text = s.Name;
        if (ShaderNote.FocusState == FocusState.Unfocused) ShaderNote.Text = s.Note;
        (UseText.Text, ShaderTitle.Text) = (kind, kind);
        Navigator.Visibility = InsertButtons.Visibility = Canvas.Visibility = ShaderTransition.Visibility = UsedPanel.Visibility = Ui.Vis(layers);
        TryBox.Visibility = Ui.Vis(!layers);
        TryValues.Visibility = Ui.Vis(!layers && !s.IsPreset);
        AllFilters.Visibility = Ui.Vis(layers || s.IsPreset);
        TryHint.Text = s.Use switch { ShaderUse.Filter => "Each object with this filter has its own values.", ShaderUse.Shape => "Each shape of this material has its own values.", _ => "Each slide or media item with this transition has its own values." };
        ShowFilters();
        if (!ReferenceEquals(LayerList.Objects, s.Layers)) LayerList.Objects = s.Layers;
        if (!ReferenceEquals(Canvas.Objects, s.Layers)) Canvas.Objects = s.Layers;
        if (layers)
        {
            ShaderTransition.Place = TransitionPlace.Of(s);
            var users = AppLibrary.UsedBy(s.Id);
            UsedBy.Text = users.Count == 0 ? "Not used yet" : string.Join("\n", users);
        }
        ShowSelection();
        ShowSample();
        var u = UndoStack.Edit;
        (EdUndo.IsEnabled, EdRedo.IsEnabled) = (u.CanUndo, u.CanRedo);
        ToolTipService.SetToolTip(EdUndo, u.CanUndo ? $"Undo {u.UndoName} (Ctrl+Z)" : "Undo (Ctrl+Z)");
        ToolTipService.SetToolTip(EdRedo, u.CanRedo ? $"Redo {u.RedoName} (Ctrl+Y)" : "Redo (Ctrl+Y)");
    }

    void ShowFilters()
    {
        if (_shader is not { } s) return;
        AllFilters.Preset = s.IsPreset ? s : null;
        Canvas.Filters = s.Filters;
        AllFilters.Show(s.Filters, s.IsPreset ? "Without a filter this preset does nothing." : "None. A filter here changes the whole shader, with all its layers.");
    }

    /// <summary>A change shows at once. A slider makes one step when it rests.</summary>
    void OnFilters(string step, IReadOnlyList<FilterUse> filters, bool done)
    {
        if (_shader is not { } s) return;
        if (_changing is { } open && open.Step != step) KeepFilters();
        _changing ??= (s, step, s.Filters);
        s.Filters = filters;
        _rest.Stop();
        if (done) KeepFilters(); else _rest.Start();
    }

    void KeepFilters()
    {
        _rest.Stop();
        if (_changing is not var (shader, step, before)) return;
        _changing = null;
        var after = shader.Filters;
        ContentLists.Edit(step, shader, () => shader.Filters = after, () => shader.Filters = before);
    }

    void ShowSample()
    {
        if (_shader is not { Use: not ShaderUse.Background } s) return;
        TryFields.Show(s.Inputs, _try);
        TryPanel.Show(ItemPicture.Whole(Builder.Try(s, _try)));
    }

    /// <summary>The code pane shows the code of the selected layer, or of the filter or transition. Without code the picture gets its place.</summary>
    void ShowCode()
    {
        bool on = true;
        if (_shader is { Use: not ShaderUse.Background, IsPreset: false } s) Code.Show(s, s.Code, code => s.Code = code, () => true);
        else if (_selected is { Kind: CanvasKind.Shader, Code.Length: > 0 } layer) Code.Show(layer, layer.Code, code => layer.Code = code, () => _shader is { } b && ShaderCatalog.CodesOf(b).Contains(new(layer.Code, true)));
        else { on = false; Code.Leave(); }
        CodePane.Visibility = Ui.Vis(on);
        CodeRow.Height = on ? new(2, GridUnitType.Star) : new(0);
    }

    void ShowSelection()
    {
        Canvas.SelectedObject = _selected;
        LayerList.SelectedObject = _selected;
        Ins.Target = _selected;
        ShaderTab.Visibility = Ui.Vis(_selected is null);
        LayerPanel.Visibility = Ui.Vis(_selected is not null);
        if (LayerName.FocusState == FocusState.Unfocused) LayerName.Text = _selected?.Name ?? "";
        ShowCode();
    }

    void Select(CanvasObject? o) { _selected = o; ShowSelection(); }

    // ---- Changes ----

    static CanvasObject Full(CanvasKind kind, string name) => new() { Kind = kind, Name = name, X = 0, Y = 0, W = 1920, H = 1080 };

    /// <summary>Puts a new layer over the selected one, or on top.</summary>
    void Add(CanvasObject o)
    {
        if (_shader is not { } s) return;
        int at = _selected is { } below && s.Layers.IndexOf(below) is >= 0 and var i ? i + 1 : s.Layers.Count;
        ContentLists.Edit($"Add {o.Name}", s, () => { s.Layers.Insert(Math.Min(at, s.Layers.Count), o); _selected = o; }, () => { s.Layers.Remove(o); if (_selected == o) _selected = null; });
    }

    /// <summary>Words from the show, or words of its own. The screens put the live ones in place of the name in braces.</summary>
    void FillTextMenu()
    {
        TextMenu.Items.Clear();
        void Item(string text, string words, double size) => TextMenu.Items.Add(BinMenu.Command(text, "\uE8D2", true, () =>
        {
            var o = Full(CanvasKind.Text, text);
            (o.X, o.Y, o.W, o.H, o.Text, o.FontSize) = (160, 240, 1600, 600, words, size);
            Add(o);
        }));
        Item("Text", "New text", 120);
        TextMenu.Items.Add(new MenuFlyoutSeparator());
        Item("Live words", "{words}", 120);
        Item("Title of the live item", "{title}", 120);
        foreach (var t in LiveState.Current.Timers) Item($"Timer: {t.Name}", $"{{timer:{t.Name}}}", 240);
    }

    void CommitName()
    {
        if (_shader is not { } s) return;
        var (to, from) = (ShaderName.Text.Trim(), s.Name);
        if (to.Length == 0 || to == from) { ShaderName.Text = from; return; }
        if (ShaderCatalog.Taken(s.Use, s).Contains(to, StringComparer.OrdinalIgnoreCase)) { ShaderName.Text = from; LiveState.Current.Announce($"The name {to} is in use"); return; }
        ContentLists.Edit("Rename shader", s, () => s.Name = to, () => s.Name = from);
    }

    void CommitLayerName()
    {
        if (_shader is not { } s || _selected is not { } o) return;
        var (to, from) = (LayerName.Text.Trim(), o.Name);
        if (to.Length == 0 || to == from) { LayerName.Text = from; return; }
        ContentLists.Edit("Rename layer", s, () => o.Name = to, () => o.Name = from);
    }
}
