using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Pages.Edit;

/// <summary>One row of the Elements list: a stage region with its accent color and size.</summary>
public sealed class RegionItem
{
    public StageRegion Region { get; init; } = null!;
    public string Label => Region.Label;
    public Brush Fill => new SolidColorBrush(StageLayout.RegionAccent(Region.Kind));
    public string SizeText => $"{Region.W:0}×{Region.H:0}";

    // A list row without a name reads ToString() for UI Automation and screen readers; the label is the useful name.
    public override string ToString() => Label;
}

/// <summary>The Stage editor: one stage layout, its elements on the left, the selected element's place and size on the right.</summary>
public sealed partial class StageEditor : UserControl, IEditorView
{
    StageLayout? _layout;

    public StageEditor()
    {
        InitializeComponent();
        StageName.LostFocus += (_, _) => CommitName();
        StageName.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) CommitName(); };
        Loaded += (_, _) => UndoStack.Edit.Changed += RefreshUndo;
        Unloaded += (_, _) => UndoStack.Edit.Changed -= RefreshUndo;
    }

    /// <summary>Shows a layout; the Edit page calls Activated next. Returns this editor, for the page to show.</summary>
    public StageEditor Open(StageLayout layout)
    {
        if (ReferenceEquals(layout, _layout)) return this;
        _layout = layout;
        StageCanvas.Layout = layout;
        StageElements.ItemsSource = layout.Regions.Select(r => new RegionItem { Region = r }).ToList();
        StageElements.SelectedIndex = 0;
        return this;
    }

    public void Activated()
    {
        if (_layout is not { } l) return;
        StageName.Text = l.Name;
        StageUsedBy.Text = l.UsedBy.Length > 0 ? $"Used by the {l.UsedBy} screen" : "Not used by any screen";
        RefreshUndo();
    }

    void RefreshUndo()
    {
        var u = UndoStack.Edit;
        EdUndo.IsEnabled = u.CanUndo;
        EdRedo.IsEnabled = u.CanRedo;
        ToolTipService.SetToolTip(EdUndo, u.CanUndo ? $"Undo {u.UndoName} (Ctrl+Z)" : "Undo (Ctrl+Z)");
        ToolTipService.SetToolTip(EdRedo, u.CanRedo ? $"Redo {u.RedoName} (Ctrl+Y)" : "Redo (Ctrl+Y)");
        if (_layout is { } l && StageName.FocusState == FocusState.Unfocused) StageName.Text = l.Name;
    }

    void OnUndo(object sender, RoutedEventArgs e) => UndoStack.Edit.Undo();
    void OnRedo(object sender, RoutedEventArgs e) => UndoStack.Edit.Redo();

    /// <summary>Renames the layout as one undo step. Stage screens name their layout, so they follow the new name.</summary>
    void CommitName()
    {
        if (_layout is not { } l) return;
        var name = StageName.Text.Trim();
        var before = l.Name;
        if (name.Length == 0 || name == before || StageLayout.All.Any(x => x != l && x.Name == name)) { StageName.Text = before; return; }
        UndoStack.Edit.Do("Rename stage layout", () => Rename(l, before, name), () => Rename(l, name, before));
    }

    static void Rename(StageLayout layout, string from, string to)
    {
        layout.Name = to;
        foreach (var s in LiveState.Current.Screens.Where(s => s.Group == ScreenGroup.Stage && s.Look == from)) s.Look = to;
    }

    bool _loading;

    void OnStageElementChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StageElements.SelectedItem is not RegionItem r) return;
        StageCanvas.SelectedIndex = StageElements.SelectedIndex;
        StageElementName.Text = r.Label;
        _loading = true;
        RegX.Value = r.Region.X; RegY.Value = r.Region.Y; RegW.Value = r.Region.W; RegH.Value = r.Region.H;
        _loading = false;
    }

    /// <summary>Writes the four fields back to the selected region as one undo step. Regions are records, so the edit swaps in a copy.</summary>
    void OnRegionValue(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading || double.IsNaN(sender.Value) || _layout is not { } l) return;
        int i = StageElements.SelectedIndex;
        if (i < 0 || i >= l.Regions.Count) return;
        var before = l.Regions[i];
        var after = before with { X = RegX.Value, Y = RegY.Value, W = RegW.Value, H = RegH.Value };
        if (after == before) return;
        Put(l, i, after);
        UndoStack.Edit.Record($"Change {before.Label}", () => Put(l, i, after), () => Put(l, i, before));
    }

    /// <summary>Puts a region into a layout and shows it, if that layout is open.</summary>
    void Put(StageLayout l, int i, StageRegion r)
    {
        l.Regions[i] = r;
        if (!ReferenceEquals(_layout, l)) return;
        _loading = true;
        StageElements.ItemsSource = l.Regions.Select(x => new RegionItem { Region = x }).ToList();
        StageElements.SelectedIndex = i;
        _loading = false;
        OnStageElementChanged(StageElements, null!);
    }
}
