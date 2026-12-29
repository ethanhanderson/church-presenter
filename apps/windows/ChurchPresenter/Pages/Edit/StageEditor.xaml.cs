using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The editor for a stage layout: objects on the shared canvas, as on a slide, with live words and pictures. A change shows at once on the
/// stage screens that have the layout.
/// </summary>
public sealed partial class StageEditor : UserControl, IEditorView
{
    readonly ObjectWatch _objects;
    StageLayout? _layout;
    CanvasObject? _selected;
    bool _hooked, _filling;

    static LiveState Live => LiveState.Current;

    public StageEditor()
    {
        InitializeComponent();
        _objects = new(Live.NotifyOutput);
        StageDuplicate.Click += (_, _) => { if (_layout is { } l) EditSession.Open(ContentLists.Duplicate(l)); };
        StageDelete.Click += (_, _) => { if (_layout is { } l) Ask.Delete(StageDelete, l, () => ContentLists.Delete(l)); };
        EdUndo.Click += (_, _) => UndoStack.Edit.Undo();
        EdRedo.Click += (_, _) => UndoStack.Edit.Redo();
        Canvas.Behind = _ => PlanBuilder.Behind(Colors.Black);
        SafeAreaToggle.Click += (_, _) => Canvas.ShowSafeArea = SafeAreaToggle.IsChecked == true;
        Canvas.SelectionChanged += (_, o) => Select(o);
        Canvas.DeleteSelected = ObjectRows.DeleteSelected;
        Canvas.EditWords = Ins.EditWords;
        ObjectRows.SelectionChanged += (_, o) => Select(o);
        ObjectDone.Click += (_, _) => Select(null);
        LayoutName.LostFocus += (_, _) => CommitName();
        LayoutName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitName(); };
        ObjectName.LostFocus += (_, _) => CommitObjectName();
        ObjectName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitObjectName(); };
        Insert.Inserted += Add;
        Canvas.Loaded += (_, _) => Ins.Canvas = Canvas;
        Loaded += (_, _) => Hook();
        Unloaded += (_, _) => Unhook();
    }

    void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        UndoStack.Edit.Changed += Refresh;
        Live.OutputChanged += ShowScreens;
        _objects.Objects = _layout?.Objects;
    }

    void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        UndoStack.Edit.Changed -= Refresh;
        Live.OutputChanged -= ShowScreens;
        _objects.Objects = null;
    }

    /// <summary>Shows a layout; the Edit page calls Activated next. Returns this editor, for the page to show.</summary>
    public StageEditor Open(StageLayout layout)
    {
        if (ReferenceEquals(layout, _layout)) return this;
        (_layout, _selected) = (layout, null);
        LayoutName.Text = layout.Name;
        if (_hooked) _objects.Objects = layout.Objects;
        return this;
    }

    public void Activated() { Hook(); Refresh(); }

    void Refresh()
    {
        if (_layout is not { } l) return;
        if (_selected is not null && !l.Objects.Contains(_selected)) _selected = null;
        if (LayoutName.FocusState == FocusState.Unfocused) LayoutName.Text = l.Name;
        StageDelete.IsEnabled = StageLayout.All.Count > 1;
        if (!ReferenceEquals(ObjectRows.Objects, l.Objects)) ObjectRows.Objects = l.Objects;
        if (!ReferenceEquals(Canvas.Objects, l.Objects)) Canvas.Objects = l.Objects;
        ShowSelection();
        ShowScreens();
        Canvas.DrawPicture();
        var u = UndoStack.Edit;
        (EdUndo.IsEnabled, EdRedo.IsEnabled) = (u.CanUndo, u.CanRedo);
        ToolTipService.SetToolTip(EdUndo, u.CanUndo ? $"Undo {u.UndoName} (Ctrl+Z)" : "Undo (Ctrl+Z)");
        ToolTipService.SetToolTip(EdRedo, u.CanRedo ? $"Redo {u.RedoName} (Ctrl+Y)" : "Redo (Ctrl+Y)");
    }

    void ShowSelection()
    {
        Canvas.SelectedObject = _selected;
        ObjectRows.SelectedObject = _selected;
        Ins.Target = _selected;
        LayoutPanel.Visibility = Ui.Vis(_selected is null);
        ObjectPanel.Visibility = Ui.Vis(_selected is not null);
        if (ObjectName.FocusState == FocusState.Unfocused) ObjectName.Text = _selected?.Name ?? "";
    }

    void Select(CanvasObject? o) { _selected = o; ShowSelection(); }

    // ---- Screens ----

    /// <summary>A check box for each stage screen. The one that shows this layout is checked, and it is off to another click, because a screen always has a layout.</summary>
    void ShowScreens()
    {
        if (_layout is not { } l) return;
        var screens = Live.ScreensIn(ScreenGroup.Stage).ToList();
        _filling = true;
        if (!ScreenChecks.Children.OfType<CheckBox>().Select(c => c.Tag).SequenceEqual(screens))
        {
            ScreenChecks.Children.Clear();
            foreach (var s in screens)
            {
                var check = new CheckBox { Tag = s };
                check.Checked += (_, _) => { if (!_filling && _layout is { } now) s.Look = now.Name; };
                ScreenChecks.Children.Add(check);
            }
        }
        foreach (var c in ScreenChecks.Children.OfType<CheckBox>())
        {
            var s = (Screen)c.Tag;
            bool has = s.Look == l.Name;
            (c.Content, c.IsChecked, c.IsEnabled) = (has || s.Look.Length == 0 ? s.Name : $"{s.Name} (has {s.Look})", has, !has);
            AutomationProperties.SetName(c, s.Name);
        }
        _filling = false;
        NoScreens.Visibility = Ui.Vis(screens.Count == 0);
    }

    // ---- Edits: each one is an undo step ----

    void Add(CanvasObject o)
    {
        if (_layout is not { } l) return;
        o.Among(l.Objects);
        ContentLists.Edit($"Add {o.Name}", l, () => { l.Objects.Add(o); _selected = o; }, () => { l.Objects.Remove(o); if (_selected == o) _selected = null; });
    }

    void CommitName()
    {
        if (_layout is not { } l) return;
        var (to, from) = (LayoutName.Text.Trim(), l.Name);
        if (to.Length == 0 || to == from) { LayoutName.Text = from; return; }
        if (StageLayout.All.Any(x => x != l && x.Name.Equals(to, StringComparison.OrdinalIgnoreCase))) { LayoutName.Text = from; Live.Announce($"The name {to} is in use"); return; }
        // The stage screens name their layout, and they follow the new name.
        ContentLists.Edit("Rename stage layout", l, () => l.Name = to, () => l.Name = from);
    }

    void CommitObjectName()
    {
        if (_layout is not { } l || _selected is not { } o) return;
        var (to, from) = (ObjectName.Text.Trim(), o.Name);
        if (to.Length == 0 || to == from) { ObjectName.Text = from; return; }
        ContentLists.Edit("Rename object", l, () => o.Name = to, () => o.Name = from);
    }
}
