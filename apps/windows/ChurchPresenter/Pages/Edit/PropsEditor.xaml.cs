using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The editor for a prop: objects on the shared canvas, as on a slide, and how the prop comes and goes. A change shows on the screens
/// at once while the prop is live.
/// </summary>
public sealed partial class PropsEditor : UserControl, IEditorView
{
    static readonly string[] Behind = ["Live slide", "Checkerboard", "Editor background"];
    static readonly string[] Clears = ["By hand", "After a time", "When its video ends"];

    readonly Dictionary<string, (HorizontalAlignment H, VerticalAlignment V)> _anchors = [];
    readonly ObjectWatch _objects;
    PropItem? _prop;
    CanvasObject? _selected;
    bool _hooked, _filling;

    static LiveState Live => LiveState.Current;

    public PropsEditor()
    {
        InitializeComponent();
        _objects = new(Live.NotifyOutput);
        PropClears.ItemsSource = Clears;
        PropPreviewBehind.ItemsSource = Behind;
        PropPreviewBehind.SelectedIndex = 0;
        MapAnchors();
        WireEvents();
        Loaded += (_, _) => Hook();
        Unloaded += (_, _) => Unhook();
    }

    void MapAnchors()
    {
        var (l, c, r) = (HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right);
        var (t, m, b) = (VerticalAlignment.Top, VerticalAlignment.Center, VerticalAlignment.Bottom);
        _anchors["TL"] = (l, t); _anchors["T"] = (c, t); _anchors["TR"] = (r, t);
        _anchors["L"] = (l, m); _anchors["C"] = (c, m); _anchors["R"] = (r, m);
        _anchors["BL"] = (l, b); _anchors["B"] = (c, b); _anchors["BR"] = (r, b);
    }

    ToggleButton AnchorButton(string key) => (ToggleButton)FindName("PropAnchor_" + key);

    void WireEvents()
    {
        PropDuplicate.Click += (_, _) => { if (_prop is { } p) EditSession.Open(ContentLists.Duplicate(p)); };
        PropDelete.Click += (_, _) => { if (_prop is { } p) Ask.Delete(PropDelete, p, () => ContentLists.Delete(p)); };
        PropShow.Click += (_, _) => { if (_prop is { } p) Live.ToggleProp(p.Name); };
        EdUndo.Click += (_, _) => UndoStack.Edit.Undo();
        EdRedo.Click += (_, _) => UndoStack.Edit.Redo();
        Canvas.Behind = BehindProp;
        PropPreviewBehind.SelectionChanged += (_, _) => Canvas.DrawPicture();
        SafeAreaToggle.Click += (_, _) => Canvas.ShowSafeArea = SafeAreaToggle.IsChecked == true;
        Canvas.SelectionChanged += (_, o) => Select(o);
        ObjectRows.SelectionChanged += (_, o) => Select(o);
        ObjectDone.Click += (_, _) => Select(null);
        PropName.LostFocus += (_, _) => CommitName();
        PropName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitName(); };
        ObjectName.LostFocus += (_, _) => CommitObjectName();
        ObjectName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitObjectName(); };
        PropInsertText.Click += (_, _) => Add(new() { Kind = CanvasKind.Text, Name = "Text", Text = "New text", X = 560, Y = 440, W = 800, H = 200, FontSize = 72 });
        MediaMenu.Opening += (_, _) => InsertMenus.Media(MediaMenu.Items, i => Add(InsertMenus.Picture(i)));
        ShapeFlyout.Opening += (_, _) => ShapeGallery.Fill();
        ShapeGallery.Picked += tile => { ShapeFlyout.Hide(); Add(ShaderCatalog.ShapeOf(tile.Effect)); };
        ShaderFlyout.Opening += (_, _) => ShaderGallery.Fill();
        ShaderGallery.Picked += tile => { ShaderFlyout.Hide(); Add(InsertMenus.Layer(tile)); };
        ShaderGallery.OwnClicked += () => { ShaderFlyout.Hide(); Add(InsertMenus.NewCode()); };
        FilterFlyout.Opening += (_, _) => FilterGallery.Fill();
        FilterGallery.Picked += tile => { FilterFlyout.Hide(); Add(ShaderCatalog.FilterLayer(tile.Name)); };
        PropClears.SelectionChanged += (_, _) => { if (!_filling && _prop is { } p) SetClears(PropClears.SelectedIndex == 1 ? p.AutoClear > 0 ? p.AutoClear : 30 : 0, PropClears.SelectedIndex == 2); };
        PropClearAfter.ValueChanged += (_, e) =>
        {
            if (_filling) return;
            // An empty box gives no number, so the last time comes back.
            if (double.IsNaN(e.NewValue)) Fill(); else SetClears(Math.Round(e.NewValue), false);
        };
        // The list tells of a chosen name, and the box of a typed one.
        PropCollection.SelectionChanged += (_, _) => { if (PropCollection.SelectedItem is string name) SetCollection(name); };
        PropCollection.TextSubmitted += (_, e) => { e.Handled = true; SetCollection(e.Text); };
        PropCollection.LostFocus += (_, _) => SetCollection(PropCollection.Text);
        PropEditorBg.ColorChanged += (_, c) => { if (_prop is { } p) Edit("Change prop editor background", p.EditorBackground, c, (x, v) => x.EditorBackground = v); };
        foreach (var (key, a) in _anchors) AnchorButton(key).Click += (_, _) => SetAnchor(a);
        Canvas.Loaded += (_, _) => Ins.Canvas = Canvas;
    }

    // ---- Lifetime ----

    void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        UndoStack.Edit.Changed += Refresh;
        Live.OutputChanged += OnOutput;
        _objects.Objects = _prop?.Objects;
    }

    void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        UndoStack.Edit.Changed -= Refresh;
        Live.OutputChanged -= OnOutput;
        _objects.Objects = null;
    }

    /// <summary>Shows a prop; the Edit page calls Activated next. Returns this editor, for the page to show.</summary>
    public PropsEditor Open(PropItem prop)
    {
        if (ReferenceEquals(prop, _prop)) return this;
        (_prop, _selected) = (prop, null);
        PropName.Text = prop.Name;
        if (_hooked) _objects.Objects = prop.Objects;
        return this;
    }

    public void Activated() { Hook(); Refresh(); }

    // The output changes every second while a prop counts down, so only the live parts are drawn again.
    void OnOutput()
    {
        if (!_hooked || _prop is null) return;
        UpdateLive();
        Canvas.DrawPicture();
    }

    // ---- Refresh ----

    void Refresh()
    {
        if (_prop is not { } p) return;
        if (_selected is not null && !p.Objects.Contains(_selected)) _selected = null;
        if (PropName.FocusState == FocusState.Unfocused) PropName.Text = p.Name;
        Fill();
        PropDelete.IsEnabled = PropCatalog.All.Count > 1;
        if (!ReferenceEquals(ObjectRows.Objects, p.Objects)) ObjectRows.Objects = p.Objects;
        if (!ReferenceEquals(Canvas.Objects, p.Objects)) Canvas.Objects = p.Objects;
        ShowSelection();
        UpdateLive();
        Canvas.DrawPicture();
        var u = UndoStack.Edit;
        (EdUndo.IsEnabled, EdRedo.IsEnabled) = (u.CanUndo, u.CanRedo);
        ToolTipService.SetToolTip(EdUndo, u.CanUndo ? $"Undo {u.UndoName} (Ctrl+Z)" : "Undo (Ctrl+Z)");
        ToolTipService.SetToolTip(EdRedo, u.CanRedo ? $"Redo {u.RedoName} (Ctrl+Y)" : "Redo (Ctrl+Y)");
    }

    /// <summary>Loads the fields of the prop. The guard stops their events from writing the values back.</summary>
    void Fill()
    {
        if (_prop is not { } p) return;
        _filling = true;
        foreach (var (key, a) in _anchors) AnchorButton(key).IsChecked = a.H == p.HAlign && a.V == p.VAlign;
        PropTransition.Place = TransitionPlace.Of(p);
        PropClears.SelectedIndex = p.ClearsAtEnd ? 2 : p.AutoClear > 0 ? 1 : 0;
        PropClearAfter.Visibility = Ui.Vis(p is { ClearsAtEnd: false, AutoClear: > 0 });
        if (p.AutoClear > 0) PropClearAfter.Value = p.AutoClear;
        PropClearNote.Text = !p.ClearsAtEnd ? "" : p.VideoSeconds > 0 ? $"Its video plays once, for {PropItem.Span(Math.Ceiling(p.VideoSeconds))}." : "This prop has no video, so it stays until you clear it.";
        PropClearNote.Visibility = Ui.Vis(p.ClearsAtEnd);
        PropCollection.ItemsSource = PropCatalog.Collections.ToList();
        if (PropCollection.FocusState == FocusState.Unfocused) { PropCollection.SelectedItem = p.Collection.Length > 0 ? p.Collection : null; PropCollection.Text = p.Collection; }
        PropEditorBg.Color = p.EditorBackground;
        _filling = false;
    }

    void UpdateLive()
    {
        foreach (var p in PropCatalog.All) p.IsLive = Live.IsPropOn(p.Name);
        bool live = _prop is { IsLive: true };
        PropShowText.Text = live ? "Clear prop" : "Show prop";
        PropShowIcon.Glyph = live ? "\uE894" : "\uE768";
    }

    void ShowSelection()
    {
        Canvas.SelectedObject = _selected;
        ObjectRows.SelectedObject = _selected;
        Ins.Target = _selected;
        PropPanel.Visibility = Ui.Vis(_selected is null);
        ObjectPanel.Visibility = Ui.Vis(_selected is not null);
        if (ObjectName.FocusState == FocusState.Unfocused) ObjectName.Text = _selected?.Name ?? "";
    }

    void Select(CanvasObject? o) { _selected = o; ShowSelection(); }

    // ---- What is behind the prop ----

    Items<PlanItem> BehindProp(PlanBuilder b) => PropPreviewBehind.SelectedIndex switch
    {
        1 => PlanBuilder.Empty(),
        2 => PlanBuilder.Behind(_prop?.EditorBackground ?? default),
        _ => b.Behind(Live.L("slide").IsOn && Live.LiveSlide is { } s ? s.Text : null),
    };

    // ---- Edits: each one is an undo step ----

    /// <summary>A new prop with one box in the bottom right corner, named so it does not clash with a prop that exists. It is not in the catalog yet.</summary>
    public static PropItem Blank() => PropCatalog.Box(Library.FreeName("New prop", PropCatalog.All.Select(p => p.Name)), "TEXT", Color.FromArgb(255, 0x25, 0x63, 0xEB), 1296, 792, 480, 144, HorizontalAlignment.Right, VerticalAlignment.Bottom);

    void Edit<T>(string name, T from, T to, Action<PropItem, T> set)
    {
        if (_filling || _prop is not { } p || EqualityComparer<T>.Default.Equals(from, to)) return;
        ContentLists.Edit(name, p, () => set(p, to), () => set(p, from));
    }

    void Add(CanvasObject o)
    {
        if (_prop is not { } p) return;
        ContentLists.Edit($"Add {o.Name}", p, () => { p.Objects.Add(o); _selected = o; }, () => { p.Objects.Remove(o); if (_selected == o) _selected = null; });
    }

    void SetAnchor((HorizontalAlignment H, VerticalAlignment V) to)
    {
        if (_prop is not { } p) return;
        Edit("Anchor prop", (p.HAlign, p.VAlign), to, (x, v) => (x.HAlign, x.VAlign) = v);
        Fill(); // A click on a checked cell unchecks it.
    }

    void SetClears(double seconds, bool atEnd)
    {
        if (_prop is { } p) Edit("Change when the prop clears", (p.AutoClear, p.ClearsAtEnd), (seconds, atEnd), (x, v) => Live.SetPropAutoClear(x.Name, v.Item1, v.Item2));
    }

    void SetCollection(string name)
    {
        if (_prop is { } p) Edit("Change prop collection", p.Collection, name.Trim(), (x, v) => x.Collection = v);
    }

    void CommitName()
    {
        if (_prop is not { } p) return;
        var (to, from) = (PropName.Text.Trim(), p.Name);
        if (to.Length == 0 || to == from) { PropName.Text = from; return; }
        if (PropCatalog.All.Any(x => x != p && x.Name.Equals(to, StringComparison.OrdinalIgnoreCase))) { PropName.Text = from; Live.Announce($"The name {to} is in use"); return; }
        ContentLists.Edit("Rename prop", p, () => p.Name = to, () => p.Name = from);
    }

    void CommitObjectName()
    {
        if (_prop is not { } p || _selected is not { } o) return;
        var (to, from) = (ObjectName.Text.Trim(), o.Name);
        if (to.Length == 0 || to == from) { ObjectName.Text = from; return; }
        ContentLists.Edit("Rename object", p, () => o.Name = to, () => o.Name = from);
    }
}
