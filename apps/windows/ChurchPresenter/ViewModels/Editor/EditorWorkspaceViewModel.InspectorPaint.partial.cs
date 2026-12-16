using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
  private bool _showIndividualCornerRadiusInputs;
  private int _selectedFillGradientStopIndex;
  private int _selectedStrokeGradientStopIndex;

  public bool ShowShapePaintSections =>
    _warmingLayerPropertySections
    || SelectedLayer is ShapeLayer or MediaLayer or WebLayer or LiveInputLayer or VectorLayer or TextLayer;

  public bool ShowTextPaintSections => _warmingLayerPropertySections || SelectedLayer is TextLayer;

  public bool ShowShapeRoundnessField =>
    SelectedLayer is ShapeLayer { ShapeType: "roundedRectangle" };

  public bool ShowShapeStarFields =>
    SelectedLayer is ShapeLayer { ShapeType: "star" };

  public bool ShowShapePolygonFields =>
    SelectedLayer is ShapeLayer { ShapeType: "polygon" };

  public bool ShowShapeArrowFields =>
    SelectedLayer is ShapeLayer { ShapeType: "rightArrow" or "doubleArrow" };

  public IReadOnlyList<string> FillKindOptions { get; } =
  (string[])[
    "solid",
    "linearGradient",
    "radialGradient",
    "angleGradient",
    "diamondGradient",
    "image",
    "video",
    "liveInput",
    "web",
    "objectRef",
    "backgroundBlur",
    "backgroundInvert",
  ];

  public IReadOnlyList<string> StrokeStyleOptions { get; } =
    (string[])["solid", "squareDash", "shortDash", "longDash"];

  public IReadOnlyList<string> StrokePositionOptions { get; } =
    (string[])["center", "inside", "outside"];

  public IReadOnlyList<string> FeatherStyleOptions { get; } =
    (string[])["inside", "center", "outside"];

  public IReadOnlyList<string> BlendModeOptions { get; } =
  (string[])[
    "normal",
    "multiply",
    "screen",
    "overlay",
    "darken",
    "lighten",
    "plusLighter",
  ];

  public IReadOnlyList<string> TextFitOptions => TextScaleCatalog.Labels;

  public IReadOnlyList<string> LineFillMaskStyleOptions { get; } =
    (string[])["fullWidth", "lineWidth", "maxLineWidth"];

  public IReadOnlyList<string> RuntimeTextBindingKindOptions { get; } =
  (string[])[
    "countdown",
    "countdownToTime",
    "elapsed",
    "systemClock",
    "videoCountdown",
    "mediaRemaining",
    "namedTextObject",
    "currentSlideText",
    "nextSlideText",
  ];

  public double SelectedShapeRoundness
  {
    get => (SelectedLayer as ShapeLayer)?.Roundness ?? 0;
    set => CommitLayerMutation(layer =>
    {
      if (layer is ShapeLayer shapeLayer)
        shapeLayer.Roundness = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
    });
  }

  public double SelectedShapePointCount
  {
    get => (SelectedLayer as ShapeLayer)?.PointCount ?? 5;
    set => CommitLayerMutation(layer =>
    {
      if (layer is ShapeLayer shapeLayer)
        shapeLayer.PointCount = (int)Math.Max(3, value);
    });
  }

  public double SelectedShapeInnerRadius
  {
    get => (SelectedLayer as ShapeLayer)?.InnerRadius ?? 0.5;
    set => CommitLayerMutation(layer =>
    {
      if (layer is ShapeLayer shapeLayer)
        shapeLayer.InnerRadius = Math.Clamp(EditorNumericPrecision.RoundInspectorDecimal(value), 0, 1);
    });
  }

  public double SelectedShapeSideCount
  {
    get => (SelectedLayer as ShapeLayer)?.SideCount ?? 6;
    set => CommitLayerMutation(layer =>
    {
      if (layer is ShapeLayer shapeLayer)
        shapeLayer.SideCount = (int)Math.Max(3, value);
    });
  }

  public string SelectedArrowStartStyle
  {
    get => (SelectedLayer as ShapeLayer)?.ArrowControl?.StartStyle ?? string.Empty;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not ShapeLayer shapeLayer)
        return;

      shapeLayer.ArrowControl ??= new ArrowControlModel();
      shapeLayer.ArrowControl.StartStyle = string.IsNullOrWhiteSpace(value) ? null : value;
    });
  }

  public string SelectedArrowEndStyle
  {
    get => (SelectedLayer as ShapeLayer)?.ArrowControl?.EndStyle ?? string.Empty;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not ShapeLayer shapeLayer)
        return;

      shapeLayer.ArrowControl ??= new ArrowControlModel();
      shapeLayer.ArrowControl.EndStyle = string.IsNullOrWhiteSpace(value) ? null : value;
    });
  }

  public string SelectedFillKind
  {
    get => NormalizeFillKind(PeekPrimaryFill(SelectedLayer)?.Kind);
    set => CommitLayerMutation(layer =>
    {
      if (PeekPrimaryFill(layer) is not { } fill)
        return;

      fill.Kind = NormalizeFillKind(value);
      if (IsGradientKind(fill.Kind))
        EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
      if (string.Equals(fill.Kind, "image", StringComparison.OrdinalIgnoreCase))
        fill.Fit ??= "cover";
      SyncShapeLegacyFill(layer, fill);
    });
  }

  public int SelectedFillGradientStopIndex
  {
    get => ClampStopIndex(_selectedFillGradientStopIndex, PeekPrimaryFill(SelectedLayer)?.Gradient);
    set
    {
      int next = ClampStopIndex(value, PeekPrimaryFill(SelectedLayer)?.Gradient);
      if (_selectedFillGradientStopIndex == next)
        return;

      _selectedFillGradientStopIndex = next;
      OnPropertyChanged(nameof(SelectedFillGradientStopIndex));
      OnPropertyChanged(nameof(SelectedObjectFillColor));
    }
  }

  public IReadOnlyList<GradientStop> SelectedFillGradientStops =>
    PeekPrimaryFill(SelectedLayer)?.Gradient?.Stops ?? [];

  public double SelectedFillGradientAngle
  {
    get => PeekPrimaryFill(SelectedLayer)?.Gradient?.Angle ?? 90;
    set => CommitLayerMutation(layer =>
    {
      if (PeekPrimaryFill(layer) is not { } fill)
        return;

      EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
      fill.Gradient.Angle = Math.Clamp(EditorNumericPrecision.RoundInspectorDecimal(value), 0, 360);
    });
  }

  public string SelectedFillImageLabel
  {
    get
    {
      string? mediaId = PeekPrimaryFill(SelectedLayer)?.MediaId;
      return string.IsNullOrWhiteSpace(mediaId) ? string.Empty : System.IO.Path.GetFileName(mediaId);
    }
  }

  public void AddFillGradientStop()
  {
    CommitLayerMutation(layer =>
    {
      var fill = GetOrCreatePrimaryFill(layer);
      if (!IsGradientKind(fill.Kind))
        fill.Kind = "linearGradient";
      EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
      fill.Gradient.Stops.Add(CreateGradientStop(fill.Color, fill.Gradient.Stops));
      _selectedFillGradientStopIndex = fill.Gradient.Stops.Count - 1;
    });
    NotifyInspectorPaintState();
  }

  public async Task PickFillImageAsync()
  {
    string? mediaPath = await PickMediaFileAsync(includeVideo: false, includeImage: true).ConfigureAwait(true);
    if (string.IsNullOrWhiteSpace(mediaPath))
      return;

    CommitLayerMutation(layer =>
    {
      var fill = GetOrCreatePrimaryFill(layer);
      fill.Kind = "image";
      fill.MediaId = mediaPath;
      fill.Fit ??= "cover";
      fill.Enabled = true;
    });
    NotifyInspectorPaintState();
  }

  public bool HasPrimaryFill => SelectedLayer?.Fills is { Count: > 0 };

  public bool HasPrimaryStroke => SelectedLayer?.Strokes is { Count: > 0 };

  public bool SelectedFillEnabled
  {
    get => PeekPrimaryFill(SelectedLayer) is { Enabled: var enabled } ? enabled is not false : false;
    set
    {
      if (PeekPrimaryFill(SelectedLayer) is not { } current || (current.Enabled is not false) == value)
        return;

      CommitLayerMutation(layer =>
      {
        if (PeekPrimaryFill(layer) is not { } fill)
          return;

        fill.Enabled = value;
      });
    }
  }

  public string SelectedObjectFillColor
  {
    get => ResolvePaintColor(PeekPrimaryFill(SelectedLayer)?.Kind, PeekPrimaryFill(SelectedLayer)?.Gradient, SelectedFillGradientStopIndex)
           ?? PeekPrimaryFill(SelectedLayer)?.Color
           ?? (SelectedLayer as ShapeLayer)?.Style?.Fill
           ?? "#3B82F6";
    set => CommitLayerMutation(layer =>
    {
      if (PeekPrimaryFill(layer) is not { } fill)
        return;

      fill.Color = value;
      if (IsGradientKind(fill.Kind))
      {
        EnsureGradient(fill.Gradient ??= new FillGradientModel(), fill.Color);
        int index = ClampStopIndex(_selectedFillGradientStopIndex, fill.Gradient);
        fill.Gradient.Stops[index].Color = value;
      }

      SyncShapeLegacyFill(layer, fill);
    });
  }

  public double SelectedFillOpacity
  {
    get => PeekPrimaryFill(SelectedLayer)?.Opacity ?? 1;
    set
    {
      value = EditorNumericPrecision.RoundOpacityUnit(value);
      if (_interactiveGeometryPreview)
      {
        PreviewSelectedFillOpacity(value);
        return;
      }

      CommitLayerMutation(layer =>
      {
        if (PeekPrimaryFill(layer) is not { } fill)
          return;

        fill.Opacity = value;
        if (layer is ShapeLayer shapeLayer)
          shapeLayer.Style.FillOpacity = fill.Opacity;
      });
    }
  }

  public bool SelectedStrokeEnabled
  {
    get => PeekPrimaryStroke(SelectedLayer) is { Enabled: var enabled } ? enabled is not false : false;
    set => CommitLayerMutation(layer =>
    {
      if (PeekPrimaryStroke(layer) is not { } stroke)
        return;

      stroke.Enabled = value;
    });
  }

  public string SelectedStrokeKind
  {
    get => NormalizeStrokePaintKind(PeekPrimaryStroke(SelectedLayer)?.Kind);
    set => CommitLayerMutation(layer =>
    {
      if (PeekPrimaryStroke(layer) is not { } stroke)
        return;

      stroke.Kind = NormalizeStrokePaintKind(value);
      if (IsGradientKind(stroke.Kind))
        EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
    });
  }

  public int SelectedStrokeGradientStopIndex
  {
    get => ClampStopIndex(_selectedStrokeGradientStopIndex, PeekPrimaryStroke(SelectedLayer)?.Gradient);
    set
    {
      int next = ClampStopIndex(value, PeekPrimaryStroke(SelectedLayer)?.Gradient);
      if (_selectedStrokeGradientStopIndex == next)
        return;

      _selectedStrokeGradientStopIndex = next;
      OnPropertyChanged(nameof(SelectedStrokeGradientStopIndex));
      OnPropertyChanged(nameof(SelectedObjectStrokeColor));
    }
  }

  public IReadOnlyList<GradientStop> SelectedStrokeGradientStops =>
    PeekPrimaryStroke(SelectedLayer)?.Gradient?.Stops ?? [];

  public double SelectedStrokeGradientAngle
  {
    get => PeekPrimaryStroke(SelectedLayer)?.Gradient?.Angle ?? 90;
    set => CommitLayerMutation(layer =>
    {
      if (PeekPrimaryStroke(layer) is not { } stroke)
        return;

      EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
      stroke.Gradient.Angle = Math.Clamp(EditorNumericPrecision.RoundInspectorDecimal(value), 0, 360);
    });
  }

  public void AddStrokeGradientStop()
  {
    CommitLayerMutation(layer =>
    {
      var stroke = GetOrCreatePrimaryStroke(layer);
      if (!IsGradientKind(stroke.Kind))
        stroke.Kind = "linearGradient";
      EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
      stroke.Gradient.Stops.Add(CreateGradientStop(stroke.Color, stroke.Gradient.Stops));
      _selectedStrokeGradientStopIndex = stroke.Gradient.Stops.Count - 1;
    });
    NotifyInspectorPaintState();
  }

  public string SelectedObjectStrokeColor
  {
    get => ResolvePaintColor(PeekPrimaryStroke(SelectedLayer)?.Kind, PeekPrimaryStroke(SelectedLayer)?.Gradient, SelectedStrokeGradientStopIndex)
           ?? PeekPrimaryStroke(SelectedLayer)?.Color
           ?? (SelectedLayer as ShapeLayer)?.Style?.Stroke
           ?? "#1D4ED8";
    set => CommitLayerMutation(layer =>
    {
      if (PeekPrimaryStroke(layer) is not { } stroke)
        return;

      stroke.Color = value;
      if (IsGradientKind(stroke.Kind))
      {
        EnsureGradient(stroke.Gradient ??= new FillGradientModel(), stroke.Color);
        int index = ClampStopIndex(_selectedStrokeGradientStopIndex, stroke.Gradient);
        stroke.Gradient.Stops[index].Color = value;
      }

      SyncShapeLegacyStroke(layer, stroke);
    });
  }

  public double SelectedStrokeWidth
  {
    get => PeekPrimaryStroke(SelectedLayer)?.Width ?? 1;
    set
    {
      value = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
      if (_interactiveGeometryPreview)
      {
        PreviewSelectedStrokeWidth(value);
        return;
      }

      CommitLayerMutation(layer =>
      {
        if (PeekPrimaryStroke(layer) is not { } stroke)
          return;

        stroke.Width = value;
        if (layer is ShapeLayer shapeLayer)
          shapeLayer.Style.StrokeWidth = stroke.Width;
      });
    }
  }

  public double SelectedStrokeOpacity
  {
    get => PeekPrimaryStroke(SelectedLayer)?.Opacity ?? 1;
    set
    {
      value = EditorNumericPrecision.RoundOpacityUnit(value);
      if (_interactiveGeometryPreview)
      {
        PreviewSelectedStrokeOpacity(value);
        return;
      }

      CommitLayerMutation(layer =>
      {
        if (PeekPrimaryStroke(layer) is not { } stroke)
          return;

        stroke.Opacity = value;
        if (layer is ShapeLayer shapeLayer)
          shapeLayer.Style.StrokeOpacity = stroke.Opacity;
      });
    }
  }

  private void PreviewSelectedFillOpacity(double value)
  {
    int index = _interactivePreviewFillIndex >= 0 ? _interactivePreviewFillIndex : 0;
    PreviewFillOpacityAt(index, value);
  }

  private void PreviewSelectedStrokeOpacity(double value)
  {
    int index = _interactivePreviewStrokeIndex >= 0 ? _interactivePreviewStrokeIndex : 0;
    PreviewStrokeOpacityAt(index, value);
  }

  private void PreviewSelectedStrokeWidth(double value)
  {
    int index = _interactivePreviewStrokeIndex >= 0 ? _interactivePreviewStrokeIndex : 0;
    PreviewStrokeWidthAt(index, value);
  }

  public string SelectedStrokeStyle
  {
    get => PeekPrimaryStroke(SelectedLayer)?.Style ?? "solid";
    set => CommitLayerMutation(layer =>
    {
      if (PeekPrimaryStroke(layer) is not { } stroke)
        return;

      stroke.Style = string.IsNullOrWhiteSpace(value) ? "solid" : value;
    });
  }

  public string SelectedStrokePosition
  {
    get => PeekPrimaryStroke(SelectedLayer)?.Position ?? "center";
    set => CommitLayerMutation(layer =>
    {
      if (PeekPrimaryStroke(layer) is not { } stroke)
        return;

      stroke.Position = string.IsNullOrWhiteSpace(value) ? "center" : value;
    });
  }

  public bool SelectedObjectShadowEnabled
  {
    get => SelectedLayer?.Shadow?.Enabled ?? false;
    set => CommitLayerMutation(layer => GetOrCreateObjectShadow(layer).Enabled = value);
  }

  public string SelectedObjectShadowColor
  {
    get => SelectedLayer?.Shadow?.Color ?? "#000000";
    set => CommitLayerMutation(layer => GetOrCreateObjectShadow(layer).Color = value);
  }

  public double SelectedObjectShadowOpacity
  {
    get => SelectedLayer?.Shadow?.Opacity ?? 0.5;
    set => CommitLayerMutation(layer => GetOrCreateObjectShadow(layer).Opacity = EditorNumericPrecision.RoundOpacityUnit(value));
  }

  public double SelectedObjectShadowAngle
  {
    get => SelectedLayer?.Shadow?.Angle ?? 0;
    set => CommitLayerMutation(layer => GetOrCreateObjectShadow(layer).Angle = EditorNumericPrecision.RoundInspectorDecimal(value));
  }

  public double SelectedObjectShadowOffset
  {
    get => SelectedLayer?.Shadow?.Offset ?? 0;
    set => CommitLayerMutation(layer => GetOrCreateObjectShadow(layer).Offset = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value)));
  }

  public double SelectedObjectShadowRadius
  {
    get => SelectedLayer?.Shadow?.Radius ?? 0;
    set => CommitLayerMutation(layer => GetOrCreateObjectShadow(layer).Radius = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value)));
  }

  public bool SelectedObjectFeatherEnabled
  {
    get => SelectedLayer?.Feather?.Enabled ?? false;
    set
    {
      if ((SelectedLayer?.Feather?.Enabled ?? false) == value)
        return;

      CommitLayerMutation(layer => GetOrCreateObjectFeather(layer).Enabled = value);
    }
  }

  public double SelectedObjectFeatherRadius
  {
    get => SelectedLayer?.Feather?.Radius ?? 0;
    set => CommitLayerMutation(layer => GetOrCreateObjectFeather(layer).Radius = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value)));
  }

  public string SelectedObjectFeatherStyle
  {
    get => SelectedLayer?.Feather?.Style ?? "center";
    set => CommitLayerMutation(layer => GetOrCreateObjectFeather(layer).Style = string.IsNullOrWhiteSpace(value) ? "center" : value);
  }

  public string SelectedBlendMode
  {
    get => SelectedLayer?.BlendMode ?? "normal";
    set => CommitLayerMutation(layer => layer.BlendMode = string.IsNullOrWhiteSpace(value) ? "normal" : value);
  }

  public bool ShowIndividualCornerRadiusInputs
  {
    get => _showIndividualCornerRadiusInputs;
    set
    {
      if (!SetProperty(ref _showIndividualCornerRadiusInputs, value))
        return;

      if (SelectedLayer == null)
        return;

      if (value)
      {
        CommitLayerMutation(layer => EnsureIndividualCornerRadiiInitialized(layer.Transform));
        return;
      }

      CommitLayerMutation(layer =>
      {
        layer.Transform.CornerRadiusTopLeft = null;
        layer.Transform.CornerRadiusTopRight = null;
        layer.Transform.CornerRadiusBottomRight = null;
        layer.Transform.CornerRadiusBottomLeft = null;
      });
    }
  }

  public double SelectedLayerCornerRadius
  {
    get => SelectedLayer?.Transform.CornerRadius ?? 0;
    set
    {
      value = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
      if (_interactiveGeometryPreview)
      {
        PreviewSelectedLayerCornerRadius(value);
        return;
      }

      CommitLayerMutation(layer => ApplyUniformCornerRadius(layer.Transform, value, ShowIndividualCornerRadiusInputs));
    }
  }

  public double SelectedLayerCornerRadiusTopLeft
  {
    get => ResolveCornerRadius(SelectedLayer?.Transform, static transform => transform.CornerRadiusTopLeft);
    set
    {
      value = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
      if (_interactiveGeometryPreview)
      {
        PreviewSelectedLayerCornerRadiusTopLeft(value);
        return;
      }

      CommitLayerMutation(layer => layer.Transform.CornerRadiusTopLeft = value);
    }
  }

  public double SelectedLayerCornerRadiusTopRight
  {
    get => ResolveCornerRadius(SelectedLayer?.Transform, static transform => transform.CornerRadiusTopRight);
    set
    {
      value = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
      if (_interactiveGeometryPreview)
      {
        PreviewSelectedLayerCornerRadiusTopRight(value);
        return;
      }

      CommitLayerMutation(layer => layer.Transform.CornerRadiusTopRight = value);
    }
  }

  public double SelectedLayerCornerRadiusBottomRight
  {
    get => ResolveCornerRadius(SelectedLayer?.Transform, static transform => transform.CornerRadiusBottomRight);
    set
    {
      value = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
      if (_interactiveGeometryPreview)
      {
        PreviewSelectedLayerCornerRadiusBottomRight(value);
        return;
      }

      CommitLayerMutation(layer => layer.Transform.CornerRadiusBottomRight = value);
    }
  }

  public double SelectedLayerCornerRadiusBottomLeft
  {
    get => ResolveCornerRadius(SelectedLayer?.Transform, static transform => transform.CornerRadiusBottomLeft);
    set
    {
      value = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
      if (_interactiveGeometryPreview)
      {
        PreviewSelectedLayerCornerRadiusBottomLeft(value);
        return;
      }

      CommitLayerMutation(layer => layer.Transform.CornerRadiusBottomLeft = value);
    }
  }

  private void PreviewSelectedLayerCornerRadius(double value)
  {
    if (SelectedLayer?.Transform is not LayerTransformModel transform)
      return;

    ApplyUniformCornerRadius(transform, value, ShowIndividualCornerRadiusInputs);
    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private void PreviewSelectedLayerCornerRadiusTopLeft(double value)
  {
    if (SelectedLayer?.Transform is not LayerTransformModel transform)
      return;

    transform.CornerRadiusTopLeft = value;
    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private void PreviewSelectedLayerCornerRadiusTopRight(double value)
  {
    if (SelectedLayer?.Transform is not LayerTransformModel transform)
      return;

    transform.CornerRadiusTopRight = value;
    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private void PreviewSelectedLayerCornerRadiusBottomRight(double value)
  {
    if (SelectedLayer?.Transform is not LayerTransformModel transform)
      return;

    transform.CornerRadiusBottomRight = value;
    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private void PreviewSelectedLayerCornerRadiusBottomLeft(double value)
  {
    if (SelectedLayer?.Transform is not LayerTransformModel transform)
      return;

    transform.CornerRadiusBottomLeft = value;
    MarkInteractivePreviewMutated();
    NotifyInteractivePreviewChanged();
  }

  private static void ApplyUniformCornerRadius(LayerTransformModel transform, double radius, bool syncIndividualCorners)
  {
    transform.CornerRadius = radius;
    if (syncIndividualCorners)
    {
      transform.CornerRadiusTopLeft = radius;
      transform.CornerRadiusTopRight = radius;
      transform.CornerRadiusBottomRight = radius;
      transform.CornerRadiusBottomLeft = radius;
    }
    else
    {
      transform.CornerRadiusTopLeft = null;
      transform.CornerRadiusTopRight = null;
      transform.CornerRadiusBottomRight = null;
      transform.CornerRadiusBottomLeft = null;
    }
  }

  public bool SelectedLayerFlipX
  {
    get => SelectedLayer?.Transform.FlipX ?? false;
    set => CommitLayerMutation(layer => layer.Transform.FlipX = value);
  }

  public bool SelectedLayerFlipY
  {
    get => SelectedLayer?.Transform.FlipY ?? false;
    set => CommitLayerMutation(layer => layer.Transform.FlipY = value);
  }

  public bool SelectedLayerLocked
  {
    get => SelectedLayer?.Locked ?? false;
    set => CommitLayerMutation(layer => layer.Locked = value);
  }

  public bool SelectedLayerEditorHidden
  {
    get => SelectedLayer?.EditorHidden ?? false;
    set => CommitLayerMutation(layer => layer.EditorHidden = value);
  }

  public bool SelectedLayerAudienceVisible
  {
    get => SelectedLayer?.Visible ?? true;
    set => CommitLayerMutation(layer => layer.Visible = value);
  }

  public string SelectedTextFit
  {
    get => TextScaleCatalog.Label((SelectedLayer as TextLayer)?.TextFit);
    set
    {
      string document = TextScaleCatalog.ToDocument(value);
      if (SelectedLayer is TextLayer current
          && string.Equals(TextScaleCatalog.Label(current.TextFit), TextScaleCatalog.Label(document), StringComparison.Ordinal))
      {
        return;
      }

      string content = ReadSelectedTextContent();
      CommitLayerMutation(layer =>
      {
        if (layer is not TextLayer textLayer)
          return;

        textLayer.TextFit = document;
        if (TextScaleCatalog.IsFitBox(document))
        {
          textLayer.TextBoxSizing = TextBoxSizingPolicy.AutoHeightDocument;
          ApplyFittedTextBox(textLayer, content, TextBoxSizing.AutoHeight);
        }
        else
        {
          textLayer.TextBoxSizing = TextBoxSizingPolicy.FixedDocument;
        }
      });
      OnPropertyChanged(nameof(SelectedTextBoxSizing));
    }
  }

  public double SelectedTextPadding
  {
    get => (SelectedLayer as TextLayer)?.Padding ?? 0;
    set => CommitLayerMutation(layer =>
    {
      if (layer is TextLayer textLayer)
        textLayer.Padding = Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
    });
  }

  public bool SelectedLineFillMaskEnabled
  {
    get => (SelectedLayer as TextLayer)?.LineFillMask?.Enabled ?? false;
    set
    {
      if (((SelectedLayer as TextLayer)?.LineFillMask?.Enabled ?? false) == value)
        return;

      CommitLayerMutation(layer =>
      {
        if (layer is not TextLayer textLayer)
          return;

        textLayer.LineFillMask ??= new TextLineFillMaskModel();
        textLayer.LineFillMask.Enabled = value;
      });
    }
  }

  public double SelectedLineFillMaskOffsetX
  {
    get => (SelectedLayer as TextLayer)?.LineFillMask?.OffsetX ?? 0;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not TextLayer textLayer)
        return;

      textLayer.LineFillMask ??= new TextLineFillMaskModel();
      textLayer.LineFillMask.OffsetX = EditorNumericPrecision.RoundInspectorDecimal(value);
    });
  }

  public double SelectedLineFillMaskOffsetY
  {
    get => (SelectedLayer as TextLayer)?.LineFillMask?.OffsetY ?? 0;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not TextLayer textLayer)
        return;

      textLayer.LineFillMask ??= new TextLineFillMaskModel();
      textLayer.LineFillMask.OffsetY = EditorNumericPrecision.RoundInspectorDecimal(value);
    });
  }

  public string SelectedLineFillMaskStyle
  {
    get => (SelectedLayer as TextLayer)?.LineFillMask?.Style ?? "fullWidth";
    set => CommitLayerMutation(layer =>
    {
      if (layer is not TextLayer textLayer)
        return;

      textLayer.LineFillMask ??= new TextLineFillMaskModel();
      textLayer.LineFillMask.Style = string.IsNullOrWhiteSpace(value) ? "fullWidth" : value;
    });
  }

  public string SelectedThemeTextBindingRole
  {
    get => (SelectedLayer as TextLayer)?.ThemeTextBinding?.Role ?? string.Empty;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not TextLayer textLayer)
        return;

      if (string.IsNullOrWhiteSpace(value)
          && string.IsNullOrWhiteSpace(textLayer.ThemeTextBinding?.TextBlockId)
          && string.IsNullOrWhiteSpace(textLayer.ThemeTextBinding?.PlaceholderText))
      {
        textLayer.ThemeTextBinding = null;
        return;
      }

      textLayer.ThemeTextBinding ??= new ThemeTextBinding();
      textLayer.ThemeTextBinding.Role = string.IsNullOrWhiteSpace(value) ? null : value;
    });
  }

  public string SelectedThemeTextBindingTextBlockId
  {
    get => (SelectedLayer as TextLayer)?.ThemeTextBinding?.TextBlockId ?? string.Empty;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not TextLayer textLayer)
        return;

      if (string.IsNullOrWhiteSpace(value)
          && string.IsNullOrWhiteSpace(textLayer.ThemeTextBinding?.Role)
          && string.IsNullOrWhiteSpace(textLayer.ThemeTextBinding?.PlaceholderText))
      {
        textLayer.ThemeTextBinding = null;
        return;
      }

      textLayer.ThemeTextBinding ??= new ThemeTextBinding();
      textLayer.ThemeTextBinding.TextBlockId = string.IsNullOrWhiteSpace(value) ? null : value;
    });
  }

  public string SelectedThemeTextBindingPlaceholder
  {
    get => (SelectedLayer as TextLayer)?.ThemeTextBinding?.PlaceholderText ?? string.Empty;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not TextLayer textLayer)
        return;

      textLayer.ThemeTextBinding ??= new ThemeTextBinding();
      textLayer.ThemeTextBinding.PlaceholderText = string.IsNullOrWhiteSpace(value) ? null : value;
    });
  }

  public string SelectedRuntimeTextBindingKind
  {
    get => (SelectedLayer as TextLayer)?.RuntimeTextBinding?.Kind ?? string.Empty;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not TextLayer textLayer)
        return;

      if (string.IsNullOrWhiteSpace(value)
          && string.IsNullOrWhiteSpace(textLayer.RuntimeTextBinding?.ProviderId)
          && string.IsNullOrWhiteSpace(textLayer.RuntimeTextBinding?.Format)
          && string.IsNullOrWhiteSpace(textLayer.RuntimeTextBinding?.Fallback))
      {
        textLayer.RuntimeTextBinding = null;
        return;
      }

      textLayer.RuntimeTextBinding ??= new RuntimeTextBinding();
      textLayer.RuntimeTextBinding.Kind = string.IsNullOrWhiteSpace(value) ? null : value;
    });
  }

  public string SelectedRuntimeTextBindingProviderId
  {
    get => (SelectedLayer as TextLayer)?.RuntimeTextBinding?.ProviderId ?? string.Empty;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not TextLayer textLayer)
        return;

      textLayer.RuntimeTextBinding ??= new RuntimeTextBinding();
      textLayer.RuntimeTextBinding.ProviderId = string.IsNullOrWhiteSpace(value) ? null : value;
    });
  }

  public string SelectedRuntimeTextBindingFormat
  {
    get => (SelectedLayer as TextLayer)?.RuntimeTextBinding?.Format ?? string.Empty;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not TextLayer textLayer)
        return;

      textLayer.RuntimeTextBinding ??= new RuntimeTextBinding();
      textLayer.RuntimeTextBinding.Format = string.IsNullOrWhiteSpace(value) ? null : value;
    });
  }

  public string SelectedRuntimeTextBindingFallback
  {
    get => (SelectedLayer as TextLayer)?.RuntimeTextBinding?.Fallback ?? string.Empty;
    set => CommitLayerMutation(layer =>
    {
      if (layer is not TextLayer textLayer)
        return;

      textLayer.RuntimeTextBinding ??= new RuntimeTextBinding();
      textLayer.RuntimeTextBinding.Fallback = string.IsNullOrWhiteSpace(value) ? null : value;
    });
  }

  public bool SelectedTextOutlineEnabled
  {
    get => (SelectedLayer as TextLayer)?.Style?.Outline.Enabled ?? false;
    set
    {
      if (((SelectedLayer as TextLayer)?.Style?.Outline.Enabled ?? false) == value)
        return;

      CommitLayerMutation(layer =>
      {
        if (layer is TextLayer textLayer)
          (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Outline.Enabled = value;
      });
    }
  }

  public string SelectedTextOutlineColor
  {
    get => (SelectedLayer as TextLayer)?.Style?.Outline.Color ?? "#000000";
    set => CommitLayerMutation(layer =>
    {
      if (layer is TextLayer textLayer)
        (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Outline.Color = value;
    });
  }

  public double SelectedTextOutlineWidth
  {
    get => (SelectedLayer as TextLayer)?.Style?.Outline.Width ?? 0;
    set => CommitLayerMutation(layer =>
    {
      if (layer is TextLayer textLayer)
        (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Outline.Width =
          Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
    });
  }

  public bool SelectedTextShadowEnabled
  {
    get => (SelectedLayer as TextLayer)?.Style?.Shadow.Enabled ?? false;
    set
    {
      if (((SelectedLayer as TextLayer)?.Style?.Shadow.Enabled ?? false) == value)
        return;

      CommitLayerMutation(layer =>
      {
        if (layer is TextLayer textLayer)
          (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Shadow.Enabled = value;
      });
    }
  }

  public string SelectedTextShadowColor
  {
    get => (SelectedLayer as TextLayer)?.Style?.Shadow.Color ?? "#000000";
    set => CommitLayerMutation(layer =>
    {
      if (layer is TextLayer textLayer)
        (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Shadow.Color = value;
    });
  }

  public double SelectedTextShadowOffsetX
  {
    get => (SelectedLayer as TextLayer)?.Style?.Shadow.OffsetX ?? 0;
    set => CommitLayerMutation(layer =>
    {
      if (layer is TextLayer textLayer)
        (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Shadow.OffsetX =
          EditorNumericPrecision.RoundInspectorDecimal(value);
    });
  }

  public double SelectedTextShadowOffsetY
  {
    get => (SelectedLayer as TextLayer)?.Style?.Shadow.OffsetY ?? 0;
    set => CommitLayerMutation(layer =>
    {
      if (layer is TextLayer textLayer)
        (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Shadow.OffsetY =
          EditorNumericPrecision.RoundInspectorDecimal(value);
    });
  }

  public double SelectedTextShadowBlur
  {
    get => (SelectedLayer as TextLayer)?.Style?.Shadow.Blur ?? 0;
    set => CommitLayerMutation(layer =>
    {
      if (layer is TextLayer textLayer)
        (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Shadow.Blur =
          Math.Max(0, EditorNumericPrecision.RoundInspectorDecimal(value));
    });
  }

  private static LayerFillModel? PeekPrimaryFill(SlideLayer? layer) =>
    layer?.Fills is { Count: > 0 } fills ? fills[0] : null;

  private static LayerStrokeModel? PeekPrimaryStroke(SlideLayer? layer) =>
    layer?.Strokes is { Count: > 0 } strokes ? strokes[0] : null;

  private static LayerFillModel GetOrCreatePrimaryFill(SlideLayer? layer)
  {
    if (layer == null)
      return new LayerFillModel { Id = "default", Enabled = true };

    layer.Fills ??= new List<LayerFillModel>();
    if (layer.Fills.Count == 0)
    {
      layer.Fills.Add(new LayerFillModel
      {
        Id = Guid.NewGuid().ToString("N"),
        Kind = "solid",
        Color = layer is ShapeLayer shapeLayer ? shapeLayer.Style.Fill : "#FFFFFF",
        Opacity = 1,
        Enabled = true,
      });
    }

    return layer.Fills[0];
  }

  private static LayerStrokeModel GetOrCreatePrimaryStroke(SlideLayer? layer)
  {
    if (layer == null)
      return new LayerStrokeModel { Id = "default", Enabled = true };

    layer.Strokes ??= new List<LayerStrokeModel>();
    if (layer.Strokes.Count == 0)
    {
      layer.Strokes.Add(new LayerStrokeModel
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
      });
    }

    return layer.Strokes[0];
  }

  private static LayerShadowModel GetOrCreateObjectShadow(SlideLayer layer)
  {
    List<LayerShadowModel> shadows = PresentationModelUtilities.EnsureObjectShadows(layer);
    if (shadows.Count == 0)
    {
      var created = new LayerShadowModel
      {
        Id = Guid.NewGuid().ToString("N"),
        Enabled = true,
        Color = "#000000",
        Opacity = 0.5,
        Angle = 135,
        Offset = 8,
        Radius = 8,
      };
      shadows.Insert(0, created);
    }

    layer.Shadow = shadows[0];
    return shadows[0];
  }

  private static LayerFeatherModel GetOrCreateObjectFeather(SlideLayer layer)
  {
    layer.Feather ??= new LayerFeatherModel();
    return layer.Feather;
  }

  private static void SyncShapeLegacyFill(SlideLayer layer, LayerFillModel fill)
  {
    if (layer is ShapeLayer shapeLayer)
      shapeLayer.Style.Fill = fill.Color;
  }

  private static double ResolveCornerRadius(
    LayerTransformModel? transform,
    Func<LayerTransformModel, double?> selector) =>
    transform == null ? 0 : selector(transform) ?? transform.CornerRadius ?? 0;

  private static bool LayerHasExplicitPerCornerRadii(LayerTransformModel transform) =>
    transform.CornerRadiusTopLeft.HasValue
    || transform.CornerRadiusTopRight.HasValue
    || transform.CornerRadiusBottomRight.HasValue
    || transform.CornerRadiusBottomLeft.HasValue;

  private static void EnsureIndividualCornerRadiiInitialized(LayerTransformModel transform)
  {
    double uniform = transform.CornerRadius ?? 0;
    transform.CornerRadiusTopLeft ??= uniform;
    transform.CornerRadiusTopRight ??= uniform;
    transform.CornerRadiusBottomRight ??= uniform;
    transform.CornerRadiusBottomLeft ??= uniform;
  }

  internal void SyncIndividualCornerRadiusVisibilityFromLayer()
  {
    bool show = SelectedLayer?.Transform is LayerTransformModel transform
        && LayerHasExplicitPerCornerRadii(transform);
    if (_showIndividualCornerRadiusInputs == show)
      return;

    _showIndividualCornerRadiusInputs = show;
    OnPropertyChanged(nameof(ShowIndividualCornerRadiusInputs));
  }

  private static void SyncShapeLegacyStroke(SlideLayer layer, LayerStrokeModel stroke)
  {
    if (layer is ShapeLayer shapeLayer)
      shapeLayer.Style.Stroke = stroke.Color;
  }

  private static bool IsGradientKind(string? kind) =>
    string.Equals(kind, "linearGradient", StringComparison.OrdinalIgnoreCase)
    || string.Equals(kind, "radialGradient", StringComparison.OrdinalIgnoreCase)
    || string.Equals(kind, "angleGradient", StringComparison.OrdinalIgnoreCase)
    || string.Equals(kind, "diamondGradient", StringComparison.OrdinalIgnoreCase);

  private static string NormalizeFillKind(string? value)
  {
    if (string.IsNullOrWhiteSpace(value))
      return "solid";

    return value.Trim().ToLowerInvariant() switch
    {
      "lineargradient" or "linear-gradient" => "linearGradient",
      "radialgradient" or "radial-gradient" => "radialGradient",
      "anglegradient" or "angle-gradient" => "angleGradient",
      "diamondgradient" or "diamond-gradient" or "diamond" => "diamondGradient",
      "image" => "image",
      "video" => "video",
      "liveinput" or "live-input" => "liveInput",
      "web" => "web",
      "objectref" or "object-ref" => "objectRef",
      "backgroundblur" or "background-blur" => "backgroundBlur",
      "backgroundinvert" or "background-invert" => "backgroundInvert",
      _ => "solid",
    };
  }

  private static string NormalizeStrokePaintKind(string? value) =>
    IsGradientKind(NormalizeFillKind(value)) ? NormalizeFillKind(value) : "solid";

  private static void EnsureGradient(FillGradientModel gradient, string fallbackColor)
  {
    gradient.Angle ??= 90;
    if (gradient.Stops.Count > 0)
      return;

    string start = string.IsNullOrWhiteSpace(fallbackColor) ? "#FFFFFF" : fallbackColor;
    gradient.Stops.Add(new GradientStop { Color = start, Position = 0, Opacity = 1 });
    gradient.Stops.Add(new GradientStop { Color = "#000000", Position = 100, Opacity = 1 });
  }

  private static GradientStop CreateGradientStop(string fallbackColor, IReadOnlyList<GradientStop> stops)
  {
    double position = stops.Count == 0 ? 50 : Math.Min(100, stops[^1].Position + 25);
    return new GradientStop
    {
      Color = string.IsNullOrWhiteSpace(fallbackColor) ? "#FFFFFF" : fallbackColor,
      Position = position,
      Opacity = 1,
    };
  }

  private static int ClampStopIndex(int index, FillGradientModel? gradient)
  {
    int count = gradient?.Stops.Count ?? 0;
    if (count <= 0)
      return 0;

    return Math.Clamp(index, 0, count - 1);
  }

  private static string? ResolvePaintColor(string? kind, FillGradientModel? gradient, int stopIndex)
  {
    if (!IsGradientKind(kind) || gradient?.Stops.Count is not > 0)
      return null;

    int index = ClampStopIndex(stopIndex, gradient);
    return gradient.Stops[index].Color;
  }

  private void NotifyInspectorPaintState()
  {
    RefreshInspectorPaintRows();
    OnPropertyChanged(nameof(ShowShapePaintSections));
    OnPropertyChanged(nameof(ShowTextPaintSections));
    OnPropertyChanged(nameof(ShowShapeRoundnessField));
    OnPropertyChanged(nameof(ShowShapeStarFields));
    OnPropertyChanged(nameof(ShowShapePolygonFields));
    OnPropertyChanged(nameof(ShowShapeArrowFields));
    OnPropertyChanged(nameof(SelectedShapeRoundness));
    OnPropertyChanged(nameof(SelectedShapePointCount));
    OnPropertyChanged(nameof(SelectedShapeInnerRadius));
    OnPropertyChanged(nameof(SelectedShapeSideCount));
    OnPropertyChanged(nameof(SelectedArrowStartStyle));
    OnPropertyChanged(nameof(SelectedArrowEndStyle));
    OnPropertyChanged(nameof(SelectedFillKind));
    OnPropertyChanged(nameof(SelectedFillGradientStopIndex));
    OnPropertyChanged(nameof(SelectedFillGradientStops));
    OnPropertyChanged(nameof(SelectedFillGradientAngle));
    OnPropertyChanged(nameof(SelectedFillImageLabel));
    OnPropertyChanged(nameof(HasPrimaryFill));
    OnPropertyChanged(nameof(SelectedFillEnabled));
    OnPropertyChanged(nameof(SelectedObjectFillColor));
    OnPropertyChanged(nameof(SelectedFillOpacity));
    OnPropertyChanged(nameof(HasPrimaryStroke));
    OnPropertyChanged(nameof(SelectedStrokeEnabled));
    OnPropertyChanged(nameof(SelectedStrokeKind));
    OnPropertyChanged(nameof(SelectedStrokeGradientStopIndex));
    OnPropertyChanged(nameof(SelectedStrokeGradientStops));
    OnPropertyChanged(nameof(SelectedStrokeGradientAngle));
    OnPropertyChanged(nameof(SelectedObjectStrokeColor));
    OnPropertyChanged(nameof(SelectedStrokeWidth));
    OnPropertyChanged(nameof(SelectedStrokeOpacity));
    OnPropertyChanged(nameof(SelectedStrokeStyle));
    OnPropertyChanged(nameof(SelectedStrokePosition));
    OnPropertyChanged(nameof(SelectedObjectShadowEnabled));
    OnPropertyChanged(nameof(SelectedObjectShadowColor));
    OnPropertyChanged(nameof(SelectedObjectShadowOpacity));
    OnPropertyChanged(nameof(SelectedObjectShadowAngle));
    OnPropertyChanged(nameof(SelectedObjectShadowOffset));
    OnPropertyChanged(nameof(SelectedObjectShadowRadius));
    OnPropertyChanged(nameof(SelectedObjectFeatherEnabled));
    OnPropertyChanged(nameof(SelectedObjectFeatherRadius));
    OnPropertyChanged(nameof(SelectedObjectFeatherStyle));
    OnPropertyChanged(nameof(SelectedBlendMode));
    OnPropertyChanged(nameof(ShowIndividualCornerRadiusInputs));
    OnPropertyChanged(nameof(SelectedLayerCornerRadius));
    OnPropertyChanged(nameof(SelectedLayerCornerRadiusTopLeft));
    OnPropertyChanged(nameof(SelectedLayerCornerRadiusTopRight));
    OnPropertyChanged(nameof(SelectedLayerCornerRadiusBottomRight));
    OnPropertyChanged(nameof(SelectedLayerCornerRadiusBottomLeft));
    OnPropertyChanged(nameof(SelectedLayerFlipX));
    OnPropertyChanged(nameof(SelectedLayerFlipY));
    OnPropertyChanged(nameof(SelectedLayerLocked));
    OnPropertyChanged(nameof(SelectedLayerEditorHidden));
    OnPropertyChanged(nameof(SelectedLayerAudienceVisible));
    OnPropertyChanged(nameof(SelectedTextFit));
    OnPropertyChanged(nameof(SelectedTextPadding));
    OnPropertyChanged(nameof(SelectedLineFillMaskEnabled));
    OnPropertyChanged(nameof(SelectedLineFillMaskOffsetX));
    OnPropertyChanged(nameof(SelectedLineFillMaskOffsetY));
    OnPropertyChanged(nameof(SelectedLineFillMaskStyle));
    OnPropertyChanged(nameof(SelectedThemeTextBindingRole));
    OnPropertyChanged(nameof(SelectedThemeTextBindingTextBlockId));
    OnPropertyChanged(nameof(SelectedThemeTextBindingPlaceholder));
    OnPropertyChanged(nameof(SelectedRuntimeTextBindingKind));
    OnPropertyChanged(nameof(SelectedRuntimeTextBindingProviderId));
    OnPropertyChanged(nameof(SelectedRuntimeTextBindingFormat));
    OnPropertyChanged(nameof(SelectedRuntimeTextBindingFallback));
    OnPropertyChanged(nameof(SelectedTextOutlineEnabled));
    OnPropertyChanged(nameof(SelectedTextOutlineColor));
    OnPropertyChanged(nameof(SelectedTextOutlineWidth));
    OnPropertyChanged(nameof(SelectedTextShadowEnabled));
    OnPropertyChanged(nameof(SelectedTextShadowColor));
    OnPropertyChanged(nameof(SelectedTextShadowOffsetX));
    OnPropertyChanged(nameof(SelectedTextShadowOffsetY));
    OnPropertyChanged(nameof(SelectedTextShadowBlur));
  }
}
