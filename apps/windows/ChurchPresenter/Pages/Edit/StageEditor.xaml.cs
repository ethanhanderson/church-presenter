using ChurchPresenter.Data;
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
}

public sealed partial class StageEditor : UserControl, IEditorView
{
    public StageEditor()
    {
        InitializeComponent();
        Switch.Current = EditorKind.Stage;
        StageLayouts.ItemsSource = StageLayout.All;
        StageLayouts.SelectedIndex = 0;
    }

    public void Activated() { Switch.Current = EditorKind.Stage; }

    /// <summary>Selects a stage layout by name.</summary>
    public void OpenLayout(string name)
    {
        if (StageLayout.All.FirstOrDefault(l => l.Name == name) is { } layout) StageLayouts.SelectedItem = layout;
    }

    void OnStageLayoutChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StageLayouts.SelectedItem is not StageLayout l) return;
        StageCanvas.Layout = l;
        StageUsedBy.Text = l.UsedBy.Length > 0 ? $"Used by the {l.UsedBy} screen" : "Not used by any screen";
        StageElements.ItemsSource = l.Regions.Select(r => new RegionItem { Region = r }).ToList();
        StageElements.SelectedIndex = 0;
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
        if (_loading || double.IsNaN(sender.Value) || StageLayouts.SelectedItem is not StageLayout l) return;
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
        if (!ReferenceEquals(StageLayouts.SelectedItem, l)) return;
        _loading = true;
        StageElements.ItemsSource = l.Regions.Select(x => new RegionItem { Region = x }).ToList();
        StageElements.SelectedIndex = i;
        _loading = false;
        OnStageElementChanged(StageElements, null!);
    }
}
