using System.Collections.ObjectModel;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
  private readonly Dictionary<int, int> _fillGradientStopIndex = [];
  private readonly Dictionary<int, int> _strokeGradientStopIndex = [];
  private int _interactivePreviewFillIndex = -1;
  private int _interactivePreviewStrokeIndex = -1;
  private int _interactivePreviewEffectIndex = -1;
  private bool _interactiveEffectMutated;
  private bool _suppressInspectorPaintRowBinding;

  public ObservableCollection<EditorInspectorFillRowViewModel> FillRows { get; } = [];

  public ObservableCollection<EditorInspectorStrokeRowViewModel> StrokeRows { get; } = [];

  public ObservableCollection<EditorInspectorShadowRowViewModel> ShadowRows { get; } = [];

  public ObservableCollection<EditorInspectorEffectRowViewModel> EffectRows { get; } = [];

  private int _selectedFillRowIndex = -1;

  private int _selectedStrokeRowIndex = -1;

  private int _selectedShadowRowIndex = -1;

  private int _selectedEffectRowIndex = -1;

  internal int PendingEffectSettingsIndex { get; set; } = -1;

  public int SelectedFillRowIndex
  {
    get => _selectedFillRowIndex;
    set => SelectFillRow(value);
  }

  public int SelectedStrokeRowIndex
  {
    get => _selectedStrokeRowIndex;
    set => SelectStrokeRow(value);
  }

  public bool CanReorderFills => FillRows.Count > 1;

  public bool CanReorderStrokes => StrokeRows.Count > 1;

  public bool CanReorderShadows => ShadowRows.Count > 1;

  public bool CanReorderEffects => EffectRows.Count > 1;

  internal int InteractivePreviewFillIndex => _interactivePreviewFillIndex;

  internal int InteractivePreviewStrokeIndex => _interactivePreviewStrokeIndex;

  internal void ArmInteractivePaintPreview(InspectorGeometryComponent component, int entryIndex)
  {
    switch (component)
    {
      case InspectorGeometryComponent.FillOpacity:
        _interactivePreviewFillIndex = entryIndex;
        _liveProperties.Note(EditorLivePropertyKind.Paint);
        break;
      case InspectorGeometryComponent.StrokeOpacity:
      case InspectorGeometryComponent.StrokeWidth:
        _interactivePreviewStrokeIndex = entryIndex;
        _liveProperties.Note(EditorLivePropertyKind.Paint);
        break;
    }
  }

  internal void ArmInteractiveEffectPreview(int entryIndex)
  {
    _interactivePreviewEffectIndex = entryIndex;
    _liveProperties.Note(EditorLivePropertyKind.Effects);
  }

  /// <summary>
  /// Writes the legacy drop-shadow projection once, when an effect scrub session ends.
  /// </summary>
  private void ProjectInteractiveEffectsIfNeeded()
  {
    if (!_interactiveEffectMutated || SelectedLayer == null)
      return;

    LayerEffectStack.ProjectDropShadows(SelectedLayer);
    _interactiveEffectMutated = false;
  }

  internal LayerFillModel? GetFillAt(int index)
  {
    if (SelectedLayer?.Fills is not { } fills || index < 0 || index >= fills.Count)
      return null;

    return fills[index];
  }

  internal LayerStrokeModel? GetStrokeAt(int index)
  {
    if (SelectedLayer?.Strokes is not { } strokes || index < 0 || index >= strokes.Count)
      return null;

    return strokes[index];
  }

  public void AddFill()
  {
    CommitLayerMutation(layer =>
    {
      layer.Fills ??= [];
      layer.Fills.Insert(0, CreateDefaultFill(layer));
    });
    NotifyInspectorPaintState();
    SelectFillRow(0);
  }

  public void RemoveFillAt(int index)
  {
    string? layerId = SelectedLayer?.Id;
    CommitLayerMutation(layer =>
    {
      if (layer.Fills is { } fills && index >= 0 && index < fills.Count)
        fills.RemoveAt(index);
    });
    if (!string.IsNullOrWhiteSpace(layerId))
      SelectLayerById(layerId);
    NotifyInspectorPaintState();
    SelectFillRow(FillRows.Count == 0 ? -1 : Math.Min(index, FillRows.Count - 1));
  }

  public void AddStroke()
  {
    CommitLayerMutation(layer =>
    {
      layer.Strokes ??= [];
      layer.Strokes.Insert(0, CreateDefaultStroke(layer));
    });
    NotifyInspectorPaintState();
    SelectStrokeRow(0);
  }

  public void RemoveStrokeAt(int index)
  {
    string? layerId = SelectedLayer?.Id;
    CommitLayerMutation(layer =>
    {
      if (layer.Strokes is { } strokes && index >= 0 && index < strokes.Count)
        strokes.RemoveAt(index);
    });
    if (!string.IsNullOrWhiteSpace(layerId))
      SelectLayerById(layerId);
    NotifyInspectorPaintState();
    SelectStrokeRow(StrokeRows.Count == 0 ? -1 : Math.Min(index, StrokeRows.Count - 1));
  }

  public void SelectFillRow(int index)
  {
    if (_suppressInspectorPaintRowBinding)
    {
      _selectedFillRowIndex = index;
      return;
    }

    int fill = index >= 0 && index < FillRows.Count ? index : -1;
    bool fillChanged = _selectedFillRowIndex != fill;
    bool strokeChanged = _selectedStrokeRowIndex != -1;
    bool shadowChanged = _selectedShadowRowIndex != -1;
    bool effectChanged = _selectedEffectRowIndex != -1;
    _selectedFillRowIndex = fill;
    if (strokeChanged)
      _selectedStrokeRowIndex = -1;
    if (shadowChanged)
      _selectedShadowRowIndex = -1;
    if (effectChanged)
      _selectedEffectRowIndex = -1;

    if (fillChanged)
    {
      OnPropertyChanged(nameof(SelectedFillRowIndex));
      foreach (EditorInspectorFillRowViewModel row in FillRows)
        row.NotifySelection();
    }

    if (strokeChanged)
    {
      OnPropertyChanged(nameof(SelectedStrokeRowIndex));
      foreach (EditorInspectorStrokeRowViewModel row in StrokeRows)
        row.NotifySelection();
    }

    if (shadowChanged)
    {
      OnPropertyChanged(nameof(SelectedShadowRowIndex));
      foreach (EditorInspectorShadowRowViewModel row in ShadowRows)
        row.NotifySelection();
    }

    if (effectChanged)
    {
      OnPropertyChanged(nameof(SelectedEffectRowIndex));
      foreach (EditorInspectorEffectRowViewModel row in EffectRows)
        row.NotifySelection();
    }
  }

  public void SelectStrokeRow(int index)
  {
    if (_suppressInspectorPaintRowBinding)
    {
      _selectedStrokeRowIndex = index;
      return;
    }

    int stroke = index >= 0 && index < StrokeRows.Count ? index : -1;
    bool strokeChanged = _selectedStrokeRowIndex != stroke;
    bool fillChanged = _selectedFillRowIndex != -1;
    bool shadowChanged = _selectedShadowRowIndex != -1;
    bool effectChanged = _selectedEffectRowIndex != -1;
    _selectedStrokeRowIndex = stroke;
    if (fillChanged)
      _selectedFillRowIndex = -1;
    if (shadowChanged)
      _selectedShadowRowIndex = -1;
    if (effectChanged)
      _selectedEffectRowIndex = -1;

    if (strokeChanged)
    {
      OnPropertyChanged(nameof(SelectedStrokeRowIndex));
      foreach (EditorInspectorStrokeRowViewModel row in StrokeRows)
        row.NotifySelection();
    }

    if (fillChanged)
    {
      OnPropertyChanged(nameof(SelectedFillRowIndex));
      foreach (EditorInspectorFillRowViewModel row in FillRows)
        row.NotifySelection();
    }

    if (shadowChanged)
    {
      OnPropertyChanged(nameof(SelectedShadowRowIndex));
      foreach (EditorInspectorShadowRowViewModel row in ShadowRows)
        row.NotifySelection();
    }

    if (effectChanged)
    {
      OnPropertyChanged(nameof(SelectedEffectRowIndex));
      foreach (EditorInspectorEffectRowViewModel row in EffectRows)
        row.NotifySelection();
    }
  }

  public void ReorderFills(IReadOnlyList<int> fromIndices)
  {
    string? selectedId = GetFillAt(_selectedFillRowIndex)?.Id;
    bool applied = false;
    CommitLayerMutation(layer =>
    {
      if (layer.Fills is { } fills)
        applied = PaintStackReorder.TryApply(fills, fromIndices);
    });
    if (!applied)
    {
      RefreshInspectorPaintRows();
      return;
    }

    RelabelFillRows();
    SelectFillRow(IndexOfFillId(selectedId));
  }

  public void ReorderStrokes(IReadOnlyList<int> fromIndices)
  {
    string? selectedId = GetStrokeAt(_selectedStrokeRowIndex)?.Id;
    bool applied = false;
    CommitLayerMutation(layer =>
    {
      if (layer.Strokes is { } strokes)
        applied = PaintStackReorder.TryApply(strokes, fromIndices);
    });
    if (!applied)
    {
      RefreshInspectorPaintRows();
      return;
    }

    RelabelStrokeRows();
    SelectStrokeRow(IndexOfStrokeId(selectedId));
  }

  public int SelectedShadowRowIndex
  {
    get => _selectedShadowRowIndex;
    set => SelectShadowRow(value);
  }

  internal LayerShadowModel? GetShadowAt(int index)
  {
    if (SelectedLayer is not { } layer)
      return null;

    IReadOnlyList<LayerShadowModel> shadows = PresentationModelUtilities.GetObjectShadows(layer);
    if (index < 0 || index >= shadows.Count)
      return null;

    return shadows[index];
  }

  public void AddShadow()
  {
    CommitLayerMutation(layer =>
    {
      List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);
      shadows.Insert(0, CreateDefaultShadow());
      layer.Shadow = shadows[0];
    });
    NotifyInspectorPaintState();
    SelectShadowRow(0);
  }

  public void RemoveShadowAt(int index)
  {
    string? layerId = SelectedLayer?.Id;
    CommitLayerMutation(layer =>
    {
      List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);
      if (index < 0 || index >= shadows.Count)
        return;
      shadows.RemoveAt(index);
      layer.Shadow = shadows.Count > 0 ? shadows[0] : null;
    });
    if (!string.IsNullOrWhiteSpace(layerId))
      SelectLayerById(layerId);
    NotifyInspectorPaintState();
    SelectShadowRow(ShadowRows.Count == 0 ? -1 : Math.Min(index, ShadowRows.Count - 1));
  }

  public void SelectShadowRow(int index)
  {
    if (_suppressInspectorPaintRowBinding)
    {
      _selectedShadowRowIndex = index;
      return;
    }

    int shadow = index >= 0 && index < ShadowRows.Count ? index : -1;
    bool shadowChanged = _selectedShadowRowIndex != shadow;
    bool fillChanged = _selectedFillRowIndex != -1;
    bool strokeChanged = _selectedStrokeRowIndex != -1;
    bool effectChanged = _selectedEffectRowIndex != -1;
    _selectedShadowRowIndex = shadow;
    if (fillChanged)
      _selectedFillRowIndex = -1;
    if (strokeChanged)
      _selectedStrokeRowIndex = -1;
    if (effectChanged)
      _selectedEffectRowIndex = -1;

    if (shadowChanged)
    {
      OnPropertyChanged(nameof(SelectedShadowRowIndex));
      foreach (EditorInspectorShadowRowViewModel row in ShadowRows)
        row.NotifySelection();
    }

    if (fillChanged)
    {
      OnPropertyChanged(nameof(SelectedFillRowIndex));
      foreach (EditorInspectorFillRowViewModel row in FillRows)
        row.NotifySelection();
    }

    if (strokeChanged)
    {
      OnPropertyChanged(nameof(SelectedStrokeRowIndex));
      foreach (EditorInspectorStrokeRowViewModel row in StrokeRows)
        row.NotifySelection();
    }

    if (effectChanged)
    {
      OnPropertyChanged(nameof(SelectedEffectRowIndex));
      foreach (EditorInspectorEffectRowViewModel row in EffectRows)
        row.NotifySelection();
    }
  }

  public void ReorderShadows(IReadOnlyList<int> fromIndices)
  {
    string? selectedId = GetShadowAt(_selectedShadowRowIndex)?.Id;
    bool applied = false;
    CommitLayerMutation(layer =>
    {
      List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);
      applied = PaintStackReorder.TryApply(shadows, fromIndices);
      if (applied)
        layer.Shadow = shadows[0];
    });
    if (!applied)
    {
      RefreshInspectorPaintRows();
      return;
    }

    RelabelShadowRows();
    SelectShadowRow(IndexOfShadowId(selectedId));
  }

  public void AddPrimaryFill() => AddFill();

  public void RemovePrimaryFill() => RemoveFillAt(0);

  public void AddPrimaryStroke() => AddStroke();

  public void RemovePrimaryStroke() => RemoveStrokeAt(0);

  internal string ResolveFillColor(int index)
  {
    var fill = GetFillAt(index);
    return ResolvePaintColor(fill?.Kind, fill?.Gradient, GetFillGradientStopIndex(index))
           ?? fill?.Color
           ?? (index == 0 ? (SelectedLayer as ShapeLayer)?.Style?.Fill : null)
           ?? "#3B82F6";
  }

  internal string ResolveStrokeColor(int index)
  {
    var stroke = GetStrokeAt(index);
    return ResolvePaintColor(stroke?.Kind, stroke?.Gradient, GetStrokeGradientStopIndex(index))
           ?? stroke?.Color
           ?? (index == 0 ? (SelectedLayer as ShapeLayer)?.Style?.Stroke : null)
           ?? "#1D4ED8";
  }

  internal string ResolveStrokeKind(int index) =>
    NormalizeStrokePaintKind(GetStrokeAt(index)?.Kind);

  internal void SetFillColorAt(int index, string value)
  {
    if (_suppressInspectorPaintRowBinding || GetFillAt(index) == null)
      return;

    if (string.Equals(ResolveFillColor(index), value, StringComparison.OrdinalIgnoreCase))
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetFillForMutation(layer, index, out var fill))
        return;

      fill.Color = value;
      if (IsGradientKind(fill.Kind))
      {
        EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
        int stopIndex = ClampStopIndex(GetFillGradientStopIndex(index), fill.Gradient);
        fill.Gradient.Stops[stopIndex].Color = value;
      }

      if (index == 0)
        SyncShapeLegacyFill(layer, fill);
    }, index, PaintRowTarget.Fill);
  }

  internal void SetFillOpacityAt(int index, double value)
  {
    value = EditorNumericPrecision.RoundOpacityUnit(value);
    if (GetFillAt(index) is { } currentFill && Math.Abs(currentFill.Opacity - value) < 1e-6)
      return;

    if (_interactiveGeometryPreview && _interactivePreviewFillIndex == index)
    {
      PreviewFillOpacityAt(index, value);
      return;
    }

    if (_suppressInspectorPaintRowBinding || GetFillAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetFillForMutation(layer, index, out var fill))
        return;

      fill.Opacity = value;
      if (index == 0 && layer is ShapeLayer shapeLayer)
        shapeLayer.Style.FillOpacity = fill.Opacity;
    }, index, PaintRowTarget.Fill);
  }

  internal void SetFillEnabledAt(int index, bool value)
  {
    if (_suppressInspectorPaintRowBinding || GetFillAt(index) is not { } current)
      return;

    if ((current.Enabled is not false) == value)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (TryGetFillForMutation(layer, index, out var fill))
        fill.Enabled = value;
    }, index, PaintRowTarget.Fill, notifyDuringPreview: true);
  }

  internal void SetFillKindAt(int index, string value)
  {
    if (_suppressInspectorPaintRowBinding || GetFillAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetFillForMutation(layer, index, out var fill))
        return;

      fill.Kind = NormalizeFillKind(value);
      if (IsGradientKind(fill.Kind))
        EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
      if (string.Equals(fill.Kind, "image", StringComparison.OrdinalIgnoreCase))
        fill.Fit ??= "cover";
      if (index == 0)
        SyncShapeLegacyFill(layer, fill);
    }, index, PaintRowTarget.Fill, notifyDuringPreview: true);
  }

  internal int GetFillGradientStopIndex(int index)
  {
    int stored = index == 0
      ? _selectedFillGradientStopIndex
      : _fillGradientStopIndex.GetValueOrDefault(index);
    return ClampStopIndex(stored, GetFillAt(index)?.Gradient);
  }

  internal void SetFillGradientStopIndex(int index, int value)
  {
    int next = ClampStopIndex(value, GetFillAt(index)?.Gradient);
    if (index == 0)
    {
      SelectedFillGradientStopIndex = next;
      return;
    }

    _fillGradientStopIndex[index] = next;
    NotifyFillRow(index);
    OnPropertyChanged(nameof(SelectedObjectFillColor));
  }

  internal void SetFillGradientAngleAt(int index, double value)
  {
    if (_suppressInspectorPaintRowBinding || GetFillAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetFillForMutation(layer, index, out var fill))
        return;

      EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
      fill.Gradient.Angle = Math.Clamp(EditorNumericPrecision.RoundInspectorDecimal(value), 0, 360);
    }, index, PaintRowTarget.Fill);
  }

  internal async Task PickFillImageAtAsync(int index)
  {
    string? mediaPath = await PickMediaFileAsync(includeVideo: false, includeImage: true).ConfigureAwait(true);
    if (string.IsNullOrWhiteSpace(mediaPath))
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetFillForMutation(layer, index, out var fill))
        return;

      fill.Kind = "image";
      fill.MediaId = mediaPath;
      fill.Fit ??= "cover";
      fill.Enabled = true;
    }, index, PaintRowTarget.Fill);
    RefreshInspectorPaintRows();
  }

  internal void AddFillGradientStopAt(int index, double? position = null)
  {
    if (GetFillAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetFillForMutation(layer, index, out var fill))
        return;

      if (!IsGradientKind(fill.Kind))
        fill.Kind = "linearGradient";
      EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
      int inserted = GradientStopOps.InsertAt(
        fill.Gradient.Stops,
        position ?? GradientStopOps.LargestGapMidpoint(fill.Gradient.Stops),
        fill.Color);
      SetStoredFillStopIndex(index, inserted);
    }, index, PaintRowTarget.Fill, notifyDuringPreview: true);
  }

  internal void ReverseFillGradientAt(int index) =>
    MutateFillGradient(index, gradient => GradientStopOps.ReversePositions(gradient.Stops));

  internal void RotateFillGradientAt(int index) =>
    MutateFillGradient(index, gradient => gradient.Angle = GradientStopOps.RotateAngle(gradient.Angle));

  internal void RemoveFillGradientStopAt(int index, int stopIndex)
  {
    MutateFillGradient(index, gradient =>
    {
      if (!GradientStopOps.TryRemoveAt(gradient.Stops, stopIndex))
        return;

      SetStoredFillStopIndex(index, ClampStopIndex(stopIndex, gradient));
    });
  }

  internal void SetFillGradientStopPositionAt(int index, int stopIndex, double position)
  {
    position = Math.Clamp(EditorNumericPrecision.RoundInspectorDecimal(position), 0d, 100d);
    if (_interactiveGeometryPreview)
    {
      PreviewFillGradientStopPositionAt(index, stopIndex, position);
      return;
    }

    MutateFillGradient(index, gradient =>
    {
      int i = ClampStopIndex(stopIndex, gradient);
      gradient.Stops[i].Position = position;
    });
  }

  internal void SetFillGradientStopOpacityAt(int index, int stopIndex, double opacity)
  {
    opacity = GradientStopOps.ClampOpacity(EditorNumericPrecision.RoundOpacityUnit(opacity));
    if (_interactiveGeometryPreview)
    {
      PreviewFillGradientStopOpacityAt(index, stopIndex, opacity);
      return;
    }

    MutateFillGradient(index, gradient =>
    {
      int i = ClampStopIndex(stopIndex, gradient);
      gradient.Stops[i].Opacity = opacity;
    });
  }

  internal void SetFillGradientStopColorAt(int index, int stopIndex, string hex)
  {
    if (_interactiveGeometryPreview)
    {
      PreviewFillGradientStopColorAt(index, stopIndex, hex);
      return;
    }

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetFillForMutation(layer, index, out var fill))
        return;

      if (!IsGradientKind(fill.Kind))
        fill.Kind = "linearGradient";
      EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
      int i = ClampStopIndex(stopIndex, fill.Gradient);
      fill.Gradient.Stops[i].Color = hex;
      if (i == GetFillGradientStopIndex(index))
        fill.Color = hex;
    }, index, PaintRowTarget.Fill, notifyDuringPreview: true);
  }

  internal void SetStrokeColorAt(int index, string value)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    if (string.Equals(ResolveStrokeColor(index), value, StringComparison.OrdinalIgnoreCase))
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      stroke.Color = value;
      if (IsGradientKind(stroke.Kind))
      {
        EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
        int stopIndex = ClampStopIndex(GetStrokeGradientStopIndex(index), stroke.Gradient);
        stroke.Gradient.Stops[stopIndex].Color = value;
      }

      if (index == 0)
        SyncShapeLegacyStroke(layer, stroke);
    }, index, PaintRowTarget.Stroke);
  }

  internal void PreviewFillPaintAt(int index, string hex, double opacity)
  {
    if (!_interactiveGeometryPreview)
    {
      SetFillColorAt(index, hex);
      if (IsGradientKind(GetFillAt(index)?.Kind))
        SetFillGradientStopOpacityAt(index, GetFillGradientStopIndex(index), opacity);
      else
        SetFillOpacityAt(index, opacity);
      return;
    }

    opacity = EditorNumericPrecision.RoundOpacityUnit(opacity);
    if (GetFillAt(index) is not { } fill)
      return;

    if (IsGradientKind(fill.Kind))
    {
      EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
      int stopIndex = ClampStopIndex(GetFillGradientStopIndex(index), fill.Gradient);
      GradientStop stop = fill.Gradient.Stops[stopIndex];
      bool colorChanged = !string.Equals(stop.Color, hex, StringComparison.OrdinalIgnoreCase);
      bool opacityChanged = Math.Abs(GradientStopOps.ClampOpacity(stop.Opacity) - opacity) >= 1e-6;
      if (!colorChanged && !opacityChanged)
        return;

      if (colorChanged)
      {
        fill.Color = hex;
        stop.Color = hex;
        if (index == 0 && SelectedLayer is { } layer)
          SyncShapeLegacyFill(layer, fill);
      }

      if (opacityChanged)
        stop.Opacity = opacity;

      MarkInteractivePreviewMutated();
      NotifyInteractivePreviewChanged();
      return;
    }

    bool solidColorChanged = !string.Equals(ResolveFillColor(index), hex, StringComparison.OrdinalIgnoreCase);
    bool solidOpacityChanged = Math.Abs(fill.Opacity - opacity) >= 1e-6;
    if (!solidColorChanged && !solidOpacityChanged)
      return;

    if (solidColorChanged)
    {
      fill.Color = hex;
      if (index == 0 && SelectedLayer is { } layer)
        SyncShapeLegacyFill(layer, fill);
    }

    if (solidOpacityChanged)
    {
      fill.Opacity = opacity;
      if (index == 0 && SelectedLayer is ShapeLayer shapeLayer)
        shapeLayer.Style.FillOpacity = opacity;
    }

    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  internal void PreviewStrokePaintAt(int index, string hex, double opacity)
  {
    if (!_interactiveGeometryPreview)
    {
      SetStrokeColorAt(index, hex);
      if (IsGradientKind(GetStrokeAt(index)?.Kind))
        SetStrokeGradientStopOpacityAt(index, GetStrokeGradientStopIndex(index), opacity);
      else
        SetStrokeOpacityAt(index, opacity);
      return;
    }

    opacity = EditorNumericPrecision.RoundOpacityUnit(opacity);
    if (GetStrokeAt(index) is not { } stroke)
      return;

    if (IsGradientKind(stroke.Kind))
    {
      EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
      int stopIndex = ClampStopIndex(GetStrokeGradientStopIndex(index), stroke.Gradient);
      GradientStop stop = stroke.Gradient.Stops[stopIndex];
      bool colorChanged = !string.Equals(stop.Color, hex, StringComparison.OrdinalIgnoreCase);
      bool opacityChanged = Math.Abs(GradientStopOps.ClampOpacity(stop.Opacity) - opacity) >= 1e-6;
      if (!colorChanged && !opacityChanged)
        return;

      if (colorChanged)
      {
        stroke.Color = hex;
        stop.Color = hex;
        if (index == 0 && SelectedLayer is { } layer)
          SyncShapeLegacyStroke(layer, stroke);
      }

      if (opacityChanged)
        stop.Opacity = opacity;

      MarkInteractivePreviewMutated();
      NotifyInteractivePreviewChanged();
      return;
    }

    bool solidColorChanged = !string.Equals(ResolveStrokeColor(index), hex, StringComparison.OrdinalIgnoreCase);
    bool solidOpacityChanged = Math.Abs(stroke.Opacity - opacity) >= 1e-6;
    if (!solidColorChanged && !solidOpacityChanged)
      return;

    if (solidColorChanged)
    {
      stroke.Color = hex;
      if (index == 0 && SelectedLayer is { } layer)
        SyncShapeLegacyStroke(layer, stroke);
    }

    if (solidOpacityChanged)
    {
      stroke.Opacity = opacity;
      if (index == 0 && SelectedLayer is ShapeLayer shapeLayer)
        shapeLayer.Style.StrokeOpacity = opacity;
    }

    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  internal void PreviewInspectorColorField(string fieldAutomationId, string hex, double opacity, bool applyOpacity)
  {
    if (fieldAutomationId.StartsWith("InspectorShadow", StringComparison.Ordinal)
        && (fieldAutomationId.Length == "InspectorShadow".Length
            || int.TryParse(fieldAutomationId["InspectorShadow".Length..], out _)))
    {
      int shadowIndex = fieldAutomationId.Length == "InspectorShadow".Length
        ? 0
        : int.Parse(fieldAutomationId["InspectorShadow".Length..], System.Globalization.CultureInfo.InvariantCulture);
      PreviewShadowPaintAt(shadowIndex, hex, applyOpacity ? opacity : null);
      return;
    }

    switch (fieldAutomationId)
    {
      case "InspectorText":
        SelectedTextColor = hex;
        break;
      case "InspectorTextOutline":
        SelectedTextOutlineColor = hex;
        break;
      case "InspectorTextShadow":
        SelectedTextShadowColor = hex;
        break;
      case "InspectorSlideBackground":
        SelectedSlideBackgroundColor = hex;
        if (applyOpacity)
          SelectedSlideBackgroundOpacity = opacity;
        break;
    }
  }

  internal void PreviewShadowPaintAt(int index, string hex, double? opacity)
  {
    if (!_interactiveGeometryPreview)
    {
      SetShadowColorAt(index, hex);
      if (opacity is { } liveOpacity)
        SetShadowOpacityAt(index, liveOpacity);
      return;
    }

    if (GetShadowAt(index) is not { } shadow)
      return;

    bool colorChanged = !string.Equals(shadow.Color, hex, StringComparison.OrdinalIgnoreCase);
    bool opacityChanged = opacity is { } nextOpacity
      && Math.Abs(shadow.Opacity - EditorNumericPrecision.RoundOpacityUnit(nextOpacity)) >= 1e-6;
    if (!colorChanged && !opacityChanged)
      return;

    if (colorChanged)
      shadow.Color = hex;
    if (opacity is { } previewOpacity)
      shadow.Opacity = EditorNumericPrecision.RoundOpacityUnit(previewOpacity);

    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  internal void SetStrokeOpacityAt(int index, double value)
  {
    value = EditorNumericPrecision.RoundOpacityUnit(value);
    if (GetStrokeAt(index) is { } currentStroke && Math.Abs(currentStroke.Opacity - value) < 1e-6)
      return;

    if (_interactiveGeometryPreview && _interactivePreviewStrokeIndex == index)
    {
      PreviewStrokeOpacityAt(index, value);
      return;
    }

    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      stroke.Opacity = value;
      if (index == 0 && layer is ShapeLayer shapeLayer)
        shapeLayer.Style.StrokeOpacity = stroke.Opacity;
    }, index, PaintRowTarget.Stroke);
  }

  internal void SetStrokeEnabledAt(int index, bool value)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) is not { } current)
      return;

    if ((current.Enabled is not false) == value)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (TryGetStrokeForMutation(layer, index, out var stroke))
        stroke.Enabled = value;
    }, index, PaintRowTarget.Stroke, notifyDuringPreview: true);
  }

  internal void SetStrokeKindAt(int index, string value)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      stroke.Kind = NormalizeStrokePaintKind(value);
      if (IsGradientKind(stroke.Kind))
        EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
    }, index, PaintRowTarget.Stroke);
  }

  internal int GetStrokeGradientStopIndex(int index)
  {
    int stored = index == 0
      ? _selectedStrokeGradientStopIndex
      : _strokeGradientStopIndex.GetValueOrDefault(index);
    return ClampStopIndex(stored, GetStrokeAt(index)?.Gradient);
  }

  internal void SetStrokeGradientStopIndex(int index, int value)
  {
    int next = ClampStopIndex(value, GetStrokeAt(index)?.Gradient);
    if (index == 0)
    {
      SelectedStrokeGradientStopIndex = next;
      return;
    }

    _strokeGradientStopIndex[index] = next;
    NotifyStrokeRow(index);
    OnPropertyChanged(nameof(SelectedObjectStrokeColor));
  }

  internal void SetStrokeGradientAngleAt(int index, double value)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
      stroke.Gradient.Angle = Math.Clamp(EditorNumericPrecision.RoundInspectorDecimal(value), 0, 360);
    }, index, PaintRowTarget.Stroke);
  }

  internal void AddStrokeGradientStopAt(int index, double? position = null)
  {
    if (GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      if (!IsGradientKind(stroke.Kind))
        stroke.Kind = "linearGradient";
      EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
      int inserted = GradientStopOps.InsertAt(
        stroke.Gradient.Stops,
        position ?? GradientStopOps.LargestGapMidpoint(stroke.Gradient.Stops),
        stroke.Color);
      SetStoredStrokeStopIndex(index, inserted);
    }, index, PaintRowTarget.Stroke);
  }

  internal void ReverseStrokeGradientAt(int index) =>
    MutateStrokeGradient(index, gradient => GradientStopOps.ReversePositions(gradient.Stops));

  internal void RotateStrokeGradientAt(int index) =>
    MutateStrokeGradient(index, gradient => gradient.Angle = GradientStopOps.RotateAngle(gradient.Angle));

  internal void RemoveStrokeGradientStopAt(int index, int stopIndex)
  {
    MutateStrokeGradient(index, gradient =>
    {
      if (!GradientStopOps.TryRemoveAt(gradient.Stops, stopIndex))
        return;

      SetStoredStrokeStopIndex(index, ClampStopIndex(stopIndex, gradient));
    });
  }

  internal void SetStrokeGradientStopPositionAt(int index, int stopIndex, double position)
  {
    position = Math.Clamp(EditorNumericPrecision.RoundInspectorDecimal(position), 0d, 100d);
    if (_interactiveGeometryPreview)
    {
      PreviewStrokeGradientStopPositionAt(index, stopIndex, position);
      return;
    }

    MutateStrokeGradient(index, gradient =>
    {
      int i = ClampStopIndex(stopIndex, gradient);
      gradient.Stops[i].Position = position;
    });
  }

  internal void SetStrokeGradientStopOpacityAt(int index, int stopIndex, double opacity)
  {
    opacity = GradientStopOps.ClampOpacity(EditorNumericPrecision.RoundOpacityUnit(opacity));
    if (_interactiveGeometryPreview)
    {
      PreviewStrokeGradientStopOpacityAt(index, stopIndex, opacity);
      return;
    }

    MutateStrokeGradient(index, gradient =>
    {
      int i = ClampStopIndex(stopIndex, gradient);
      gradient.Stops[i].Opacity = opacity;
    });
  }

  internal void SetStrokeGradientStopColorAt(int index, int stopIndex, string hex)
  {
    if (_interactiveGeometryPreview)
    {
      PreviewStrokeGradientStopColorAt(index, stopIndex, hex);
      return;
    }

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      if (!IsGradientKind(stroke.Kind))
        stroke.Kind = "linearGradient";
      EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
      int i = ClampStopIndex(stopIndex, stroke.Gradient);
      stroke.Gradient.Stops[i].Color = hex;
      if (i == GetStrokeGradientStopIndex(index))
        stroke.Color = hex;
    }, index, PaintRowTarget.Stroke);
  }

  internal void SetStrokeWidthAt(int index, double value)
  {
    value = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
    if (_interactiveGeometryPreview && _interactivePreviewStrokeIndex == index)
    {
      PreviewStrokeWidthAt(index, value);
      return;
    }

    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      stroke.Width = value;
      if (index == 0 && layer is ShapeLayer shapeLayer)
        shapeLayer.Style.StrokeWidth = stroke.Width;
    }, index, PaintRowTarget.Stroke);
  }

  internal void SetStrokePositionAt(int index, string value)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      stroke.Position = string.IsNullOrWhiteSpace(value) ? "center" : value;
    }, index, PaintRowTarget.Stroke);
  }

  internal void SetStrokeStyleAt(int index, string value)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      stroke.Style = StrokePaintOptions.NormalizeStyle(value);
    }, index, PaintRowTarget.Stroke);
  }

  internal void SetStrokeJoinAt(int index, string value)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      stroke.Join = StrokePaintOptions.NormalizeJoin(value);
    }, index, PaintRowTarget.Stroke);
  }

  internal void SetStrokeMiterAngleAt(int index, double value)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      stroke.MiterAngle = StrokePaintOptions.NormalizeMiterAngle(value);
    }, index, PaintRowTarget.Stroke);
  }

  internal void SetStrokeWidthProfileAt(int index, string value)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      stroke.WidthProfile = StrokePaintOptions.NormalizeWidthProfile(value);
    }, index, PaintRowTarget.Stroke);
  }

  internal void SetStrokeWidthProfileReversedAt(int index, bool value)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      stroke.WidthProfileReversed = value;
    }, index, PaintRowTarget.Stroke);
  }

  private void MutateFillGradient(int index, Action<FillGradientModel> mutate)
  {
    if (_suppressInspectorPaintRowBinding || GetFillAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetFillForMutation(layer, index, out var fill))
        return;

      if (!IsGradientKind(fill.Kind))
        fill.Kind = "linearGradient";
      EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
      mutate(fill.Gradient);
    }, index, PaintRowTarget.Fill, notifyDuringPreview: true);
  }

  private void MutateStrokeGradient(int index, Action<FillGradientModel> mutate)
  {
    if (_suppressInspectorPaintRowBinding || GetStrokeAt(index) == null)
      return;

    CommitPaintRowMutation(layer =>
    {
      if (!TryGetStrokeForMutation(layer, index, out var stroke))
        return;

      if (!IsGradientKind(stroke.Kind))
        stroke.Kind = "linearGradient";
      EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
      mutate(stroke.Gradient);
    }, index, PaintRowTarget.Stroke);
  }

  private void SetStoredFillStopIndex(int index, int stopIndex)
  {
    if (index == 0)
      _selectedFillGradientStopIndex = stopIndex;
    else
      _fillGradientStopIndex[index] = stopIndex;
  }

  private void SetStoredStrokeStopIndex(int index, int stopIndex)
  {
    if (index == 0)
      _selectedStrokeGradientStopIndex = stopIndex;
    else
      _strokeGradientStopIndex[index] = stopIndex;
  }

  private void PreviewFillGradientStopPositionAt(int index, int stopIndex, double position)
  {
    if (GetFillAt(index) is not { } fill)
      return;

    EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
    fill.Gradient.Stops[ClampStopIndex(stopIndex, fill.Gradient)].Position = position;
    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private void PreviewFillGradientStopOpacityAt(int index, int stopIndex, double opacity)
  {
    if (GetFillAt(index) is not { } fill)
      return;

    EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
    fill.Gradient.Stops[ClampStopIndex(stopIndex, fill.Gradient)].Opacity = opacity;
    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private void PreviewFillGradientStopColorAt(int index, int stopIndex, string hex)
  {
    if (GetFillAt(index) is not { } fill)
      return;

    EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
    int i = ClampStopIndex(stopIndex, fill.Gradient);
    fill.Gradient.Stops[i].Color = hex;
    if (i == GetFillGradientStopIndex(index))
    {
      fill.Color = hex;
      if (index == 0 && SelectedLayer is { } layer)
        SyncShapeLegacyFill(layer, fill);
    }

    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private void PreviewStrokeGradientStopPositionAt(int index, int stopIndex, double position)
  {
    if (GetStrokeAt(index) is not { } stroke)
      return;

    EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
    stroke.Gradient.Stops[ClampStopIndex(stopIndex, stroke.Gradient)].Position = position;
    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private void PreviewStrokeGradientStopOpacityAt(int index, int stopIndex, double opacity)
  {
    if (GetStrokeAt(index) is not { } stroke)
      return;

    EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
    stroke.Gradient.Stops[ClampStopIndex(stopIndex, stroke.Gradient)].Opacity = opacity;
    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private void PreviewStrokeGradientStopColorAt(int index, int stopIndex, string hex)
  {
    if (GetStrokeAt(index) is not { } stroke)
      return;

    EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
    int i = ClampStopIndex(stopIndex, stroke.Gradient);
    stroke.Gradient.Stops[i].Color = hex;
    if (i == GetStrokeGradientStopIndex(index))
    {
      stroke.Color = hex;
      if (index == 0 && SelectedLayer is { } layer)
        SyncShapeLegacyStroke(layer, stroke);
    }

    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private void PreviewFillOpacityAt(int index, double value)
  {
    if (GetFillAt(index) is not { } fill)
      return;

    fill.Opacity = value;
    if (index == 0 && SelectedLayer is ShapeLayer shapeLayer)
      shapeLayer.Style.FillOpacity = value;

    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged(EditorLivePropertyKind.Paint);
  }

  private void PreviewStrokeOpacityAt(int index, double value)
  {
    if (GetStrokeAt(index) is not { } stroke)
      return;

    stroke.Opacity = value;
    if (index == 0 && SelectedLayer is ShapeLayer shapeLayer)
      shapeLayer.Style.StrokeOpacity = value;

    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged(EditorLivePropertyKind.Paint);
  }

  private void PreviewStrokeWidthAt(int index, double value)
  {
    if (GetStrokeAt(index) is not { } stroke)
      return;

    stroke.Width = value;
    if (index == 0 && SelectedLayer is ShapeLayer shapeLayer)
      shapeLayer.Style.StrokeWidth = value;

    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged(EditorLivePropertyKind.Paint);
  }

  private enum PaintRowTarget
  {
    Fill,
    Stroke,
  }

  private void CommitPaintRowMutation(
    Action<SlideLayer> mutation,
    int index,
    PaintRowTarget target,
    bool notifyDuringPreview = false)
  {
    CommitLayerMutation(mutation);
    if (target == PaintRowTarget.Fill)
    {
      if (!_interactiveGeometryPreview || notifyDuringPreview)
        NotifyFillRow(index);
      return;
    }

    if (!_interactiveGeometryPreview || notifyDuringPreview)
      NotifyStrokeRow(index);
  }

  private void NotifyFillRow(int index)
  {
    if (index >= 0 && index < FillRows.Count)
      FillRows[index].NotifyAll();
  }

  private void NotifyStrokeRow(int index)
  {
    if (index >= 0 && index < StrokeRows.Count)
      StrokeRows[index].NotifyAll();
  }

  internal void RefreshInspectorPaintRows()
  {
    string? fillId = GetFillAt(_selectedFillRowIndex)?.Id;
    string? strokeId = GetStrokeAt(_selectedStrokeRowIndex)?.Id;
    string? shadowId = GetShadowAt(_selectedShadowRowIndex)?.Id;
    string? effectId = GetEffectAt(_selectedEffectRowIndex)?.Id;
    _suppressInspectorPaintRowBinding = true;
    try
    {
      IReadOnlyList<string> fillIds = SelectedLayer?.Fills is { Count: > 0 } fills
        ? fills.Select(static fill => fill.Id).ToArray()
        : [];
      IReadOnlyList<string> strokeIds = SelectedLayer?.Strokes is { Count: > 0 } strokes
        ? strokes.Select(static stroke => stroke.Id).ToArray()
        : [];
      IReadOnlyList<string> shadowIds = SelectedLayer is { } shadowLayer
        ? PresentationModelUtilities.GetObjectShadows(shadowLayer).Select(static shadow => shadow.Id).ToArray()
        : [];
      IReadOnlyList<string> effectIds = SelectedLayer?.Effects is { Count: > 0 } effectLayers
        ? effectLayers.Select(static effect => effect.Id).ToArray()
        : [];

      ReconcilePaintRows(FillRows, fillIds, index => new EditorInspectorFillRowViewModel(this, index), static row => row.BoundId, static (row, index) => row.BindIndex(index));
      ReconcilePaintRows(StrokeRows, strokeIds, index => new EditorInspectorStrokeRowViewModel(this, index), static row => row.BoundId, static (row, index) => row.BindIndex(index));
      ReconcilePaintRows(ShadowRows, shadowIds, index => new EditorInspectorShadowRowViewModel(this, index), static row => row.BoundId, static (row, index) => row.BindIndex(index));
      ReconcilePaintRows(EffectRows, effectIds, index => new EditorInspectorEffectRowViewModel(this, index), static row => row.BoundId, static (row, index) => row.BindIndex(index));

      _selectedFillRowIndex = IndexOfFillId(fillId);
      _selectedStrokeRowIndex = IndexOfStrokeId(strokeId);
      _selectedShadowRowIndex = IndexOfShadowId(shadowId);
      _selectedEffectRowIndex = IndexOfEffectId(effectId);
    }
    finally
    {
      _suppressInspectorPaintRowBinding = false;
    }

    OnPropertyChanged(nameof(HasPrimaryFill));
    OnPropertyChanged(nameof(HasPrimaryStroke));
    OnPropertyChanged(nameof(CanReorderFills));
    OnPropertyChanged(nameof(CanReorderStrokes));
    OnPropertyChanged(nameof(CanReorderShadows));
    OnPropertyChanged(nameof(CanReorderEffects));
    OnPropertyChanged(nameof(SelectedFillRowIndex));
    OnPropertyChanged(nameof(SelectedStrokeRowIndex));
    OnPropertyChanged(nameof(SelectedShadowRowIndex));
    OnPropertyChanged(nameof(SelectedEffectRowIndex));
    foreach (EditorInspectorFillRowViewModel row in FillRows)
      row.NotifySelection();
    foreach (EditorInspectorStrokeRowViewModel row in StrokeRows)
      row.NotifySelection();
    foreach (EditorInspectorShadowRowViewModel row in ShadowRows)
      row.NotifySelection();
    foreach (EditorInspectorEffectRowViewModel row in EffectRows)
      row.NotifySelection();
  }

  private static void ReconcilePaintRows<TRow>(
    ObservableCollection<TRow> rows,
    IReadOnlyList<string> documentIds,
    Func<int, TRow> create,
    Func<TRow, string> getBoundId,
    Action<TRow, int> bindIndex)
    where TRow : class
  {
    if (documentIds.Count == 0)
    {
      if (rows.Count > 0)
        rows.Clear();
      return;
    }

    if (CanReusePaintRows(rows, documentIds, getBoundId))
    {
      AlignPaintRows(rows, documentIds, getBoundId);
      for (int i = 0; i < rows.Count; i++)
        bindIndex(rows[i], i);
      return;
    }

    rows.Clear();
    for (int i = 0; i < documentIds.Count; i++)
      rows.Add(create(i));
  }

  private static bool CanReusePaintRows<TRow>(
    ObservableCollection<TRow> rows,
    IReadOnlyList<string> documentIds,
    Func<TRow, string> getBoundId)
  {
    if (rows.Count != documentIds.Count)
      return false;

    var seen = new HashSet<string>(StringComparer.Ordinal);
    foreach (string id in documentIds)
    {
      if (string.IsNullOrEmpty(id) || !seen.Add(id))
        return false;
    }

    foreach (TRow row in rows)
    {
      string id = getBoundId(row);
      if (string.IsNullOrEmpty(id) || !seen.Remove(id))
        return false;
    }

    return seen.Count == 0;
  }

  private static void AlignPaintRows<TRow>(
    ObservableCollection<TRow> rows,
    IReadOnlyList<string> documentIds,
    Func<TRow, string> getBoundId)
  {
    for (int i = 0; i < documentIds.Count; i++)
    {
      string id = documentIds[i];
      if (string.Equals(getBoundId(rows[i]), id, StringComparison.Ordinal))
        continue;

      int from = -1;
      for (int j = i + 1; j < rows.Count; j++)
      {
        if (string.Equals(getBoundId(rows[j]), id, StringComparison.Ordinal))
        {
          from = j;
          break;
        }
      }

      if (from < 0)
        return;

      rows.Move(from, i);
    }
  }

  private int IndexOfFillId(string? id)
  {
    if (string.IsNullOrEmpty(id) || SelectedLayer?.Fills is not { } fills)
      return -1;

    for (int i = 0; i < fills.Count; i++)
    {
      if (string.Equals(fills[i].Id, id, StringComparison.Ordinal))
        return i;
    }

    return -1;
  }

  private int IndexOfStrokeId(string? id)
  {
    if (string.IsNullOrEmpty(id) || SelectedLayer?.Strokes is not { } strokes)
      return -1;

    for (int i = 0; i < strokes.Count; i++)
    {
      if (string.Equals(strokes[i].Id, id, StringComparison.Ordinal))
        return i;
    }

    return -1;
  }

  private int IndexOfShadowId(string? id)
  {
    if (string.IsNullOrEmpty(id) || SelectedLayer is not { } layer)
      return -1;

    IReadOnlyList<LayerShadowModel> shadows = PresentationModelUtilities.GetObjectShadows(layer);
    for (int i = 0; i < shadows.Count; i++)
    {
      if (string.Equals(shadows[i].Id, id, StringComparison.Ordinal))
        return i;
    }

    return -1;
  }

  private void RelabelFillRows()
  {
    for (int i = 0; i < FillRows.Count; i++)
      FillRows[i].BindIndex(i);

    OnPropertyChanged(nameof(CanReorderFills));
  }

  private void RelabelStrokeRows()
  {
    for (int i = 0; i < StrokeRows.Count; i++)
      StrokeRows[i].BindIndex(i);

    OnPropertyChanged(nameof(CanReorderStrokes));
  }

  private void RelabelShadowRows()
  {
    for (int i = 0; i < ShadowRows.Count; i++)
      ShadowRows[i].BindIndex(i);

    OnPropertyChanged(nameof(CanReorderShadows));
  }

  internal void SetShadowColorAt(int index, string hex)
  {
    CommitLayerMutation(layer =>
    {
      List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);
      if (index < 0 || index >= shadows.Count)
        return;
      shadows[index].Color = hex;
      if (index == 0)
        layer.Shadow = shadows[0];
    });
    NotifyShadowRowIfIdle(index);
  }

  internal void SetShadowOpacityAt(int index, double value)
  {
    CommitLayerMutation(layer =>
    {
      List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);
      if (index < 0 || index >= shadows.Count)
        return;
      shadows[index].Opacity = EditorNumericPrecision.RoundOpacityUnit(value);
    });
    NotifyShadowRowIfIdle(index);
  }

  internal void SetShadowEnabledAt(int index, bool enabled)
  {
    if (GetShadowAt(index) is { } current && current.Enabled == enabled)
      return;

    CommitLayerMutation(layer =>
    {
      List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);
      if (index < 0 || index >= shadows.Count)
        return;
      shadows[index].Enabled = enabled;
    });
    NotifyShadowRow(index);
  }

  internal void SetShadowAngleAt(int index, double value)
  {
    CommitLayerMutation(layer =>
    {
      List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);
      if (index < 0 || index >= shadows.Count)
        return;
      shadows[index].Angle = EditorNumericPrecision.RoundInspectorDecimal(value);
    });
    NotifyShadowRowIfIdle(index);
  }

  internal void SetShadowOffsetAt(int index, double value)
  {
    CommitLayerMutation(layer =>
    {
      List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);
      if (index < 0 || index >= shadows.Count)
        return;
      shadows[index].Offset = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
    });
    NotifyShadowRowIfIdle(index);
  }

  internal void SetShadowRadiusAt(int index, double value)
  {
    CommitLayerMutation(layer =>
    {
      List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);
      if (index < 0 || index >= shadows.Count)
        return;
      shadows[index].Radius = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
    });
    NotifyShadowRowIfIdle(index);
  }

  private void NotifyShadowRowIfIdle(int index)
  {
    if (_interactiveGeometryPreview)
      return;

    NotifyShadowRow(index);
  }

  private void NotifyShadowRow(int index)
  {
    if (index >= 0 && index < ShadowRows.Count)
      ShadowRows[index].NotifyAll();
  }

  private static LayerFillModel CreateDefaultFill(SlideLayer layer) =>
    new()
    {
      Id = Guid.NewGuid().ToString("N"),
      Kind = "solid",
      Color = layer is ShapeLayer shapeLayer ? shapeLayer.Style.Fill : "#FFFFFF",
      Opacity = 1,
      Enabled = true,
    };

  private static LayerStrokeModel CreateDefaultStroke(SlideLayer layer) =>
    new()
    {
      Id = Guid.NewGuid().ToString("N"),
      Kind = "solid",
      Color = layer is ShapeLayer shapeLayer ? shapeLayer.Style.Stroke : "#000000",
      Opacity = 1,
      Width = layer is ShapeLayer shape ? shape.Style.StrokeWidth : 1,
      Style = "solid",
      Position = "center",
      Sides = "all",
      Enabled = true,
    };

  private static LayerShadowModel CreateDefaultShadow() =>
    new()
    {
      Id = Guid.NewGuid().ToString("N"),
      Enabled = true,
      Color = "#000000",
      Opacity = 0.5,
      Angle = 135,
      Offset = 8,
      Radius = 8,
    };

  private static bool TryGetFillForMutation(SlideLayer layer, int index, out LayerFillModel fill)
  {
    if (layer.Fills is { } fills && index >= 0 && index < fills.Count)
    {
      fill = fills[index];
      return true;
    }

    fill = null!;
    return false;
  }

  private static bool TryGetStrokeForMutation(SlideLayer layer, int index, out LayerStrokeModel stroke)
  {
    if (layer.Strokes is { } strokes && index >= 0 && index < strokes.Count)
    {
      stroke = strokes[index];
      return true;
    }

    stroke = null!;
    return false;
  }

  public int SelectedEffectRowIndex
  {
    get => _selectedEffectRowIndex;
    set => SelectEffectRow(value);
  }

  internal bool ConsumePendingEffectSettings(int index)
  {
    if (PendingEffectSettingsIndex != index)
      return false;

    PendingEffectSettingsIndex = -1;
    return true;
  }

  internal LayerEffectModel? GetEffectAt(int index)
  {
    if (SelectedLayer?.Effects is not { } effects || index < 0 || index >= effects.Count)
      return null;

    return effects[index];
  }

  internal IReadOnlyList<string> GetEffectKindOptions(int index)
  {
    if (SelectedLayer?.Effects is not { } effects)
      return [];

    return LayerEffectStack.Kinds
      .Where(kind => LayerEffectStack.CanChangeKind(effects, index, kind))
      .Select(LayerEffectStack.DisplayName)
      .ToArray();
  }

  public void AddEffect(string kind)
  {
    bool added = false;
    CommitLayerMutation(layer =>
    {
      List<LayerEffectModel> effects = PresentationModelUtilities.EnsureObjectEffects(layer);
      if (!LayerEffectStack.CanAdd(effects, kind))
        return;

      effects.Insert(0, LayerEffectStack.CreateDefault(kind));
      LayerEffectStack.ProjectDropShadows(layer);
      added = true;
    });
    if (!added)
      return;

    NotifyInspectorPaintState();
    PendingEffectSettingsIndex = 0;
    SelectEffectRow(0);
  }

  public void RemoveEffectAt(int index)
  {
    string? layerId = SelectedLayer?.Id;
    CommitLayerMutation(layer =>
    {
      List<LayerEffectModel> effects = PresentationModelUtilities.EnsureObjectEffects(layer);
      if (index < 0 || index >= effects.Count)
        return;

      effects.RemoveAt(index);
      LayerEffectStack.ProjectDropShadows(layer);
    });
    if (!string.IsNullOrWhiteSpace(layerId))
      SelectLayerById(layerId);
    NotifyInspectorPaintState();
    SelectEffectRow(EffectRows.Count == 0 ? -1 : Math.Min(index, EffectRows.Count - 1));
  }

  public void SelectEffectRow(int index)
  {
    if (_suppressInspectorPaintRowBinding)
    {
      _selectedEffectRowIndex = index;
      return;
    }

    int effect = index >= 0 && index < EffectRows.Count ? index : -1;
    bool effectChanged = _selectedEffectRowIndex != effect;
    bool fillChanged = _selectedFillRowIndex != -1;
    bool strokeChanged = _selectedStrokeRowIndex != -1;
    bool shadowChanged = _selectedShadowRowIndex != -1;
    _selectedEffectRowIndex = effect;
    if (fillChanged)
      _selectedFillRowIndex = -1;
    if (strokeChanged)
      _selectedStrokeRowIndex = -1;
    if (shadowChanged)
      _selectedShadowRowIndex = -1;

    if (effectChanged)
    {
      OnPropertyChanged(nameof(SelectedEffectRowIndex));
      foreach (EditorInspectorEffectRowViewModel row in EffectRows)
        row.NotifySelection();
    }

    if (fillChanged)
    {
      OnPropertyChanged(nameof(SelectedFillRowIndex));
      foreach (EditorInspectorFillRowViewModel row in FillRows)
        row.NotifySelection();
    }

    if (strokeChanged)
    {
      OnPropertyChanged(nameof(SelectedStrokeRowIndex));
      foreach (EditorInspectorStrokeRowViewModel row in StrokeRows)
        row.NotifySelection();
    }

    if (shadowChanged)
    {
      OnPropertyChanged(nameof(SelectedShadowRowIndex));
      foreach (EditorInspectorShadowRowViewModel row in ShadowRows)
        row.NotifySelection();
    }
  }

  public void ReorderEffects(IReadOnlyList<int> fromIndices)
  {
    string? selectedId = GetEffectAt(_selectedEffectRowIndex)?.Id;
    bool applied = false;
    CommitLayerMutation(layer =>
    {
      List<LayerEffectModel> effects = PresentationModelUtilities.EnsureObjectEffects(layer);
      applied = PaintStackReorder.TryApply(effects, fromIndices);
      if (applied)
        LayerEffectStack.ProjectDropShadows(layer);
    });
    if (!applied)
    {
      RefreshInspectorPaintRows();
      return;
    }

    RelabelEffectRows();
    SelectEffectRow(IndexOfEffectId(selectedId));
  }

  public void SetEffectKindAt(int index, string kind)
  {
    CommitLayerMutation(layer =>
    {
      List<LayerEffectModel> effects = PresentationModelUtilities.EnsureObjectEffects(layer);
      if (!LayerEffectStack.CanChangeKind(effects, index, kind))
        return;

      effects[index] = LayerEffectStack.ChangeKind(effects[index], kind);
      LayerEffectStack.ProjectDropShadows(layer);
    });
    if (_interactiveGeometryPreview)
      _interactiveEffectMutated = true;
    NotifyEffectRow(index);
  }

  public void SetEffectNoiseTypeAt(int index, string noiseType)
  {
    string next = noiseType.ToLowerInvariant();
    CommitLayerMutation(layer =>
    {
      List<LayerEffectModel> effects = PresentationModelUtilities.EnsureObjectEffects(layer);
      if (index < 0 || index >= effects.Count || effects[index] is not NoiseEffectModel noise)
        return;

      if (!string.Equals(noise.NoiseType, "multi", StringComparison.OrdinalIgnoreCase)
          && string.Equals(next, "multi", StringComparison.Ordinal))
      {
        noise.Opacity = 0.15;
      }

      noise.NoiseType = next;
    });
    if (_interactiveGeometryPreview)
      _interactiveEffectMutated = true;
    NotifyEffectRow(index);
  }

  internal void UpdateEffect(int index, Action<LayerEffectModel> update, bool refreshRow = false)
  {
    if (_interactiveGeometryPreview
        && SelectedLayer?.Effects is { } live
        && (uint)index < (uint)live.Count)
    {
      update(live[index]);
      _interactivePreviewEffectIndex = index;
      _interactiveEffectMutated = true;
      MarkInteractivePreviewMutated();
      NotifyInteractivePreviewChanged(EditorLivePropertyKind.Effects);
      if (refreshRow)
        NotifyEffectRow(index);
      return;
    }

    CommitLayerMutation(layer =>
    {
      List<LayerEffectModel> effects = PresentationModelUtilities.EnsureObjectEffects(layer);
      if (index < 0 || index >= effects.Count)
        return;

      update(effects[index]);
      LayerEffectStack.ProjectDropShadows(layer);
    });
    NotifyEffectRowIfIdle(index);
  }

  private int IndexOfEffectId(string? id)
  {
    if (string.IsNullOrEmpty(id) || SelectedLayer?.Effects is not { } effects)
      return -1;

    for (int i = 0; i < effects.Count; i++)
    {
      if (string.Equals(effects[i].Id, id, StringComparison.Ordinal))
        return i;
    }

    return -1;
  }

  private void RelabelEffectRows()
  {
    for (int i = 0; i < EffectRows.Count; i++)
      EffectRows[i].BindIndex(i);

    OnPropertyChanged(nameof(CanReorderEffects));
  }

  private void NotifyEffectRowIfIdle(int index)
  {
    if (_interactiveGeometryPreview)
      return;

    NotifyEffectRow(index);
  }

  private void NotifyEffectRow(int index)
  {
    if (index >= 0 && index < EffectRows.Count)
      EffectRows[index].NotifyAll();
  }
}
