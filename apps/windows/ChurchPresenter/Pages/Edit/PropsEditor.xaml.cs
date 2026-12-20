using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The Props editor. A prop is one box; the shared canvas edits it through a proxy CanvasObject (one per prop, kept, so undo
/// steps that the canvas and the inspector record stay valid). The proxy is in output pixels, the prop in 1/12 pixel units.
/// </summary>
public sealed partial class PropsEditor : UserControl, IEditorView
{
    const double K = 12, FrameW = 1920, FrameH = 1080;
    static readonly (string Text, double Seconds)[] ClearChoices = [("Never", 0), ("10 s", 10), ("30 s", 30), ("1 min", 60), ("5 min", 300)];
    static readonly string[] TransitionNames = ["Cut", "Dissolve", "Push", "Wipe"];
    static readonly string[] Behind = ["Live slide", "Checkerboard", "Editor background"];

    readonly Dictionary<PropItem, CanvasObject> _proxies = [];
    readonly Dictionary<string, (HorizontalAlignment H, VerticalAlignment V)> _anchors = [];
    PropItem? _prop;
    List<PropItem> _shown = [];
    int _lastIndex, _mode = -1;
    bool _syncing, _hooked;
    string _underlayKey = "";

    public PropsEditor()
    {
        InitializeComponent();
        Switch.Current = EditorKind.Props;
        PropTransition.ItemsSource = TransitionNames;
        PropClearAfter.ItemsSource = ClearChoices.Select(c => c.Text).ToList();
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
        PropNew.Click += (_, _) => AddProp(false);
        PropDuplicate.Click += (_, _) => AddProp(true);
        PropDelete.Click += (_, _) => DeleteProp();
        PropShow.Click += (_, _) => ToggleShow();
        EdUndo.Click += (_, _) => UndoStack.Edit.Undo();
        EdRedo.Click += (_, _) => UndoStack.Edit.Redo();
        PropList.SelectionChanged += OnListSelection;
        PropPreviewBehind.SelectionChanged += (_, _) => ApplyBackdrop();
        SafeAreaToggle.Click += (_, _) => Canvas.ShowSafeArea = SafeAreaToggle.IsChecked == true;
        PropTabs.SelectionChanged += (_, _) => ShowTab();
        Canvas.SelectionChanged += (_, _) => Canvas.SelectedObject = _prop is null ? null : ProxyOf(_prop);
        PropName.LostFocus += (_, _) => CommitName();
        PropName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitName(); };
        PropMark.LostFocus += (_, _) => CommitMark();
        PropMark.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitMark(); };
        PropTransition.SelectionChanged += (_, _) => CommitTransition();
        PropClearAfter.SelectionChanged += (_, _) => CommitClearAfter();
        PropEditorBg.ColorChanged += (_, c) => CommitEditorBg(c);
        foreach (var key in _anchors.Keys)
        {
            var k = key;
            AnchorButton(k).Click += (_, _) => SetAnchor(_anchors[k].H, _anchors[k].V);
        }
    }

    // ---- Lifetime ----

    void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        UndoStack.Edit.Changed += OnEdited;
        LiveState.Current.OutputChanged += OnOutput;
    }

    void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        UndoStack.Edit.Changed -= OnEdited;
        LiveState.Current.OutputChanged -= OnOutput;
    }

    public void Activated()
    {
        // Each editor has its own switch; it keeps the last choice while hidden, so set it again.
        Switch.Current = EditorKind.Props;
        Hook();
        Refresh();
    }

    void OnEdited() => Refresh();

    // The output changes every second while a prop counts down, so only the live parts are redrawn.
    void OnOutput()
    {
        if (!_hooked || _prop is null) return;
        UpdateLive();
        ApplyUnderlay();
    }

    // ---- Proxy: the prop as one canvas object ----

    CanvasObject ProxyOf(PropItem p)
    {
        if (_proxies.TryGetValue(p, out var o)) return o;
        o = new CanvasObject { CornerRadius = 24, Shadow = false, ScaleToFit = false, Bold = true, Align = TextAlign.Center };
        var proxy = o;
        proxy.PropertyChanged += (_, _) => { if (!_syncing) WriteBack(p, proxy); };
        _proxies[p] = o;
        return o;
    }

    /// <summary>Where the prop's top left corner is on the frame, in output pixels.</summary>
    static (double X, double Y) Position(PropItem p)
    {
        var m = p.Place;
        return (AxisPos((int)Axis(p.HAlign), m.Left, m.Right, p.W * K, FrameW), AxisPos((int)Axis(p.VAlign), m.Top, m.Bottom, p.H * K, FrameH));
    }

    // 0 near edge, 1 far edge, 2 centered (stretch counts as centered).
    static int Axis(HorizontalAlignment a) => a switch { HorizontalAlignment.Left => 0, HorizontalAlignment.Right => 1, _ => 2 };
    static int Axis(VerticalAlignment a) => a switch { VerticalAlignment.Top => 0, VerticalAlignment.Bottom => 1, _ => 2 };

    static double AxisPos(int axis, double near, double far, double size, double total) => axis switch
    {
        0 => near * K,
        1 => total - size - far * K,
        _ => (total - size + (near - far) * K) / 2,
    };

    // The margins that put a box of this size at this position, for an anchor. Only the anchor side gets a margin.
    static (double Near, double Far) AxisMargins(int axis, double pos, double size, double total)
    {
        if (axis == 0) return (pos / K, 0);
        if (axis == 1) return (0, (total - pos - size) / K);
        var d = (2 * pos - (total - size)) / K;
        return (Math.Max(d, 0), Math.Max(-d, 0));
    }

    static Thickness PlaceFor(HorizontalAlignment ha, VerticalAlignment va, double x, double y, double w, double h)
    {
        var (l, r) = AxisMargins(Axis(ha), x, w, FrameW);
        var (t, b) = AxisMargins(Axis(va), y, h, FrameH);
        return new Thickness(l, t, r, b);
    }

    void PullProxy(PropItem p)
    {
        var o = ProxyOf(p);
        var (x, y) = Position(p);
        _syncing = true;
        try
        {
            o.Name = p.Name;
            o.Kind = p.Mark.Length == 0 ? CanvasKind.Shape : CanvasKind.Text;
            (o.X, o.Y, o.W, o.H) = (x, y, p.W * K, p.H * K);
            o.Fill = p.FillColor;
            o.Text = p.Mark;
            o.TextColor = p.MarkColor;
            o.FontSize = Math.Min(p.H * K * 0.5, 72);
        }
        finally { _syncing = false; }
    }

    void WriteBack(PropItem p, CanvasObject o)
    {
        if (o.Fill != p.FillColor) p.FillColor = o.Fill;
        p.Mark = o.Text;
        p.MarkColor = o.TextColor;
        p.W = o.W / K;
        p.H = o.H / K;
        p.Place = PlaceFor(p.HAlign, p.VAlign, o.X, o.Y, o.W, o.H);
        var kind = p.Mark.Length == 0 ? CanvasKind.Shape : CanvasKind.Text;
        if (o.Kind == kind) return;
        _syncing = true;
        o.Kind = kind;
        _syncing = false;
    }

    // ---- Refresh ----

    void Refresh()
    {
        var catalog = ShowPage.PropCatalog;
        if (catalog.Count == 0) return;
        if (_prop is null || !catalog.Contains(_prop)) _prop = catalog[Math.Clamp(_lastIndex, 0, catalog.Count - 1)];
        _lastIndex = catalog.IndexOf(_prop);
        _syncing = true;
        try
        {
            RefreshList(catalog);
            PullProxy(_prop);
            PullFields(_prop);
            PropTitle.Text = _prop.Name;
            PropDelete.IsEnabled = catalog.Count > 1;
        }
        finally { _syncing = false; }
        BindCanvas();
        UpdateLive();
        UpdateUndo();
        ApplyBackdrop();
    }

    // PropCatalog is a plain List, so the list view needs a new source after an add or a remove.
    void RefreshList(List<PropItem> catalog)
    {
        if (!_shown.SequenceEqual(catalog))
        {
            _shown = [.. catalog];
            PropList.ItemsSource = _shown;
        }
        if (!ReferenceEquals(PropList.SelectedItem, _prop)) PropList.SelectedItem = _prop;
    }

    void BindCanvas()
    {
        var proxy = ProxyOf(_prop!);
        if (Canvas.Objects is not { Count: 1 } objs || !ReferenceEquals(objs[0], proxy)) Canvas.Objects = new List<CanvasObject> { proxy };
        Canvas.SelectedObject = proxy;
        Ins.Target = proxy;
    }

    void PullFields(PropItem p)
    {
        if (PropName.Text != p.Name) PropName.Text = p.Name;
        if (PropMark.Text != p.Mark) PropMark.Text = p.Mark;
        foreach (var (key, a) in _anchors) AnchorButton(key).IsChecked = a.H == p.HAlign && a.V == p.VAlign;
        PropTransition.SelectedItem = p.Transition;
        PropClearAfter.SelectedIndex = Array.FindIndex(ClearChoices, c => c.Seconds == LiveState.Current.PropAutoClear(p.Name));
        PropEditorBg.Color = p.EditorBackground;
    }

    void UpdateUndo()
    {
        var u = UndoStack.Edit;
        EdUndo.IsEnabled = u.CanUndo;
        EdRedo.IsEnabled = u.CanRedo;
        ToolTipService.SetToolTip(EdUndo, u.CanUndo ? $"Undo {u.UndoName} (Ctrl+Z)" : "Undo (Ctrl+Z)");
        ToolTipService.SetToolTip(EdRedo, u.CanRedo ? $"Redo {u.RedoName} (Ctrl+Y)" : "Redo (Ctrl+Y)");
    }

    static bool IsOn(PropItem p) => LiveState.Current.L("props") is { IsOn: true } l && l.Content == p.Name;

    void UpdateLive()
    {
        foreach (var p in ShowPage.PropCatalog) p.IsLive = IsOn(p);
        var live = _prop is not null && IsOn(_prop);
        PropShowText.Text = live ? "Clear prop" : "Show prop";
        PropShowIcon.Glyph = live ? "\uE894" : "\uE768";
    }

    // ---- Backdrop and underlay ----

    void ApplyBackdrop()
    {
        if (_prop is null) return;
        var mode = PropPreviewBehind.SelectedIndex;
        Canvas.Backdrop = mode switch
        {
            1 => ThumbView.TransparentBackdrop(),
            2 => new SolidColorBrush(_prop.EditorBackground),
            _ => null,
        };
        if (mode != _mode) _underlayKey = "";
        _mode = mode;
        ApplyUnderlay();
    }

    void ApplyUnderlay()
    {
        var key = _mode == 0 ? LiveWords() ?? "" : "off";
        var tag = _mode + "|" + key;
        if (tag == _underlayKey) return;
        _underlayKey = tag;
        Canvas.Underlay = _mode == 0 ? BuildLiveUnderlay(LiveWords()) : null;
    }

    static string? LiveWords()
    {
        var live = LiveState.Current;
        return live.L("slide").IsOn && live.LiveSlide is { } s ? s.Text : null;
    }

    // Program output colors: a dark gradient and white words, as a screen shows a slide.
    static UIElement BuildLiveUnderlay(string? words)
    {
        var grid = new Grid
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new(0, 0), EndPoint = new(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(255, 0x3A, 0x35, 0x52), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb(255, 0x1C, 0x22, 0x36), Offset = 1 },
                },
            },
        };
        var hint = words is null;
        grid.Children.Add(new TextBlock
        {
            Text = hint ? "No slide is live" : words,
            FontSize = hint ? 56 : 96,
            FontWeight = hint ? Microsoft.UI.Text.FontWeights.Normal : Microsoft.UI.Text.FontWeights.Bold,
            Foreground = new SolidColorBrush(hint ? Color.FromArgb(140, 255, 255, 255) : Colors.White),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(160),
        });
        return grid;
    }

    // ---- Commands ----

    void OnListSelection(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || PropList.SelectedItem is not PropItem p || ReferenceEquals(p, _prop)) return;
        _prop = p;
        Refresh();
    }

    void ShowTab()
    {
        var tab = PropTabs.Items.IndexOf(PropTabs.SelectedItem);
        PropPanel.Visibility = tab == 0 ? Visibility.Visible : Visibility.Collapsed;
        Ins.Visibility = tab == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (tab == 0 || _prop is null) return;
        // SelectedTab has no change notice, so the target is set again to make the inspector read it.
        Ins.SelectedTab = tab - 1;
        Ins.Target = null;
        Ins.Target = ProxyOf(_prop);
    }

    void ToggleShow()
    {
        if (_prop is null) return;
        LiveState.Current.SetProp(IsOn(_prop) ? "" : _prop.Name);
        UpdateLive();
    }

    string UniqueName(string baseName)
    {
        var names = ShowPage.PropCatalog.Select(p => p.Name).ToHashSet();
        if (!names.Contains(baseName)) return baseName;
        for (var n = 2; ; n++) if (!names.Contains($"{baseName} {n}")) return $"{baseName} {n}";
    }

    PropItem MakeProp(bool copy)
    {
        if (!copy || _prop is not { } o)
            return new PropItem
            {
                Name = UniqueName("New prop"), Meta = "Bottom right", Mark = "TEXT", FillColor = Color.FromArgb(255, 0x25, 0x63, 0xEB),
                W = 40, H = 12, Place = new Thickness(0, 0, 12, 12), HAlign = HorizontalAlignment.Right, VAlign = VerticalAlignment.Bottom,
            };
        return new PropItem
        {
            Name = UniqueName(o.Name + " copy"), Meta = o.Meta, Mark = o.Mark, Fill = o.Fill, MarkColor = o.MarkColor,
            W = o.W, H = o.H, Place = o.Place, HAlign = o.HAlign, VAlign = o.VAlign, Transition = o.Transition, EditorBackground = o.EditorBackground,
        };
    }

    void AddProp(bool copy)
    {
        if (_prop is null) return;
        var np = MakeProp(copy);
        var seconds = copy ? LiveState.Current.PropAutoClear(_prop.Name) : 0;
        var before = _prop;
        var list = ShowPage.PropCatalog;
        UndoStack.Edit.Do(copy ? "Duplicate prop" : "New prop",
            () => { list.Insert(list.IndexOf(before) + 1, np); LiveState.Current.SetPropAutoClear(np.Name, seconds); np.AutoClear = seconds; _prop = np; },
            () => { list.Remove(np); _prop = before; });
    }

    void DeleteProp()
    {
        var list = ShowPage.PropCatalog;
        if (_prop is null || list.Count < 2) return;
        var p = _prop;
        var index = list.IndexOf(p);
        var wasOn = IsOn(p);
        UndoStack.Edit.Do("Delete prop",
            () => { list.Remove(p); if (wasOn) LiveState.Current.SetProp(""); },
            () => { list.Insert(Math.Min(index, list.Count), p); _prop = p; });
    }

    // ---- Prop panel edits: each one is an undo step ----

    void Edit<T>(string name, T from, T to, Action<PropItem, T> set)
    {
        if (_prop is not { } p || EqualityComparer<T>.Default.Equals(from, to)) return;
        UndoStack.Edit.Do(name, () => set(p, to), () => set(p, from));
    }

    void SetAnchor(HorizontalAlignment ha, VerticalAlignment va)
    {
        if (_prop is not { } p) return;
        var (oh, ov, op) = (p.HAlign, p.VAlign, p.Place);
        var (x, y) = Position(p);
        var np = PlaceFor(ha, va, x, y, p.W * K, p.H * K);
        UndoStack.Edit.Do("Anchor prop", () => (p.HAlign, p.VAlign, p.Place) = (ha, va, np), () => (p.HAlign, p.VAlign, p.Place) = (oh, ov, op));
        // A click on a checked cell would uncheck it; the refresh above checks it again.
        PullFields(p);
    }

    void CommitName()
    {
        if (_syncing || _prop is not { } p) return;
        var to = PropName.Text.Trim();
        var taken = ShowPage.PropCatalog.Any(o => !ReferenceEquals(o, p) && o.Name == to);
        if (to.Length == 0 || taken) { PropName.Text = p.Name; return; }
        var from = p.Name;
        if (from == to) return;
        UndoStack.Edit.Do("Rename prop", () => Rename(p, from, to), () => Rename(p, to, from));
    }

    // The engine keys the live prop and the auto-clear time by name, so both follow a rename.
    static void Rename(PropItem p, string from, string to)
    {
        var live = LiveState.Current;
        var wasOn = IsOn(p);
        var auto = live.PropAutoClear(from);
        p.Name = to;
        live.SetPropAutoClear(from, 0);
        live.SetPropAutoClear(to, auto);
        if (wasOn) live.SetProp(to);
    }

    void CommitMark()
    {
        if (_syncing || _prop is not { } p) return;
        Edit("Change prop words", p.Mark, PropMark.Text, (x, v) => x.Mark = v);
    }

    void CommitTransition()
    {
        if (_syncing || _prop is not { } p || PropTransition.SelectedItem is not string to) return;
        Edit("Change prop transition", p.Transition, to, (x, v) => x.Transition = v);
    }

    void CommitClearAfter()
    {
        var i = PropClearAfter.SelectedIndex;
        if (_syncing || _prop is not { } p || i < 0) return;
        var live = LiveState.Current;
        Edit("Change prop clear time", live.PropAutoClear(p.Name), ClearChoices[i].Seconds, (x, v) => { live.SetPropAutoClear(x.Name, v); x.AutoClear = v; });
    }

    void CommitEditorBg(Color c)
    {
        if (_prop is not { } p) return;
        Edit("Change prop editor background", p.EditorBackground, c, (x, v) => x.EditorBackground = v);
    }
}
