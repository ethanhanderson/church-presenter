using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The editor for a mask: objects on the shared canvas, over a sample picture that is bright where the layer shows. A change shows on
/// the screens at once when a layer set in use has the mask.
/// </summary>
public sealed partial class MaskEditor : UserControl, IEditorView
{
    readonly ObjectWatch _objects;
    Mask? _mask;
    CanvasObject? _selected;
    bool _hooked, _filling;

    public MaskEditor()
    {
        InitializeComponent();
        _objects = new(LiveState.Current.NotifyOutput);
        Canvas.Plan = b => _mask is { } m ? b.Sample(m, m.Objects.Where(o => !o.IsHidden)) : null;
        MaskName.LostFocus += (_, _) => CommitName();
        MaskName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitName(); };
        ObjectName.LostFocus += (_, _) => CommitObjectName();
        ObjectName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitObjectName(); };
        ObjectDone.Click += (_, _) => Select(null);
        Canvas.SelectionChanged += (_, o) => Select(o);
        Canvas.DeleteSelected = ObjectRows.DeleteSelected;
        Canvas.EditWords = Ins.EditWords;
        ObjectRows.SelectionChanged += (_, o) => Select(o);
        SafeAreaToggle.Click += (_, _) => Canvas.ShowSafeArea = SafeAreaToggle.IsChecked == true;
        foreach (var form in Enum.GetValues<ShapeForm>())
            ShapeMenu.Items.Add(BinMenu.Command(form.ToString(), "\uE739", true, () => Add(Mask.Area(form.ToString(), form, 660, 240, 600, 600))));
        InsertText.Click += (_, _) => Add(new() { Kind = CanvasKind.Text, Name = "Text", Text = "TEXT", X = 260, Y = 340, W = 1400, H = 400, FontSize = 320, Bold = true, Shadow = false, TextColor = Color.FromArgb(255, 255, 255, 255) });
        MediaMenu.Opening += (_, _) => InsertMenus.Media(MediaMenu.Items, i => Add(new() { Kind = CanvasKind.Media, Name = i.Name, MediaFile = i.Name, X = 0, Y = 0, W = 1920, H = 1080 }));
        Inverted.Toggled += (_, _) =>
        {
            if (_filling || _mask is not { } m || m.Inverted == Inverted.IsOn) return;
            bool to = Inverted.IsOn;
            ContentLists.Edit("Change what the mask hides", m, () => m.Inverted = to, () => m.Inverted = !to);
        };
        MaskDuplicate.Click += (_, _) => { if (_mask is { } m) EditSession.Open(ContentLists.Duplicate(m)); };
        MaskDelete.Click += (_, _) => { if (_mask is { } m) Ask.Delete(MaskDelete, m, () => ContentLists.Delete(m)); };
        EdUndo.Click += (_, _) => UndoStack.Edit.Undo();
        EdRedo.Click += (_, _) => UndoStack.Edit.Redo();
        Loaded += (_, _) => Hook();
        Unloaded += (_, _) => Unhook();
    }

    void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        UndoStack.Edit.Changed += Refresh;
        _objects.Objects = _mask?.Objects;
    }

    void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        UndoStack.Edit.Changed -= Refresh;
        _objects.Objects = null;
    }

    public MaskEditor Open(Mask mask)
    {
        if (ReferenceEquals(mask, _mask)) return this;
        (_mask, _selected) = (mask, null);
        MaskName.Text = mask.Name;
        if (_hooked) _objects.Objects = mask.Objects;
        return this;
    }

    public void Activated() { Hook(); Refresh(); }

    void Refresh()
    {
        if (_mask is not { } m) return;
        if (_selected is not null && !m.Objects.Contains(_selected)) _selected = null;
        if (MaskName.FocusState == FocusState.Unfocused) MaskName.Text = m.Name;
        (_filling, Inverted.IsOn, _filling) = (true, m.Inverted, false);
        if (!ReferenceEquals(ObjectRows.Objects, m.Objects)) ObjectRows.Objects = m.Objects;
        if (!ReferenceEquals(Canvas.Objects, m.Objects)) Canvas.Objects = m.Objects;
        var users = AppLibrary.UsedBy(m.Id);
        UsedBy.Text = users.Count == 0 ? "Not used yet" : string.Join("\n", users);
        ShowSelection();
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
        MaskTab.Visibility = Ui.Vis(_selected is null);
        ObjectPanel.Visibility = Ui.Vis(_selected is not null);
        if (ObjectName.FocusState == FocusState.Unfocused) ObjectName.Text = _selected?.Name ?? "";
    }

    void Select(CanvasObject? o) { _selected = o; ShowSelection(); }

    void Add(CanvasObject o)
    {
        if (_mask is not { } m) return;
        o.Among(m.Objects);
        ContentLists.Edit($"Add {o.Name}", m, () => { m.Objects.Add(o); _selected = o; }, () => { m.Objects.Remove(o); if (_selected == o) _selected = null; });
    }

    void CommitName()
    {
        if (_mask is not { } m) return;
        var (to, from) = (MaskName.Text.Trim(), m.Name);
        if (to.Length == 0 || to == from) { MaskName.Text = from; return; }
        if (MaskCatalog.All.Any(x => x != m && x.Name.Equals(to, StringComparison.OrdinalIgnoreCase))) { MaskName.Text = from; LiveState.Current.Announce($"The name {to} is in use"); return; }
        ContentLists.Edit("Rename mask", m, () => m.Name = to, () => m.Name = from);
    }

    void CommitObjectName()
    {
        if (_mask is not { } m || _selected is not { } o) return;
        var (to, from) = (ObjectName.Text.Trim(), o.Name);
        if (to.Length == 0 || to == from) { ObjectName.Text = from; return; }
        ContentLists.Edit("Rename object", m, () => o.Name = to, () => o.Name = from);
    }
}
