using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Editor;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel
{
    private EditorViewportLayout? _viewportLayout;
    private double _lastViewportWidth;
    private double _lastViewportHeight;
    private double _slideWidth = 1920;
    private double _slideHeight = 1080;
    private bool _showGrid;
    private bool _showRulers = true;
    private bool _showGuidelines;
    private bool _showCheckerboard = true;
    private bool _snapToGrid;
    private bool _snapToObjects = true;
    private bool _showDistanceMarkers = true;
    private int _gridSize = 8;
    private bool _showSlideNotesDrawer;
    private bool _viewportInitialized;
    private bool _followFitZoom = true;
    private double _lastFitZoomPercent = 100;
    private double _viewportContentInset;
    private double _viewOffsetX;
    private double _viewOffsetY;
    private bool _isSpacePanActive;
    private bool _isCanvasPanDragging;
    private bool _lockAspectRatio;
    private bool _canvasTextBoxPreview;
    private bool _canvasTextBoxSizingDirty;
    private double _canvasTextBoxX;
    private double _canvasTextBoxY;
    private double _canvasTextBoxWidth;
    private double _canvasTextBoxHeight;
    private TextBoxSizing _canvasTextBoxSizing = TextBoxSizing.AutoHeight;

    /// <summary>Measures a text block so inspector and resize commits can hug the box (AUTH-086).</summary>
    public Func<TextLayer, string, TextBoxSizing, TextBoxSizingPolicy.FittedBox?>? MeasureTextBox { get; set; }

    /// <summary>Reapplies the open canvas text editor after a live box change.</summary>
    public Action? RefitCanvasTextEditor { get; set; }

    /// <summary>Set while a text-box preview notifies inspector fields, so the editor does not re-enter.</summary>
    public bool SuppressCanvasTextEditorSync { get; private set; }

    private EditorTransformHandle _activeTransformHandle;
    private double _transformStartX;
    private double _transformStartY;
    private double _transformStartWidth;
    private double _transformStartHeight;
    private double _transformStartRotation;
    private double _transformPreviewX;
    private double _transformPreviewY;
    private double _transformPreviewWidth;
    private double _transformPreviewHeight;
    private double _transformPreviewRotation;
    private readonly List<EditorSnapGuideSegment> _activeSnapGuideSegments = new();
    private readonly List<EditorDistanceMarker> _activeDistanceMarkers = new();
    private EditorRulerHighlights _rulerHighlights = new();
    private readonly Dictionary<string, (double X, double Y)> _multiMoveStart = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GeometryPreviewSnapshot> _geometryPreviewStart =
        new(StringComparer.OrdinalIgnoreCase);
    private string[] _interactiveGeometryLayerIds = [];
    private bool _interactiveGeometryPreview;
    private bool _keepSelectionOutlineDuringResize;
    private bool _interactivePreviewMutated;
    private bool _previewPumpActive;
    private bool _previewMetricsDirty;
    private readonly EditorLivePropertySession _liveProperties = new();
    private readonly List<LayerBounds> _cachedSnapPeers = new();
    private readonly List<(bool IsHorizontal, double Position)> _cachedSnapGuides = new();
    private int _canvasSceneRevision;
    private const double HandleHitRadiusDip = 8;
    private const double RotationZoneOuterDip = 28;
    private bool _transformFromRotationZone;
    private LayerBounds? _transformUnionStart;
    private readonly Dictionary<string, EditorLayerTransform> _transformStartStates =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Incremented when live slide geometry changes without swapping the slide instance.</summary>
    public int CanvasSceneRevision => _canvasSceneRevision;

    /// <summary>True while canvas or inspector live layer-property preview is active (REQ-EDT-026).</summary>
    public bool IsInteractiveGeometryPreview => _interactiveGeometryPreview;

    /// <summary>Raised once per display frame while live layer-property values changed (geometry or paint).</summary>
    public event EventHandler? LiveGeometryPreviewFrame;

    /// <summary>Layer ids in the current interactive geometry preview.</summary>
    public IReadOnlyList<string> InteractiveGeometryLayerIds => _interactiveGeometryLayerIds;

    public bool ShowGrid
    {
        get => _showGrid;
        set
        {
            if (SetProperty(ref _showGrid, value))
                PersistCanvasSettings();
        }
    }

    public bool ShowRulers
    {
        get => _showRulers;
        set
        {
            if (SetProperty(ref _showRulers, value))
                PersistCanvasSettings();
        }
    }

    public bool ShowGuidelines
    {
        get => _showGuidelines;
        set
        {
            if (SetProperty(ref _showGuidelines, value))
                PersistCanvasSettings();
        }
    }

    public bool ShowCheckerboard
    {
        get => _showCheckerboard;
        set
        {
            if (SetProperty(ref _showCheckerboard, value))
                PersistCanvasSettings();
        }
    }

    public bool SnapToGrid
    {
        get => _snapToGrid;
        set
        {
            if (SetProperty(ref _snapToGrid, value))
                PersistCanvasSettings();
        }
    }

    public bool SnapToObjects
    {
        get => _snapToObjects;
        set
        {
            if (SetProperty(ref _snapToObjects, value))
                PersistCanvasSettings();
        }
    }

    public bool ShowDistanceMarkers
    {
        get => _showDistanceMarkers;
        set
        {
            if (SetProperty(ref _showDistanceMarkers, value))
                PersistCanvasSettings();
        }
    }

    public int GridSize
    {
        get => _gridSize;
        set
        {
            if (SetProperty(ref _gridSize, Math.Max(1, value)))
                PersistCanvasSettings();
        }
    }

    public bool ShowSlideNotesDrawer
    {
        get => _showSlideNotesDrawer;
        set => SetProperty(ref _showSlideNotesDrawer, value);
    }

    public double ViewOffsetX
    {
        get => _viewOffsetX;
        set => SetProperty(ref _viewOffsetX, value);
    }

    public double ViewOffsetY
    {
        get => _viewOffsetY;
        set => SetProperty(ref _viewOffsetY, value);
    }

    public bool IsSpacePanActive
    {
        get => _isSpacePanActive;
        set => SetProperty(ref _isSpacePanActive, value);
    }

    /// <summary>True while space/middle-button pan drag is updating the pasteboard scroll offsets.</summary>
    public bool IsCanvasPanDragging
    {
        get => _isCanvasPanDragging;
        set => _isCanvasPanDragging = value;
    }

    public bool LockAspectRatio
    {
        get => _lockAspectRatio;
        set => SetProperty(ref _lockAspectRatio, value);
    }

    public bool HasViewportBeenInitialized => _viewportInitialized;

    public double ViewportContentInset
    {
        get => _viewportContentInset;
        set => SetProperty(ref _viewportContentInset, value);
    }

    public double FitZoomPercent => _lastFitZoomPercent;

    public bool HasCanvasLayerSelection => _editorSession.SelectedLayerIds.Count > 0;

    private void NotifyZoomPickerChanged()
    {
        OnPropertyChanged(nameof(ZoomPercentLabel));
        OnPropertyChanged(nameof(ZoomPickerLabel));
        OnPropertyChanged(nameof(FollowFitZoom));
    }

    private void SetFollowFitZoom(bool followFitZoom)
    {
        if (_followFitZoom == followFitZoom)
            return;

        _followFitZoom = followFitZoom;
        NotifyZoomPickerChanged();
    }

    public void ToggleFitZoomMode(double viewportWidth, double viewportHeight)
    {
        if (_followFitZoom)
        {
            SetFollowFitZoom(false);
            return;
        }

        FitZoomToViewport(viewportWidth, viewportHeight);
    }

    public void SetZoomToPreset(double viewportWidth, double viewportHeight, double zoomPercent)
    {
        if (Project?.Manifest.SlideSize is not { Width: > 0, Height: > 0 } slideSize)
            return;

        viewportWidth = Math.Max(1, ResolveViewportWidth(viewportWidth));
        viewportHeight = Math.Max(1, ResolveViewportHeight(viewportHeight));
        (double offsetX, double offsetY) = _viewportService.FitSlide(
            viewportWidth,
            viewportHeight,
            slideSize.Width,
            slideSize.Height,
            zoomPercent);
        ApplyZoomResult(viewportWidth, viewportHeight, slideSize.Width, slideSize.Height, zoomPercent, offsetX, offsetY);
        SetFollowFitZoom(false);
    }

    private double ResolveViewportWidth(double viewportWidth) =>
        viewportWidth > 0 ? viewportWidth : _viewportLayout?.ViewportWidth ?? _lastViewportWidth;

    private double ResolveViewportHeight(double viewportHeight) =>
        viewportHeight > 0 ? viewportHeight : _viewportLayout?.ViewportHeight ?? _lastViewportHeight;

    internal static bool TryParseZoomPresetPercent(object? parameter, out double zoomPercent)
    {
        switch (parameter)
        {
            case double value:
                zoomPercent = value;
                return true;
            case int value:
                zoomPercent = value;
                return true;
            case string text when double.TryParse(text, out double parsed):
                zoomPercent = parsed;
                return true;
            default:
                zoomPercent = 0;
                return false;
        }
    }

    public EditorRulerHighlights RulerHighlights => _rulerHighlights;

    public IReadOnlyList<EditorSnapGuideSegment> ActiveSnapGuideSegments => _activeSnapGuideSegments;

    public IReadOnlyList<EditorDistanceMarker> ActiveDistanceMarkers => _activeDistanceMarkers;

    public bool HasMultipleLayerSelection => _editorSession.SelectedLayerIds.Count > 1;

    public bool IsAdornerVisible =>
        ArtboardScale > 0
        && (_editorSession.SelectedLayerIds.Count > 0 || SelectedLayer != null || HoveredLayerId != null);

    public bool IsAdornerChromeVisible =>
        IsAdornerVisible && (!_interactiveGeometryPreview || _keepSelectionOutlineDuringResize);

    /// <summary>Selection bounds left edge in artboard-local screen DIPs (presentation × zoom).</summary>
    public double AdornerLeft { get; private set; }

    /// <summary>Selection bounds top edge in artboard-local screen DIPs.</summary>
    public double AdornerTop { get; private set; }

    public double AdornerWidth { get; private set; }

    public double AdornerHeight { get; private set; }

    public string AdornerSizeLabel
    {
        get
        {
            if (!IsAdornerVisible)
                return string.Empty;

            LayerBounds? union = TryGetSelectedLayersUnionBounds();
            if (union == null)
                return string.Empty;

            if (HasMultipleLayerSelection)
                return $"{union.Width:F0} × {union.Height:F0}";

            return $"{SelectedLayerWidth:F0} × {SelectedLayerHeight:F0}";
        }
    }

    /// <summary>Active selection handle layout in artboard-local DIPs.</summary>
    public EditorHandleLayout? SelectionHandleLayout { get; private set; }

    /// <summary>Per-object oriented outlines for the current selection (artboard-local).</summary>
    public IReadOnlyList<(string Id, OrientedBox Obb)> SelectionPerObjectOutlines { get; private set; } =
        Array.Empty<(string, OrientedBox)>();

    /// <summary>Layer id currently hovered on canvas, if any.</summary>
    public string? HoveredLayerId { get; private set; }

    /// <summary>Hover outline in artboard-local DIPs (non-text objects). Null when text underlines are used.</summary>
    public OrientedBox? HoveredLayerOutline { get; private set; }

    /// <summary>Hover underlines at each text-line baseline in artboard-local DIPs (text objects).</summary>
    public IReadOnlyList<EditorHoverUnderline> HoveredTextUnderlines { get; private set; } =
        Array.Empty<EditorHoverUnderline>();

    /// <summary>True when a selection exists but every selected layer is locked.</summary>
    public bool SelectionHandlesDisabled { get; private set; }

    /// <summary>True while a text layer is being edited inside its canvas box (AUTH-085).</summary>
    public bool IsCanvasTextEditing { get; private set; }

    /// <summary>Layer whose glyphs are hidden on the editor raster during canvas text edit.</summary>
    public string? CanvasTextEditingLayerId { get; private set; }

    /// <summary>Slide that owns <see cref="CanvasTextEditingLayerId"/>.</summary>
    public string? CanvasTextEditingSlideId { get; private set; }

    /// <summary>Content-viewport point of the double-click that opened text edit, for caret placement.</summary>
    public (double X, double Y) CanvasTextEditPointer { get; private set; }

    /// <summary>Bumped when selection/hover chrome should redraw. Host listens to this instead of each metric.</summary>
    public int AdornerRevision { get; private set; }

    /// <summary>True when the active transform began in an Alt corner rotation zone.</summary>
    public bool TransformFromRotationZone => _transformFromRotationZone;

    public void ResetCanvasViewportForProject()
    {
        _viewportInitialized = false;
        SetFollowFitZoom(true);
    }

    public double ArtboardScale => _viewportLayout?.ArtboardScale ?? 0;

    /// <summary>On-screen artboard width in DIPs (slide × zoom). Bound to the canvas so zoom cannot be replaced by Uniform-fit-to-viewport.</summary>
    public double ArtboardLayoutWidth => _viewportLayout?.ArtboardScreenWidth ?? 0;

    /// <summary>On-screen artboard height in DIPs (slide × zoom).</summary>
    public double ArtboardLayoutHeight => _viewportLayout?.ArtboardScreenHeight ?? 0;

    /// <summary>
    /// Height in DIPs that Fit zoom keeps free above and below the slide. The add-object bar floats over the
    /// viewport, so this keeps a centered slide clear of the bar.
    /// </summary>
    public double ViewportFitVerticalReserve { get; set; }

    private double ComputeFitZoom(double viewportWidth, double viewportHeight, double slideWidth, double slideHeight) =>
        _viewportService.ComputeFitZoomPercent(
            viewportWidth,
            Math.Max(1, viewportHeight - (2 * ViewportFitVerticalReserve)),
            slideWidth,
            slideHeight);

    public void InitializeViewportFit(double viewportWidth, double viewportHeight)
    {
        if (_viewportInitialized || viewportWidth < 1 || viewportHeight < 1)
            return;

        if (Project?.Manifest.SlideSize is not { Width: > 0, Height: > 0 })
            return;

        FitZoomToViewport(viewportWidth, viewportHeight);
        _viewportInitialized = true;
    }

    public void FitZoomToViewport(double viewportWidth, double viewportHeight)
    {
        if (Project?.Manifest.SlideSize is not { Width: > 0, Height: > 0 } slideSize)
            return;

        viewportWidth = Math.Max(1, viewportWidth);
        viewportHeight = Math.Max(1, viewportHeight);
        double fitZoom = ComputeFitZoom(viewportWidth, viewportHeight, slideSize.Width, slideSize.Height);
        (double offsetX, double offsetY) = _viewportService.FitSlide(
            viewportWidth,
            viewportHeight,
            slideSize.Width,
            slideSize.Height,
            fitZoom);
        ZoomPercent = fitZoom;
        ViewOffsetX = offsetX;
        ViewOffsetY = offsetY;
        _lastFitZoomPercent = fitZoom;
        SetFollowFitZoom(true);
        _viewportInitialized = true;
    }

    public void OnViewportSizeChanged(double viewportWidth, double viewportHeight)
    {
        if (Project?.Manifest.SlideSize is not { Width: > 0, Height: > 0 } slideSize)
            return;

        viewportWidth = Math.Max(1, viewportWidth);
        viewportHeight = Math.Max(1, viewportHeight);
        double newFitZoom = ComputeFitZoom(
            viewportWidth,
            viewportHeight,
            slideSize.Width,
            slideSize.Height);

        if (!_viewportInitialized)
        {
            FitZoomToViewport(viewportWidth, viewportHeight);
            return;
        }

        if (_followFitZoom || Math.Abs(ZoomPercent - _lastFitZoomPercent) < 0.5)
        {
            FitZoomToViewport(viewportWidth, viewportHeight);
            return;
        }

        if (ZoomPercent <= newFitZoom + 0.01)
        {
            (double offsetX, double offsetY) = _viewportService.FitSlide(
                viewportWidth,
                viewportHeight,
                slideSize.Width,
                slideSize.Height,
                ZoomPercent);
            ViewOffsetX = offsetX;
            ViewOffsetY = offsetY;
        }
        else
        {
            var layout = _viewportService.CreateLayout(
                viewportWidth,
                viewportHeight,
                slideSize.Width,
                slideSize.Height,
                ZoomPercent,
                ViewOffsetX,
                ViewOffsetY);
            ViewOffsetX = layout.ViewOffsetX;
            ViewOffsetY = layout.ViewOffsetY;
        }

        _lastFitZoomPercent = newFitZoom;
    }

    public void ApplyViewportLayout(EditorViewportLayout layout, bool refreshRulerHighlights = true)
    {
        StoreViewportLayoutQuiet(layout);
        RefreshAdornerLayout(refreshRulerHighlights);
    }

    /// <summary>
    /// Updates cached viewport layout without adorner/ruler property churn (used during live pan).
    /// </summary>
    public void StoreViewportLayoutQuiet(EditorViewportLayout layout)
    {
        _viewportLayout = layout;
        _lastViewportWidth = layout.ViewportWidth;
        _lastViewportHeight = layout.ViewportHeight;
        _slideWidth = layout.SlideWidth;
        _slideHeight = layout.SlideHeight;
        OnPropertyChanged(nameof(ArtboardLayoutWidth));
        OnPropertyChanged(nameof(ArtboardLayoutHeight));
        OnPropertyChanged(nameof(ArtboardScale));
    }

    public void SetViewOffsetsQuiet(double offsetX, double offsetY)
    {
        _viewOffsetX = offsetX;
        _viewOffsetY = offsetY;
    }

    public void LoadCanvasSettings()
    {
        var editor = _settings.Settings.Editor;
        _showGrid = editor.ShowGrid;
        _snapToGrid = editor.SnapToGrid;
        _gridSize = Math.Max(1, editor.GridSize);
        _showRulers = editor.ShowRulers;
        _showGuidelines = editor.ShowGuidelines;
        _showCheckerboard = editor.ShowCheckerboard;
        _snapToObjects = editor.SnapToObjects;
        _showDistanceMarkers = editor.ShowDistanceMarkers;
        if (editor.LastZoomPercent > 0)
            ZoomPercent = editor.LastZoomPercent;
        OnPropertyChanged(nameof(ShowGrid));
        OnPropertyChanged(nameof(SnapToGrid));
        OnPropertyChanged(nameof(GridSize));
        OnPropertyChanged(nameof(ShowRulers));
        OnPropertyChanged(nameof(ShowGuidelines));
        OnPropertyChanged(nameof(ShowCheckerboard));
        OnPropertyChanged(nameof(SnapToObjects));
        OnPropertyChanged(nameof(ShowDistanceMarkers));
    }

    private void PersistCanvasSettings()
    {
        var editor = _settings.Settings.Editor;
        editor.ShowGrid = ShowGrid;
        editor.SnapToGrid = SnapToGrid;
        editor.GridSize = GridSize;
        editor.ShowRulers = ShowRulers;
        editor.ShowGuidelines = ShowGuidelines;
        editor.ShowCheckerboard = ShowCheckerboard;
        editor.SnapToObjects = SnapToObjects;
        editor.ShowDistanceMarkers = ShowDistanceMarkers;
        editor.LastZoomPercent = ZoomPercent;
        _ = _settings.SaveAsync();
    }

    public void ResetZoom(double viewportWidth, double viewportHeight)
    {
        if (Project?.Manifest.SlideSize is not { Width: > 0, Height: > 0 } slideSize)
            return;

        viewportWidth = Math.Max(1, viewportWidth);
        viewportHeight = Math.Max(1, viewportHeight);
        (double offsetX, double offsetY) = _viewportService.FitSlide(
            viewportWidth,
            viewportHeight,
            slideSize.Width,
            slideSize.Height,
            zoomPercent: 100);
        ZoomPercent = 100;
        ViewOffsetX = offsetX;
        ViewOffsetY = offsetY;
        SetFollowFitZoom(false);
    }

    public void ZoomIn(double viewportWidth, double viewportHeight) =>
        ZoomAtViewportPointWithMultiplier(viewportWidth, viewportHeight, viewportWidth / 2, viewportHeight / 2, 1.1);

    public void ZoomOut(double viewportWidth, double viewportHeight) =>
        ZoomAtViewportPointWithMultiplier(viewportWidth, viewportHeight, viewportWidth / 2, viewportHeight / 2, 1 / 1.1);

    public void ZoomAtViewportPoint(double viewportWidth, double viewportHeight, double viewportX, double viewportY, double deltaPercent)
    {
        if (Project?.Manifest.SlideSize is not { Width: > 0, Height: > 0 } slideSize)
            return;

        viewportWidth = Math.Max(1, viewportWidth);
        viewportHeight = Math.Max(1, viewportHeight);
        (double offsetX, double offsetY, double zoomPercent) = _viewportService.ZoomAtPoint(
            viewportWidth,
            viewportHeight,
            slideSize.Width,
            slideSize.Height,
            ZoomPercent,
            ViewOffsetX,
            ViewOffsetY,
            viewportX,
            viewportY,
            deltaPercent);
        ApplyZoomResult(viewportWidth, viewportHeight, slideSize.Width, slideSize.Height, zoomPercent, offsetX, offsetY);
    }

    public void ZoomAtViewportPointWithMultiplier(
        double viewportWidth,
        double viewportHeight,
        double viewportX,
        double viewportY,
        double zoomMultiplier)
    {
        if (Project?.Manifest.SlideSize is not { Width: > 0, Height: > 0 } slideSize)
            return;

        viewportWidth = Math.Max(1, viewportWidth);
        viewportHeight = Math.Max(1, viewportHeight);
        (double offsetX, double offsetY, double zoomPercent) = _viewportService.ZoomAtPointWithMultiplier(
            viewportWidth,
            viewportHeight,
            slideSize.Width,
            slideSize.Height,
            ZoomPercent,
            ViewOffsetX,
            ViewOffsetY,
            viewportX,
            viewportY,
            zoomMultiplier);
        ApplyZoomResult(viewportWidth, viewportHeight, slideSize.Width, slideSize.Height, zoomPercent, offsetX, offsetY);
    }

    private void ApplyZoomResult(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double zoomPercent,
        double offsetX,
        double offsetY)
    {
        double fitZoom = ComputeFitZoom(viewportWidth, viewportHeight, slideWidth, slideHeight);
        ZoomPercent = zoomPercent;
        var layout = _viewportService.CreateLayout(
            viewportWidth,
            viewportHeight,
            slideWidth,
            slideHeight,
            zoomPercent,
            offsetX,
            offsetY);
        ViewOffsetX = layout.ViewOffsetX;
        ViewOffsetY = layout.ViewOffsetY;
        _lastFitZoomPercent = fitZoom;
        SetFollowFitZoom(Math.Abs(zoomPercent - fitZoom) < 0.5);
    }

    public void PanByViewportDelta(double deltaViewportX, double deltaViewportY, double viewportWidth, double viewportHeight)
    {
        if (Project?.Manifest.SlideSize is not { Width: > 0, Height: > 0 } slideSize)
            return;

        viewportWidth = Math.Max(1, viewportWidth);
        viewportHeight = Math.Max(1, viewportHeight);
        (double offsetX, double offsetY) = _viewportService.Pan(
            ViewOffsetX,
            ViewOffsetY,
            ZoomPercent / 100.0,
            deltaViewportX,
            deltaViewportY);

        var layout = _viewportService.CreateLayout(
            viewportWidth,
            viewportHeight,
            slideSize.Width,
            slideSize.Height,
            ZoomPercent,
            offsetX,
            offsetY);
        SetViewOffsetsQuiet(layout.ViewOffsetX, layout.ViewOffsetY);
        SetFollowFitZoom(false);
    }

    public void ApplyDragPan(double offsetX, double offsetY, double viewportWidth, double viewportHeight)
    {
        if (Project?.Manifest.SlideSize is not { Width: > 0, Height: > 0 } slideSize)
            return;

        viewportWidth = Math.Max(1, viewportWidth);
        viewportHeight = Math.Max(1, viewportHeight);
        var layout = _viewportService.CreateLayout(
            viewportWidth,
            viewportHeight,
            slideSize.Width,
            slideSize.Height,
            ZoomPercent,
            offsetX,
            offsetY);
        SetViewOffsetsQuiet(layout.ViewOffsetX, layout.ViewOffsetY);
        SetFollowFitZoom(false);
    }

    private void RefreshRulerHighlights()
    {
        LayerBounds? union = TryGetSelectedLayersUnionBounds();
        _rulerHighlights = _canvasGeometry.ComputeRulerHighlights(
            union,
            _slideWidth,
            _slideHeight);
        OnPropertyChanged(nameof(RulerHighlights));
    }

    private LayerBounds? TryGetSelectedLayersUnionBounds()
    {
        if (_editorSession.SelectedLayerIds.Count == 0 || SelectedSlide == null)
            return null;

        var bounds = _editorSession.SelectedLayerIds
            .Select(id => SelectedSlide.Layers.FirstOrDefault(layer => string.Equals(layer.Id, id, StringComparison.OrdinalIgnoreCase)))
            .Where(layer => layer?.Transform != null)
            .Select(layer =>
            {
                LayerTransformModel transform = TransformForSelection(layer!);
                return _canvasGeometry.GetLayerBounds(
                    transform.X,
                    transform.Y,
                    transform.Width,
                    transform.Height,
                    transform.Rotation);
            })
            .ToList();

        return bounds.Count == 0 ? null : _canvasGeometry.GetUnionBounds(bounds);
    }

    public void NudgeSelection(double deltaX, double deltaY)
    {
        if (!HasCanvasLayerSelection || SelectedSlide == null)
            return;

        CommitSlideMutation(slide =>
        {
            foreach (string layerId in _editorSession.SelectedLayerIds)
            {
                SlideLayer? layer = slide.Layers.FirstOrDefault(candidate =>
                    string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
                if (layer?.Transform is not LayerTransformModel transform || layer.Locked)
                    continue;

                var nudged = _canvasGeometry.NudgeBounds(
                    new LayerBounds { X = transform.X, Y = transform.Y, Width = transform.Width, Height = transform.Height },
                    deltaX,
                    deltaY);
                transform.X = EditorNumericPrecision.RoundPresentationPixel(Snap(nudged.X));
                transform.Y = EditorNumericPrecision.RoundPresentationPixel(Snap(nudged.Y));
            }
        });
        RefreshAdornerLayout();
    }

    public void KeyboardResizeSelection(EditorTransformHandle handle, double deltaPresentation)
    {
        if (!HasCanvasLayerSelection || SelectedSlide == null || SelectionHandlesDisabled)
            return;

        CommitSlideMutation(slide =>
        {
            foreach (string layerId in _editorSession.SelectedLayerIds)
            {
                SlideLayer? layer = slide.Layers.FirstOrDefault(candidate =>
                    string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
                if (layer?.Transform is not LayerTransformModel transform || layer.Locked)
                    continue;

                EditorLayerTransform start = ToEditor(transform);
                EditorLayerTransform resized = _canvasGeometry.ApplyOrientedResize(
                    start,
                    handle,
                    handle == EditorTransformHandle.Bottom ? 0 : deltaPresentation,
                    handle == EditorTransformHandle.Bottom ? deltaPresentation : 0,
                    maintainAspect: false,
                    fromCenter: false);
                ApplyEditor(transform, resized);
            }
        });
        RefreshAdornerLayout();
    }

    public (double PresentationX, double PresentationY) ViewportPointToPresentation(double viewportX, double viewportY)
    {
        if (_viewportLayout == null)
            return (0, 0);

        return _canvasGeometry.ViewportToPresentation(viewportX, viewportY, _viewportLayout.ToTransform());
    }

    /// <summary>Maps an input-layer point (content viewport origin) to presentation coordinates.</summary>
    public (double PresentationX, double PresentationY) ViewportHostPointToPresentation(double hostX, double hostY) =>
        ViewportPointToPresentation(hostX, hostY);

    /// <summary>Maps a content-viewport point to artboard-local screen DIPs.</summary>
    public (double X, double Y) ViewportHostPointToArtboardLocal(double hostX, double hostY)
    {
        (double presentationX, double presentationY) = ViewportHostPointToPresentation(hostX, hostY);
        return (presentationX * ArtboardScale, presentationY * ArtboardScale);
    }

    /// <summary>Hit-tests selection chrome at a content-viewport point.</summary>
    public EditorTransformHandle HitTestCanvasChrome(double viewportX, double viewportY, bool altHeld)
    {
        if (SelectionHandleLayout == null || SelectionHandlesDisabled)
            return EditorTransformHandle.None;

        (double artboardX, double artboardY) = ViewportHostPointToArtboardLocal(viewportX, viewportY);
        return _canvasGeometry.HitTestHandleLayout(
            SelectionHandleLayout,
            artboardX,
            artboardY,
            HandleHitRadiusDip,
            altHeld,
            RotationZoneOuterDip,
            HasMultipleLayerSelection);
    }

    /// <summary>Returns true when the viewport point hits a currently selected unlocked layer body.</summary>
    public bool TryHitSelectedLayerAtViewport(double viewportX, double viewportY)
    {
        if (!HasCanvasLayerSelection || SelectedSlide == null || SelectionHandlesDisabled)
            return false;

        (double px, double py) = ViewportPointToPresentation(viewportX, viewportY);
        foreach (string layerId in _editorSession.SelectedLayerIds)
        {
            SlideLayer? layer = SelectedSlide.Layers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
            if (layer == null || layer.Locked || !layer.Visible || layer.EditorHidden)
                continue;

            if (_canvasGeometry.HitTestOrientedLayer(ToEditor(layer.Transform), px, py))
                return true;
        }

        return false;
    }

    public void HandleCanvasPointer(double viewportX, double viewportY, bool shiftKey, string? skipLayerId = null)
    {
        if (SelectedSlide == null)
            return;

        (double px, double py) = ViewportPointToPresentation(viewportX, viewportY);
        SlideLayer? hit = HitTestLayer(px, py, skipLayerId);
        if (hit == null)
        {
            ClearLayerSelection();
            return;
        }

        if (shiftKey && SelectedLayer != null && !string.Equals(SelectedLayer.Id, hit.Id, StringComparison.OrdinalIgnoreCase))
        {
            var ids = CaptureSelectedLayerIds();
            if (!ids.Contains(hit.Id, StringComparer.OrdinalIgnoreCase))
                ids.Add(hit.Id);
            ApplyLayerSelection(ids, hit.Id);
            SyncLayerTreeSelection();
            RefreshAdornerLayout();
            return;
        }

        SelectLayerById(hit.Id);
        RefreshAdornerLayout();
    }

    /// <summary>
    /// Selects a text layer and starts in-place content editing. Returns false when the point
    /// is not an editable text layer.
    /// </summary>
    public bool TryBeginCanvasTextEdit(double viewportX, double viewportY)
    {
        if (SelectedSlide == null)
            return false;

        (double px, double py) = ViewportPointToPresentation(viewportX, viewportY);
        if (HitTestLayer(px, py) is not TextLayer textLayer || !CanEditTextOnCanvas(textLayer))
            return false;

        if (IsCanvasTextEditing
            && string.Equals(CanvasTextEditingLayerId, textLayer.Id, StringComparison.OrdinalIgnoreCase)
            && string.Equals(CanvasTextEditingSlideId, SelectedSlide.Id, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        SelectLayerById(textLayer.Id);
        IsCanvasTextEditing = true;
        CanvasTextEditingLayerId = textLayer.Id;
        CanvasTextEditingSlideId = SelectedSlide.Id;
        CanvasTextEditPointer = (viewportX, viewportY);
        OnPropertyChanged(nameof(IsCanvasTextEditing));
        OnPropertyChanged(nameof(CanvasTextEditingLayerId));
        OnPropertyChanged(nameof(CanvasTextEditingSlideId));
        InvalidateCanvasScene();
        RefreshAdornerLayout();
        return true;
    }

    /// <summary>Writes the in-place string through the slide text-content path and leaves edit mode.</summary>
    public void CommitCanvasTextEdit(string text)
    {
        string? slideId = CanvasTextEditingSlideId;
        string? layerId = CanvasTextEditingLayerId;
        bool wasEditing = IsCanvasTextEditing;
        if (!wasEditing || Project == null || string.IsNullOrWhiteSpace(slideId) || string.IsNullOrWhiteSpace(layerId))
        {
            EndCanvasTextEdit();
            return;
        }

        text ??= string.Empty;
        bool preview = _canvasTextBoxPreview;
        bool sizingDirty = _canvasTextBoxSizingDirty;
        double fitX = _canvasTextBoxX;
        double fitY = _canvasTextBoxY;
        double fitWidth = _canvasTextBoxWidth;
        double fitHeight = _canvasTextBoxHeight;
        TextBoxSizing fitSizing = _canvasTextBoxSizing;
        if (SelectedSlide != null && string.Equals(SelectedSlide.Id, slideId, StringComparison.OrdinalIgnoreCase))
            CommitSlideMutation(slide => WriteTextLayerContent(slide, layerId, text, preview, sizingDirty, fitX, fitY, fitWidth, fitHeight, fitSizing));
        else
        {
            PresentationSlide? slide = Project.Slides.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, slideId, StringComparison.OrdinalIgnoreCase));
            if (slide != null && WriteTextLayerContent(slide, layerId, text, preview, sizingDirty, fitX, fitY, fitWidth, fitHeight, fitSizing))
            {
                MarkDirty("Updated slide");
                OnPropertyChanged(nameof(SelectedSlidePreview));
                InvalidateCanvasScene();
            }
        }

        EndCanvasTextEdit();
    }

    /// <summary>Resolved string shown in the canvas text editor.</summary>
    public string ReadCanvasTextEditingContent()
    {
        if (Project == null || string.IsNullOrWhiteSpace(CanvasTextEditingSlideId) || string.IsNullOrWhiteSpace(CanvasTextEditingLayerId))
            return string.Empty;

        PresentationSlide? slide = Project.Slides.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, CanvasTextEditingSlideId, StringComparison.OrdinalIgnoreCase));
        TextLayer? layer = slide?.Layers.OfType<TextLayer>().FirstOrDefault(candidate =>
            string.Equals(candidate.Id, CanvasTextEditingLayerId, StringComparison.OrdinalIgnoreCase));
        if (slide == null || layer == null)
            return string.Empty;

        return PresentationModelUtilities.ResolveTextBlock(slide, layer.TextBinding)?.Text ?? layer.Content ?? string.Empty;
    }

    private void EndCanvasTextEdit()
    {
        if (!IsCanvasTextEditing && CanvasTextEditingLayerId == null)
            return;

        IsCanvasTextEditing = false;
        CanvasTextEditingLayerId = null;
        CanvasTextEditingSlideId = null;
        ClearCanvasTextBoxPreview();
        OnPropertyChanged(nameof(IsCanvasTextEditing));
        OnPropertyChanged(nameof(CanvasTextEditingLayerId));
        OnPropertyChanged(nameof(CanvasTextEditingSlideId));
        InvalidateCanvasScene();
        RefreshAdornerLayout();
    }

    private static bool CanEditTextOnCanvas(TextLayer layer) =>
        !layer.Locked
        && layer.Visible
        && !layer.EditorHidden
        && string.IsNullOrWhiteSpace(layer.RuntimeTextBinding?.ProviderId);

    private static bool WriteTextLayerContent(
        PresentationSlide slide,
        string layerId,
        string text,
        bool preview,
        bool sizingDirty,
        double fitX,
        double fitY,
        double fitWidth,
        double fitHeight,
        TextBoxSizing fitSizing)
    {
        TextLayer? layer = slide.Layers.OfType<TextLayer>().FirstOrDefault(candidate =>
            string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
        if (layer == null)
            return false;

        string current = PresentationModelUtilities.ResolveTextBlock(slide, layer.TextBinding)?.Text ?? layer.Content ?? string.Empty;
        bool textChanged = !string.Equals(current, text, StringComparison.Ordinal);
        bool boxChanged = preview && BoxDiffers(layer.Transform, fitX, fitY, fitWidth, fitHeight);
        if (!textChanged && !boxChanged && !sizingDirty)
            return false;

        if (textChanged)
            PresentationModelUtilities.ApplyTextLayerContent(slide, layer, text);

        if (boxChanged || sizingDirty)
        {
            if (boxChanged)
            {
                layer.Transform.X = fitX;
                layer.Transform.Y = fitY;
                layer.Transform.Width = Math.Max(1, fitWidth);
                layer.Transform.Height = Math.Max(1, fitHeight);
            }

            layer.TextBoxSizing = TextBoxSizingPolicy.ToDocument(fitSizing);
        }

        return true;
    }

    private static bool BoxDiffers(LayerTransformModel transform, double x, double y, double width, double height) =>
        Math.Abs(transform.X - x) > 0.5
        || Math.Abs(transform.Y - y) > 0.5
        || Math.Abs(transform.Width - width) > 0.5
        || Math.Abs(transform.Height - height) > 0.5;

    public void SelectLayersInPresentationRect(
        double x,
        double y,
        double width,
        double height,
        bool addToSelection = false)
    {
        if (SelectedSlide == null)
            return;

        var marquee = new LayerBounds { X = x, Y = y, Width = width, Height = height };
        var hits = SelectedSlide.Layers
            .Where(layer => IsCanvasSelectable(layer)
                            && _canvasGeometry.OrientedBoxIntersectsAabb(ToEditor(layer.Transform), marquee))
            .Select(layer => layer.Id)
            .ToList();

        if (hits.Count == 0)
        {
            if (!addToSelection)
                ClearLayerSelection();
            return;
        }

        if (addToSelection)
        {
            var ids = CaptureSelectedLayerIds();
            foreach (string hitId in hits)
            {
                if (!ids.Contains(hitId, StringComparer.OrdinalIgnoreCase))
                    ids.Add(hitId);
            }

            ApplyLayerSelection(ids);
        }
        else
        {
            ApplyLayerSelection(hits);
        }

        SyncLayerTreeSelection();
        RefreshAdornerLayout();
    }

    public void SetCanvasHover(double viewportX, double viewportY)
    {
        if (SelectedSlide == null || _viewportLayout == null || _interactiveGeometryPreview)
        {
            ClearCanvasHover();
            return;
        }

        (double px, double py) = ViewportPointToPresentation(viewportX, viewportY);
        SlideLayer? hit = HitTestLayer(px, py);
        if (hit == null || !IsHoverable(hit))
        {
            ClearCanvasHover();
            return;
        }

        ApplyHoverOutline(hit);
    }

    public void SetCanvasHoverFromLayerId(string? layerId)
    {
        if (SelectedSlide == null || _viewportLayout == null || string.IsNullOrWhiteSpace(layerId) || _interactiveGeometryPreview)
        {
            ClearCanvasHover();
            return;
        }

        SlideLayer? layer = SelectedSlide.Layers.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
        if (layer == null || !IsHoverable(layer))
        {
            ClearCanvasHover();
            return;
        }

        ApplyHoverOutline(layer);
    }

    public void ClearCanvasHover()
    {
        if (HoveredLayerId == null && HoveredLayerOutline == null && HoveredTextUnderlines.Count == 0)
            return;

        HoveredLayerId = null;
        HoveredLayerOutline = null;
        HoveredTextUnderlines = Array.Empty<EditorHoverUnderline>();
        NotifyAdornerChanged();
    }

    private void ApplyHoverOutline(SlideLayer layer)
    {
        if (_viewportLayout == null)
            return;

        EditorCanvasTransform viewport = _viewportLayout.ToTransform();
        EditorLayerTransform editor = ToEditor(layer.Transform);
        bool flipX = layer.Transform.FlipX == true;
        bool flipY = layer.Transform.FlipY == true;

        OrientedBox? artboardObb = null;
        IReadOnlyList<EditorHoverUnderline> underlines = Array.Empty<EditorHoverUnderline>();

        if (layer is TextLayer textLayer)
        {
            underlines = MapTextHoverUnderlines(textLayer, editor, flipX, flipY, viewport);
        }
        else
        {
            artboardObb = _canvasGeometry.MapPresentationObbToArtboardLocal(
                _canvasGeometry.GetOrientedBox(editor),
                viewport);
        }

        if (string.Equals(HoveredLayerId, layer.Id, StringComparison.OrdinalIgnoreCase)
            && HoverOutlinesEqual(HoveredLayerOutline, artboardObb)
            && HoverUnderlinesEqual(HoveredTextUnderlines, underlines))
        {
            return;
        }

        HoveredLayerId = layer.Id;
        HoveredLayerOutline = artboardObb;
        HoveredTextUnderlines = underlines;
        NotifyAdornerChanged();
    }

    private IReadOnlyList<EditorHoverUnderline> MapTextHoverUnderlines(
        TextLayer textLayer,
        EditorLayerTransform editor,
        bool flipX,
        bool flipY,
        EditorCanvasTransform viewport)
    {
        IReadOnlyList<EditorHoverUnderline> unrotated = EditorTextHoverMetrics.MeasureUnrotatedBaselines(textLayer);
        if (unrotated.Count == 0)
            return Array.Empty<EditorHoverUnderline>();

        var mapped = new EditorHoverUnderline[unrotated.Count];
        for (int i = 0; i < unrotated.Count; i++)
        {
            (double startX, double startY) = _canvasGeometry.MapLocalPointToPresentation(
                editor,
                unrotated[i].Start.X,
                unrotated[i].Start.Y,
                flipX,
                flipY);
            (double endX, double endY) = _canvasGeometry.MapLocalPointToPresentation(
                editor,
                unrotated[i].End.X,
                unrotated[i].End.Y,
                flipX,
                flipY);
            mapped[i] = new EditorHoverUnderline(
                _canvasGeometry.MapPresentationPointToArtboardLocal(startX, startY, viewport),
                _canvasGeometry.MapPresentationPointToArtboardLocal(endX, endY, viewport));
        }

        return mapped;
    }

    private static bool HoverOutlinesEqual(OrientedBox? left, OrientedBox? right)
    {
        if (left is null && right is null)
            return true;
        if (left is not OrientedBox leftBox || right is not OrientedBox rightBox)
            return false;

        return PointsClose(leftBox.TopLeft, rightBox.TopLeft)
            && PointsClose(leftBox.TopRight, rightBox.TopRight)
            && PointsClose(leftBox.BottomRight, rightBox.BottomRight)
            && PointsClose(leftBox.BottomLeft, rightBox.BottomLeft);
    }

    private static bool HoverUnderlinesEqual(
        IReadOnlyList<EditorHoverUnderline> left,
        IReadOnlyList<EditorHoverUnderline> right)
    {
        if (left.Count != right.Count)
            return false;

        for (int i = 0; i < left.Count; i++)
        {
            if (!PointsClose(left[i].Start, right[i].Start) || !PointsClose(left[i].End, right[i].End))
                return false;
        }

        return true;
    }

    private static bool PointsClose((double X, double Y) left, (double X, double Y) right) =>
        Math.Abs(left.X - right.X) < 0.05 && Math.Abs(left.Y - right.Y) < 0.05;

    /// <summary>Returns the top-most selectable layer id at a content-viewport point.</summary>
    public string? GetTopSelectableLayerIdAtViewport(double viewportX, double viewportY)
    {
        (double px, double py) = ViewportPointToPresentation(viewportX, viewportY);
        return HitTestLayer(px, py)?.Id;
    }

    public void ClearLayerSelection()
    {
        SelectedLayer = null;
        _editorSession.ClearLayerSelection();
        RefreshAdornerLayout();
    }

    public void BeginCanvasTransform(
        EditorTransformHandle handle,
        bool shiftHeld = false,
        bool altHeld = false,
        bool ctrlHeld = false)
    {
        _ = shiftHeld;
        _ = altHeld;
        if (SelectionHandlesDisabled || SelectedSlide == null || _editorSession.SelectedLayerIds.Count == 0)
            return;

        if (ctrlHeld && handle == EditorTransformHandle.Move)
            DuplicateLayersForDrag();

        _activeTransformHandle = handle;
        _transformFromRotationZone = handle == EditorTransformHandle.Rotate;
        _multiMoveStart.Clear();
        _transformStartStates.Clear();
        _transformUnionStart = TryGetSelectedLayersUnionBounds();

        foreach (string layerId in _editorSession.SelectedLayerIds)
        {
            SlideLayer? layer = SelectedSlide.Layers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
            if (layer?.Transform is not LayerTransformModel transform || layer.Locked)
                continue;

            _transformStartStates[layerId] = ToEditor(transform);
            if (handle == EditorTransformHandle.Move)
                _multiMoveStart[layerId] = (transform.X, transform.Y);
        }

        if (_transformStartStates.Count == 0)
            return;

        if (_transformStartStates.Count == 1 && SelectedLayer?.Transform is LayerTransformModel selectedTransform)
        {
            _transformStartX = selectedTransform.X;
            _transformStartY = selectedTransform.Y;
            _transformStartWidth = selectedTransform.Width;
            _transformStartHeight = selectedTransform.Height;
            _transformStartRotation = selectedTransform.Rotation;
            _transformPreviewX = _transformStartX;
            _transformPreviewY = _transformStartY;
            _transformPreviewWidth = _transformStartWidth;
            _transformPreviewHeight = _transformStartHeight;
            _transformPreviewRotation = _transformStartRotation;
        }

        CacheSnapTargets();
        // Preview and hover-hide wait until the pointer actually drags (REQ-SEL-041).
    }

    public void UpdateCanvasTransform(
        EditorTransformHandle handle,
        Windows.Foundation.Point dragStart,
        Windows.Foundation.Point dragCurrent,
        bool shiftHeld = false,
        bool altHeld = false,
        bool ctrlHeld = false)
    {
        if (ArtboardScale <= 0 || SelectedSlide == null || _transformStartStates.Count == 0)
            return;

        EnsureCanvasTransformPreview(handle);

        (double totalDeltaX, double totalDeltaY) = GetPresentationDragDelta(dragStart, dragCurrent);
        (totalDeltaX, totalDeltaY) = _canvasGeometry.ConstrainAxisMove(totalDeltaX, totalDeltaY, shiftHeld && handle == EditorTransformHandle.Move);

        if (handle == EditorTransformHandle.Move)
        {
            ApplyMovePreview(totalDeltaX, totalDeltaY, ctrlHeld);
            return;
        }

        if (HasMultipleLayerSelection && _transformUnionStart is LayerBounds unionStart)
        {
            if (handle == EditorTransformHandle.Rotate)
            {
                ApplyMultiRotatePreview(dragStart, dragCurrent, unionStart, shiftHeld);
            }
            else
            {
                ApplyMultiResizePreview(handle, totalDeltaX, totalDeltaY, unionStart, shiftHeld, altHeld, ctrlHeld);
            }

            return;
        }

        if (SelectedLayer?.Transform is not LayerTransformModel transform
            || !_transformStartStates.TryGetValue(SelectedLayer.Id, out EditorLayerTransform start))
        {
            return;
        }

        if (handle == EditorTransformHandle.Rotate)
        {
            (double centerX, double centerY) = GetAdornerCenterInViewportHost();
            double startAngle = Math.Atan2(dragStart.Y - centerY, dragStart.X - centerX) * (180 / Math.PI);
            double currentAngle = Math.Atan2(dragCurrent.Y - centerY, dragCurrent.X - centerX) * (180 / Math.PI);
            EditorLayerTransform rotated = _canvasGeometry.ApplyRotation(start, startAngle, currentAngle, shiftHeld);
            ApplyEditor(transform, rotated);
            _transformPreviewRotation = transform.Rotation;
        }
        else
        {
            bool maintainAspect = shiftHeld
                || (transform.LockAspectRatio == true && !ctrlHeld)
                || (LockAspectRatio && !ctrlHeld);
            bool fromCenter = altHeld && handle is EditorTransformHandle.Top or EditorTransformHandle.Bottom
                or EditorTransformHandle.Left or EditorTransformHandle.Right;
            EditorLayerTransform resized = _canvasGeometry.ApplyOrientedResize(
                start,
                handle,
                totalDeltaX,
                totalDeltaY,
                maintainAspect,
                fromCenter);
            if (!ctrlHeld)
            {
                resized = resized with
                {
                    X = Snap(resized.X),
                    Y = Snap(resized.Y),
                };
            }

            ApplyEditor(transform, resized);
            _transformPreviewX = transform.X;
            _transformPreviewY = transform.Y;
            _transformPreviewWidth = transform.Width;
            _transformPreviewHeight = transform.Height;
        }

        NotifyInteractivePreviewChanged();
    }

    public void CancelCanvasTransform()
    {
        if (SelectedSlide != null && _interactiveGeometryPreview)
        {
            foreach (var (layerId, start) in _geometryPreviewStart)
            {
                SlideLayer? layer = SelectedSlide.Layers.FirstOrDefault(candidate =>
                    string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
                if (layer?.Transform is not LayerTransformModel transform)
                    continue;

                transform.X = start.X;
                transform.Y = start.Y;
                transform.Width = start.Width;
                transform.Height = start.Height;
                transform.Rotation = start.Rotation;
            }
        }

        _activeSnapGuideSegments.Clear();
        _activeDistanceMarkers.Clear();
        OnPropertyChanged(nameof(ActiveSnapGuideSegments));
        OnPropertyChanged(nameof(ActiveDistanceMarkers));
        _multiMoveStart.Clear();
        _transformStartStates.Clear();
        _transformUnionStart = null;
        _transformFromRotationZone = false;
        EndInteractiveGeometryPreview();
    }

    private void ApplySnapPreview(
        IReadOnlyList<EditorSnapGuideSegment> guideSegments,
        IReadOnlyList<EditorDistanceMarker> distanceMarkers)
    {
        if (!SnapGuideSegmentsEqual(_activeSnapGuideSegments, guideSegments))
        {
            _activeSnapGuideSegments.Clear();
            _activeSnapGuideSegments.AddRange(guideSegments);
            OnPropertyChanged(nameof(ActiveSnapGuideSegments));
        }

        if (!DistanceMarkersEqual(_activeDistanceMarkers, distanceMarkers))
        {
            _activeDistanceMarkers.Clear();
            _activeDistanceMarkers.AddRange(distanceMarkers);
            OnPropertyChanged(nameof(ActiveDistanceMarkers));
        }
    }

    private static bool SnapGuideSegmentsEqual(
        IReadOnlyList<EditorSnapGuideSegment> left,
        IReadOnlyList<EditorSnapGuideSegment> right)
    {
        if (left.Count != right.Count)
            return false;

        for (int i = 0; i < left.Count; i++)
        {
            EditorSnapGuideSegment a = left[i];
            EditorSnapGuideSegment b = right[i];
            if (a.IsHorizontal != b.IsHorizontal
                || Math.Abs(a.FixedCoord - b.FixedCoord) > 0.001
                || Math.Abs(a.Start - b.Start) > 0.001
                || Math.Abs(a.End - b.End) > 0.001)
            {
                return false;
            }
        }

        return true;
    }

    private static bool DistanceMarkersEqual(
        IReadOnlyList<EditorDistanceMarker> left,
        IReadOnlyList<EditorDistanceMarker> right)
    {
        if (left.Count != right.Count)
            return false;

        for (int i = 0; i < left.Count; i++)
        {
            EditorDistanceMarker a = left[i];
            EditorDistanceMarker b = right[i];
            if (!string.Equals(a.Label, b.Label, StringComparison.Ordinal)
                || Math.Abs(a.LabelX - b.LabelX) > 0.001
                || Math.Abs(a.LabelY - b.LabelY) > 0.001)
            {
                return false;
            }
        }

        return true;
    }

    private void InvalidateCanvasScene()
    {
        _canvasSceneRevision++;
        OnPropertyChanged(nameof(CanvasSceneRevision));
    }

    private void NotifyInteractivePreviewChanged() =>
        NotifyInteractivePreviewChanged(EditorLivePropertyKind.Geometry | EditorLivePropertyKind.Paint);

    private void NotifyInteractivePreviewChanged(EditorLivePropertyKind kind)
    {
        _liveProperties.Note(kind);
        if (_interactiveGeometryPreview)
        {
            _previewMetricsDirty = true;
            return;
        }

        InvalidateCanvasScene();
    }

    private void MarkInteractivePreviewMutated() => _interactivePreviewMutated = true;

    private void CacheSnapTargets()
    {
        _cachedSnapPeers.Clear();
        _cachedSnapGuides.Clear();
        if (SelectedSlide == null || SelectedLayer == null)
            return;

        string selectedId = SelectedLayer.Id;
        foreach (SlideLayer layer in SelectedSlide.Layers)
        {
            if (!layer.Visible || string.Equals(layer.Id, selectedId, StringComparison.OrdinalIgnoreCase))
                continue;

            LayerTransformModel transform = layer.Transform;
            _cachedSnapPeers.Add(_canvasGeometry.GetLayerBounds(
                transform.X,
                transform.Y,
                transform.Width,
                transform.Height,
                transform.Rotation));
        }

        foreach (var guide in _guideStore.GetGuides(SelectedSlide))
        {
            _cachedSnapGuides.Add((
                SlideGuideAxisExtensions.ParseAxis(guide.Axis) == SlideGuideAxis.Horizontal,
                guide.Position));
        }
    }

    public void CommitCanvasTransform()
    {
        _activeSnapGuideSegments.Clear();
        _activeDistanceMarkers.Clear();
        OnPropertyChanged(nameof(ActiveSnapGuideSegments));
        OnPropertyChanged(nameof(ActiveDistanceMarkers));

        if (SelectedSlide != null)
        {
            foreach (string layerId in _transformStartStates.Keys)
            {
                SlideLayer? layer = SelectedSlide.Layers.FirstOrDefault(candidate =>
                    string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
                if (layer?.Transform is not LayerTransformModel layerTransform)
                    continue;

                layerTransform.X = Snap(layerTransform.X);
                layerTransform.Y = Snap(layerTransform.Y);
            }
        }

        _multiMoveStart.Clear();
        _transformStartStates.Clear();
        _transformUnionStart = null;
        _transformFromRotationZone = false;
        EndInteractiveGeometryPreview();
    }

    private void EnsureCanvasTransformPreview(EditorTransformHandle handle)
    {
        if (_interactiveGeometryPreview || _transformStartStates.Count == 0)
            return;

        _keepSelectionOutlineDuringResize = EditorSelectionChrome.KeepsOutlineDuringCanvasGesture(handle);
        BeginInteractiveGeometryPreview(_transformStartStates.Keys);
    }

    public void RefreshAdornerLayout(bool syncRulerHighlights = true)
    {
        OnPropertyChanged(nameof(HasMultipleLayerSelection));

        if (SelectedSlide == null || _viewportLayout == null || _editorSession.SelectedLayerIds.Count == 0)
        {
            AdornerLeft = AdornerTop = AdornerWidth = AdornerHeight = 0;
            SelectionHandleLayout = null;
            SelectionPerObjectOutlines = Array.Empty<(string, OrientedBox)>();
            SelectionHandlesDisabled = false;
            NotifyAdornerChanged();
            if (syncRulerHighlights)
                RefreshRulerHighlights();
            return;
        }

        LayerBounds? union = TryGetSelectedLayersUnionBounds();
        if (union == null)
        {
            AdornerLeft = AdornerTop = AdornerWidth = AdornerHeight = 0;
            SelectionHandleLayout = null;
            SelectionPerObjectOutlines = Array.Empty<(string, OrientedBox)>();
            SelectionHandlesDisabled = false;
            NotifyAdornerChanged();
            if (syncRulerHighlights)
                RefreshRulerHighlights();
            return;
        }

        var selectedLayers = _editorSession.SelectedLayerIds
            .Select(id => SelectedSlide.Layers.FirstOrDefault(layer => string.Equals(layer.Id, id, StringComparison.OrdinalIgnoreCase)))
            .Where(layer => layer != null)
            .Cast<SlideLayer>()
            .ToList();

        SelectionHandlesDisabled = selectedLayers.Count > 0 && selectedLayers.All(layer => layer.Locked);
        var outlines = new List<(string Id, OrientedBox Obb)>(selectedLayers.Count);
        foreach (SlideLayer layer in selectedLayers)
        {
            OrientedBox presentationObb = _canvasGeometry.GetOrientedBox(ToEditor(TransformForSelection(layer)));
            outlines.Add((
                layer.Id,
                _canvasGeometry.MapPresentationObbToArtboardLocal(presentationObb, _viewportLayout.ToTransform())));
        }

        SelectionPerObjectOutlines = outlines;

        LayerBounds artboardLocal = _canvasGeometry.MapPresentationBoundsToArtboardLocal(union, _viewportLayout.ToTransform());
        AdornerLeft = artboardLocal.X;
        AdornerTop = artboardLocal.Y;
        AdornerWidth = artboardLocal.Width;
        AdornerHeight = artboardLocal.Height;

        EditorTransformHandleMode mode = ResolveHandleLayoutMode(selectedLayers);
        SlideLayer? primaryLayer = selectedLayers.FirstOrDefault(layer => !layer.Locked) ?? selectedLayers[0];
        SelectionHandleLayout = _canvasGeometry.ComputeHandleLayout(
            ToEditor(TransformForSelection(primaryLayer)),
            _viewportLayout.ToTransform(),
            mode,
            IsLine(primaryLayer),
            union);

        NotifyAdornerChanged();
        if (syncRulerHighlights)
            RefreshRulerHighlights();
    }

    /// <summary>Maps the selection rotate pivot to viewport-host coordinates.</summary>
    public (double X, double Y) GetAdornerCenterInViewportHost()
    {
        if (_viewportLayout == null)
            return (0, 0);

        if (!HasMultipleLayerSelection && SelectedLayer?.Transform is LayerTransformModel singleTransform)
        {
            EditorLayerTransform editorTransform = ToEditor(singleTransform);
            (double centerX, double centerY) = (
                editorTransform.X + editorTransform.Width / 2,
                editorTransform.Y + editorTransform.Height / 2);
            return _canvasGeometry.PresentationToViewport(centerX, centerY, _viewportLayout.ToTransform());
        }

        LayerBounds? union = TryGetSelectedLayersUnionBounds();
        if (union == null)
            return (0, 0);

        return _canvasGeometry.PresentationToViewport(
            union.X + union.Width / 2,
            union.Y + union.Height / 2,
            _viewportLayout.ToTransform());
    }

    [RelayCommand]
    private void ToggleGrid() => ShowGrid = !ShowGrid;

    [RelayCommand]
    private void ToggleSlideNotesDrawer() => ShowSlideNotesDrawer = !ShowSlideNotesDrawer;

    [RelayCommand]
    private void ZoomIn() => ZoomIn(_lastViewportWidth, _lastViewportHeight);

    [RelayCommand]
    private void ZoomOut() => ZoomOut(_lastViewportWidth, _lastViewportHeight);

    [RelayCommand(CanExecute = nameof(CanAlignSelectedLayers))]
    private void AlignLeft() => AlignSelectedLayers(EditorAlignKind.Left);

    [RelayCommand(CanExecute = nameof(CanAlignSelectedLayers))]
    private void AlignCenter() => AlignSelectedLayers(EditorAlignKind.Center);

    [RelayCommand(CanExecute = nameof(CanAlignSelectedLayers))]
    private void AlignRight() => AlignSelectedLayers(EditorAlignKind.Right);

    [RelayCommand(CanExecute = nameof(CanAlignSelectedLayers))]
    private void AlignTop() => AlignSelectedLayers(EditorAlignKind.Top);

    [RelayCommand(CanExecute = nameof(CanAlignSelectedLayers))]
    private void AlignMiddle() => AlignSelectedLayers(EditorAlignKind.Middle);

    [RelayCommand(CanExecute = nameof(CanAlignSelectedLayers))]
    private void AlignBottom() => AlignSelectedLayers(EditorAlignKind.Bottom);

    [RelayCommand(CanExecute = nameof(CanTidyUpSelectedLayers))]
    private void TidyUp() => TidyUpSelectedLayers();

    [RelayCommand(CanExecute = nameof(CanDistributeSelectedLayers))]
    private void DistributeHorizontal() => DistributeSelectedLayers(EditorDistributeKind.Horizontal);

    [RelayCommand(CanExecute = nameof(CanDistributeSelectedLayers))]
    private void DistributeVertical() => DistributeSelectedLayers(EditorDistributeKind.Vertical);

    [RelayCommand]
    private void RotateLayerQuarterTurn()
        => SelectedLayerRotation = (SelectedLayerRotation + 90d) % 360d;

    private EditorAlignmentMoreState AlignmentMoreState =>
        EditorAlignmentMoreOptions.Resolve(GetSelectedLayerGeometry().Count, SelectedSlide != null);

    private bool CanAlignSelectedLayers =>
        SelectedSlide != null && GetSelectedLayerGeometry().Count >= 1;

    private bool CanTidyUpSelectedLayers => AlignmentMoreState.CanTidyUp;

    private bool CanDistributeSelectedLayers => AlignmentMoreState.CanDistribute;

    public string AlignmentMoreIconKind => AlignmentMoreState.TriggerIconKind;

    internal void NotifyAlignmentCommandsCanExecuteChanged()
    {
        AlignLeftCommand.NotifyCanExecuteChanged();
        AlignCenterCommand.NotifyCanExecuteChanged();
        AlignRightCommand.NotifyCanExecuteChanged();
        AlignTopCommand.NotifyCanExecuteChanged();
        AlignMiddleCommand.NotifyCanExecuteChanged();
        AlignBottomCommand.NotifyCanExecuteChanged();
        TidyUpCommand.NotifyCanExecuteChanged();
        DistributeHorizontalCommand.NotifyCanExecuteChanged();
        DistributeVerticalCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(AlignmentMoreIconKind));
    }

    private void AlignSelectedLayers(EditorAlignKind kind)
    {
        var layers = GetSelectedLayerGeometry();
        if (layers.Count == 0)
            return;

        LayerBounds? frame = null;
        if (layers.Count == 1 && Project?.Manifest.SlideSize is { Width: > 0, Height: > 0 } size)
            frame = new LayerBounds { X = 0, Y = 0, Width = size.Width, Height = size.Height };

        ApplyLayerPositions(_canvasGeometry.AlignLayers(layers, kind, frame));
    }

    private void TidyUpSelectedLayers()
    {
        var layers = GetSelectedLayerGeometry();
        if (!EditorAlignmentMoreOptions.CanTidyUp(layers.Count))
            return;

        ApplyLayerPositions(_canvasGeometry.TidyUpLayers(layers));
    }

    private void DistributeSelectedLayers(EditorDistributeKind kind)
    {
        var layers = GetSelectedLayerGeometry();
        if (!EditorAlignmentMoreOptions.CanDistribute(layers.Count))
            return;

        ApplyLayerPositions(_canvasGeometry.DistributeLayers(layers, kind));
    }

    private void ApplyLayerPositions(IReadOnlyList<(string LayerId, double X, double Y)> positions)
    {
        CommitSlideMutation(slide =>
        {
            foreach (var (layerId, x, y) in positions)
            {
                SlideLayer? layer = slide.Layers.FirstOrDefault(candidate =>
                    string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
                if (layer?.Transform is LayerTransformModel transform)
                {
                    transform.X = EditorNumericPrecision.RoundPresentationPixel(Snap(x));
                    transform.Y = EditorNumericPrecision.RoundPresentationPixel(Snap(y));
                }
            }
        });
    }

    private List<(string LayerId, double X, double Y, double Width, double Height)> GetSelectedLayerGeometry() =>
        [.. EditorAlignmentMoreOptions.CollectAlignableGeometry(
            _editorSession.SelectedLayerIds,
            SelectedSlide?.Layers)];

    private void ApplyMovePreview(double deltaPresentationX, double deltaPresentationY, bool ctrlHeld)
    {
        if (SelectedSlide == null)
            return;

        foreach (var (layerId, start) in _multiMoveStart)
        {
            SlideLayer? layer = SelectedSlide.Layers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
            if (layer?.Transform is not LayerTransformModel transform)
                continue;

            double nextX = start.X + deltaPresentationX;
            double nextY = start.Y + deltaPresentationY;
            if (!ctrlHeld)
            {
                nextX = Snap(nextX);
                nextY = Snap(nextY);
            }

            if (SnapToObjects
                && !ctrlHeld
                && _editorSession.SelectedLayerIds.Count == 1
                && string.Equals(layerId, SelectedLayer?.Id, StringComparison.OrdinalIgnoreCase))
            {
                var moving = new LayerBounds
                {
                    X = nextX,
                    Y = nextY,
                    Width = transform.Width,
                    Height = transform.Height,
                };
                var snap = _snapService.SnapMove(
                    moving,
                    _cachedSnapPeers,
                    new LayerBounds { X = 0, Y = 0, Width = _slideWidth, Height = _slideHeight },
                    _cachedSnapGuides,
                    new EditorSnapSettings
                    {
                        SnapToGrid = SnapToGrid,
                        GridSize = GridSize,
                        SnapToObjects = true,
                        ShowDistanceMarkers = ShowDistanceMarkers,
                    });
                nextX = snap.SnappedX;
                nextY = snap.SnappedY;
                ApplySnapPreview(snap.GuideSegments, snap.DistanceMarkers);
            }

            transform.X = EditorNumericPrecision.RoundPresentationPixel(nextX);
            transform.Y = EditorNumericPrecision.RoundPresentationPixel(nextY);
        }

        NotifyInteractivePreviewChanged();
    }

    private void ApplyMultiResizePreview(
        EditorTransformHandle handle,
        double deltaPresentationX,
        double deltaPresentationY,
        LayerBounds unionStart,
        bool shiftHeld,
        bool altHeld,
        bool ctrlHeld)
    {
        if (SelectedSlide == null)
            return;

        bool maintainAspect = shiftHeld || (LockAspectRatio && !ctrlHeld);
        bool fromCenter = altHeld && handle is EditorTransformHandle.Top or EditorTransformHandle.Bottom
            or EditorTransformHandle.Left or EditorTransformHandle.Right;
        (double newX, double newY, double newWidth, double newHeight) = _canvasGeometry.ApplyResize(
            unionStart.X,
            unionStart.Y,
            unionStart.Width,
            unionStart.Height,
            handle,
            deltaPresentationX,
            deltaPresentationY,
            maintainAspect);
        if (unionStart.Width <= 0 || unionStart.Height <= 0)
            return;

        double scaleX = newWidth / unionStart.Width;
        double scaleY = newHeight / unionStart.Height;
        var layers = _transformStartStates
            .Select(entry => (entry.Key, entry.Value))
            .ToList();
        var scaled = _canvasGeometry.ApplyUnionScale(
            layers,
            unionStart,
            handle,
            scaleX,
            scaleY,
            fromCenter);

        foreach ((string layerId, EditorLayerTransform scaledTransform) in scaled)
        {
            SlideLayer? layer = SelectedSlide.Layers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
            if (layer?.Transform is not LayerTransformModel transform)
                continue;

            ApplyEditor(transform, scaledTransform);
        }

        NotifyInteractivePreviewChanged();
    }

    private void ApplyMultiRotatePreview(
        Windows.Foundation.Point dragStart,
        Windows.Foundation.Point dragCurrent,
        LayerBounds unionStart,
        bool shiftHeld)
    {
        if (SelectedSlide == null)
            return;

        (double centerX, double centerY) = GetAdornerCenterInViewportHost();
        double startAngle = Math.Atan2(dragStart.Y - centerY, dragStart.X - centerX) * (180 / Math.PI);
        double currentAngle = Math.Atan2(dragCurrent.Y - centerY, dragCurrent.X - centerX) * (180 / Math.PI);
        double deltaDegrees = currentAngle - startAngle;
        var layers = _transformStartStates
            .Select(entry => (entry.Key, entry.Value))
            .ToList();
        var rotated = _canvasGeometry.ApplyUnionRotate(layers, unionStart, deltaDegrees, shiftHeld);
        foreach ((string layerId, EditorLayerTransform rotatedTransform) in rotated)
        {
            SlideLayer? layer = SelectedSlide.Layers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
            if (layer?.Transform is not LayerTransformModel transform)
                continue;

            ApplyEditor(transform, rotatedTransform);
        }

        NotifyInteractivePreviewChanged();
    }

    private void DuplicateLayersForDrag()
    {
        if (!HasCanvasLayerSelection)
            return;

        SyncSessionForMutation();
        var ids = CaptureSelectedLayerIds();
        if (ApplyMutationResult(_editorMutation.DuplicateSelectedLayers(ids, 0, 0), "Duplicated layers"))
            return;

        var newIds = new List<string>();
        CommitSlideMutation(slide =>
        {
            var sourceLayers = slide.Layers
                .Where(layer => ids.Contains(layer.Id, StringComparer.OrdinalIgnoreCase))
                .ToList();
            if (sourceLayers.Count == 0)
                return;

            int insertAfter = slide.Layers.FindIndex(layer =>
                string.Equals(layer.Id, sourceLayers[^1].Id, StringComparison.OrdinalIgnoreCase));
            foreach (SlideLayer layer in sourceLayers)
            {
                SlideLayer? clone = PresentationModelUtilities.DeepClone(layer);
                if (clone == null)
                    continue;

                clone.Id = Guid.NewGuid().ToString("N");
                clone.Transform.X += 16;
                clone.Transform.Y += 16;
                slide.Layers.Insert(insertAfter + 1, clone);
                insertAfter++;
                newIds.Add(clone.Id);
            }
        });
        if (newIds.Count > 0)
        {
            ApplyLayerSelection(newIds);
            SyncLayerTreeSelection();
        }

        RefreshAdornerLayout();
    }

    [RelayCommand(CanExecute = nameof(HasCanvasLayerSelection))]
    private void DuplicateLayer()
    {
        SyncSessionForMutation();
        var ids = CaptureSelectedLayerIds();
        ApplyMutationResult(_editorMutation.DuplicateSelectedLayers(ids, 0, 0), "Duplicated layers");
    }

    private double Snap(double value) =>
        _canvasGeometry.SnapToGrid(value, GridSize, SnapToGrid);

    private (double DeltaX, double DeltaY) GetPresentationDragDelta(
        Windows.Foundation.Point dragStartHost,
        Windows.Foundation.Point dragCurrentHost)
    {
        (double startPx, double startPy) = ViewportHostPointToPresentation(dragStartHost.X, dragStartHost.Y);
        (double currentPx, double currentPy) = ViewportHostPointToPresentation(dragCurrentHost.X, dragCurrentHost.Y);
        return (currentPx - startPx, currentPy - startPy);
    }

    private SlideLayer? HitTestLayer(double presentationX, double presentationY, string? skipLayerId = null)
    {
        if (SelectedSlide == null)
            return null;

        for (int i = SelectedSlide.Layers.Count - 1; i >= 0; i--)
        {
            SlideLayer layer = SelectedSlide.Layers[i];
            if (!IsCanvasSelectable(layer))
                continue;

            if (!string.IsNullOrWhiteSpace(skipLayerId)
                && string.Equals(layer.Id, skipLayerId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (_canvasGeometry.HitTestOrientedLayer(ToEditor(layer.Transform), presentationX, presentationY))
                return layer;
        }

        return null;
    }

    private static EditorLayerTransform ToEditor(LayerTransformModel transform) =>
        new(transform.X, transform.Y, transform.Width, transform.Height, transform.Rotation);

    private static void ApplyEditor(LayerTransformModel transform, EditorLayerTransform editor)
    {
        transform.X = EditorNumericPrecision.RoundPresentationPixel(editor.X);
        transform.Y = EditorNumericPrecision.RoundPresentationPixel(editor.Y);
        transform.Width = Math.Max(1, EditorNumericPrecision.RoundPresentationPixel(editor.Width));
        transform.Height = Math.Max(1, EditorNumericPrecision.RoundPresentationPixel(editor.Height));
        transform.Rotation = EditorNumericPrecision.RoundInspectorDecimal(editor.RotationDegrees);
    }

    private static bool IsCanvasSelectable(SlideLayer layer) =>
        layer.Visible && !layer.EditorHidden && !layer.Locked;

    private static bool IsHoverable(SlideLayer layer) =>
        layer.Visible && !layer.EditorHidden;

    private static bool IsLine(SlideLayer layer) =>
        layer is ShapeLayer { ShapeType: "line" };

    private EditorTransformHandleMode ResolveHandleLayoutMode(IReadOnlyList<SlideLayer> selectedLayers)
    {
        if (SelectionHandlesDisabled)
            return EditorTransformHandleMode.DisabledLocked;

        if (selectedLayers.Count > 1)
            return EditorTransformHandleMode.MultiUnion;

        return IsLine(selectedLayers[0])
            ? EditorTransformHandleMode.LineEndpoints
            : EditorTransformHandleMode.SingleObject;
    }

    private void NotifyAdornerChanged()
    {
        AdornerRevision++;
        OnPropertyChanged(nameof(AdornerRevision));
    }

    public void BeginInteractiveGeometryPreview()
    {
        if (!_interactiveGeometryPreview)
            _keepSelectionOutlineDuringResize = false;

        if (SelectedLayer != null)
        {
            BeginInteractiveGeometryPreview((string[])[SelectedLayer.Id]);
            return;
        }

        if (_interactiveGeometryPreview || SelectedSlide == null)
            return;

        _geometryPreviewStart.Clear();
        _interactiveGeometryLayerIds = [];
        _interactiveGeometryPreview = true;
        _interactivePreviewMutated = false;
        _liveProperties.Begin();
        OnPropertyChanged(nameof(InteractiveGeometryLayerIds));
        NotifyInteractivePreviewFlag();
        StartPreviewPump();
        _previewMetricsDirty = true;
    }

    public void EndInteractiveGeometryPreview()
    {
        if (!_interactiveGeometryPreview)
            return;

        ApplyTextBoxSizingAfterResize();
        bool changed = HasGeometryPreviewChanged() || _interactivePreviewMutated;
        bool effectsChanged = _interactiveEffectMutated;
        if (changed)
        {
            ProjectInteractiveEffectsIfNeeded();
            foreach (string layerId in _interactiveGeometryLayerIds)
            {
                SlideLayer? layer = SelectedSlide?.Layers.FirstOrDefault(candidate =>
                    string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
                if (layer != null)
                    PresentationModelUtilities.NormalizeLayer(layer, Project?.Manifest.SlideSize);
            }

            if (SelectedSlide != null)
                SelectedSlide.UpdatedAt = DateTime.UtcNow.ToString("O");

            SyncSessionForMutation();
            _editorSession.SetDirty(true);
            MarkDirty("Updated layer");
            RefreshCommittedSlideThumbnails(SelectedSlide);
        }

        StopPreviewPump();
        _cachedSnapPeers.Clear();
        _cachedSnapGuides.Clear();
        NotifyLiveInspectorFields();
        if (_interactivePreviewFillIndex >= 0)
            NotifyFillRow(_interactivePreviewFillIndex);
        else
        {
            for (int i = 0; i < FillRows.Count; i++)
                NotifyFillRow(i);
        }

        if (_interactivePreviewStrokeIndex >= 0)
            NotifyStrokeRow(_interactivePreviewStrokeIndex);
        else
        {
            for (int i = 0; i < StrokeRows.Count; i++)
                NotifyStrokeRow(i);
        }

        for (int i = 0; i < ShadowRows.Count; i++)
            NotifyShadowRow(i);

        if (effectsChanged || _interactivePreviewEffectIndex >= 0)
        {
            if ((uint)_interactivePreviewEffectIndex < (uint)EffectRows.Count)
                NotifyEffectRow(_interactivePreviewEffectIndex);
            else if (effectsChanged)
            {
                for (int i = 0; i < EffectRows.Count; i++)
                    NotifyEffectRow(i);
            }
        }

        _interactiveGeometryPreview = false;
        _keepSelectionOutlineDuringResize = false;
        _interactivePreviewMutated = false;
        _interactiveEffectMutated = false;
        _liveProperties.End();
        _interactivePreviewFillIndex = -1;
        _interactivePreviewStrokeIndex = -1;
        _interactivePreviewEffectIndex = -1;
        NotifyInteractivePreviewFlag();
        _interactiveGeometryLayerIds = [];
        _geometryPreviewStart.Clear();
        OnPropertyChanged(nameof(InteractiveGeometryLayerIds));
        RefreshAdornerLayout();
        InvalidateCanvasScene();
    }

    private void BeginInteractiveGeometryPreview(IEnumerable<string> layerIds)
    {
        if (_interactiveGeometryPreview)
            return;

        string[] ids = layerIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (ids.Length == 0 || SelectedSlide == null)
            return;

        _geometryPreviewStart.Clear();
        foreach (string layerId in ids)
        {
            SlideLayer? layer = SelectedSlide.Layers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
            if (layer?.Transform is not LayerTransformModel transform)
                continue;

            _geometryPreviewStart[layerId] = new GeometryPreviewSnapshot(
                transform.X,
                transform.Y,
                transform.Width,
                transform.Height,
                transform.Rotation,
                transform.Opacity);
        }

        if (_geometryPreviewStart.Count == 0)
            return;

        _interactiveGeometryLayerIds = [.. _geometryPreviewStart.Keys];
        _interactiveGeometryPreview = true;
        _interactivePreviewMutated = false;
        _liveProperties.Begin();
        OnPropertyChanged(nameof(InteractiveGeometryLayerIds));
        NotifyInteractivePreviewFlag();
        ClearCanvasHover();
        StartPreviewPump();
        _previewMetricsDirty = true;
    }

    private bool HasGeometryPreviewChanged()
    {
        foreach (var (layerId, start) in _geometryPreviewStart)
        {
            SlideLayer? layer = SelectedSlide?.Layers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
            if (layer?.Transform is not LayerTransformModel current)
                continue;

            var preview = new GeometryPreviewSnapshot(
                current.X,
                current.Y,
                current.Width,
                current.Height,
                current.Rotation,
                current.Opacity);
            if (InteractiveGeometryPreview.HasChanged(start, preview))
                return true;
        }

        return false;
    }

    private void NotifyInteractivePreviewFlag()
    {
        OnPropertyChanged(nameof(IsInteractiveGeometryPreview));
        OnPropertyChanged(nameof(IsAdornerChromeVisible));
    }

    private void StartPreviewPump()
    {
        if (_previewPumpActive)
            return;

        _previewPumpActive = true;
        CompositionTarget.Rendering += OnPreviewPump;
    }

    private void StopPreviewPump()
    {
        if (!_previewPumpActive)
            return;

        _previewPumpActive = false;
        _previewMetricsDirty = false;
        CompositionTarget.Rendering -= OnPreviewPump;
    }

    private void OnPreviewPump(object? sender, object e)
    {
        if (!_interactiveGeometryPreview)
        {
            StopPreviewPump();
            return;
        }

        bool pendingLive = _liveProperties.TryConsumeFrame(out EditorLivePropertyKind kinds);
        if (!_previewMetricsDirty && !pendingLive)
            return;

        _previewMetricsDirty = false;
        bool overlay = _interactivePreviewMutated
            || EditorLivePropertySession.RequiresOverlayReraster(kinds);
        if (overlay)
            InvalidateCanvasScene();

        bool geometryChanged = HasGeometryPreviewChanged();
        if (geometryChanged)
            RefreshAdornerLayout(syncRulerHighlights: false);

        // Paint-only samples (fill opacity, stroke width, shadow blur, effect blur) have no
        // transform delta; still publish so inspector digits stay on the same vsync (REQ-EDT-026).
        if (pendingLive || overlay || geometryChanged)
            LiveGeometryPreviewFrame?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyLiveInspectorFields()
    {
        OnPropertyChanged(nameof(SelectedLayerX));
        OnPropertyChanged(nameof(SelectedLayerY));
        OnPropertyChanged(nameof(SelectedLayerWidth));
        OnPropertyChanged(nameof(SelectedLayerHeight));
        OnPropertyChanged(nameof(SelectedLayerRotation));
        OnPropertyChanged(nameof(SelectedLayerOpacity));
        OnPropertyChanged(nameof(SelectedFillOpacity));
        OnPropertyChanged(nameof(SelectedStrokeOpacity));
        OnPropertyChanged(nameof(SelectedStrokeWidth));
        OnPropertyChanged(nameof(SelectedObjectFillColor));
        OnPropertyChanged(nameof(SelectedObjectShadowColor));
        OnPropertyChanged(nameof(SelectedTextColor));
        OnPropertyChanged(nameof(UnderlineColorSwatchHex));
        OnPropertyChanged(nameof(SelectedTextOutlineColor));
        OnPropertyChanged(nameof(SelectedTextShadowColor));
        OnPropertyChanged(nameof(SelectedSlideBackgroundColor));
        OnPropertyChanged(nameof(SelectedLayerCornerRadius));
        OnPropertyChanged(nameof(SelectedLayerCornerRadiusTopLeft));
        OnPropertyChanged(nameof(SelectedLayerCornerRadiusTopRight));
        OnPropertyChanged(nameof(SelectedLayerCornerRadiusBottomRight));
        OnPropertyChanged(nameof(SelectedLayerCornerRadiusBottomLeft));
    }

    private void PreviewSelectedLayerTransform(Action<LayerTransformModel> apply)
    {
        if (SelectedLayer?.Transform is not LayerTransformModel transform)
            return;

        apply(transform);
        NotifyInteractivePreviewChanged();
    }

    private void PreviewSelectedLayerWidth(double value)
    {
        if (SelectedLayer?.Transform is not LayerTransformModel transform)
            return;

        transform.Width = Math.Max(1, EditorNumericPrecision.RoundPresentationPixel(value));
        if (LockAspectRatio
            && _geometryPreviewStart.TryGetValue(SelectedLayer.Id, out GeometryPreviewSnapshot start)
            && start.Width > 0)
        {
            transform.Height = Math.Max(1, EditorNumericPrecision.RoundPresentationPixel(transform.Width * (start.Height / start.Width)));
        }

        NotifyInteractivePreviewChanged();
    }

    private void PreviewSelectedLayerHeight(double value)
    {
        if (SelectedLayer?.Transform is not LayerTransformModel transform)
            return;

        transform.Height = Math.Max(1, EditorNumericPrecision.RoundPresentationPixel(value));
        if (LockAspectRatio
            && _geometryPreviewStart.TryGetValue(SelectedLayer.Id, out GeometryPreviewSnapshot start)
            && start.Height > 0)
        {
            transform.Width = Math.Max(1, EditorNumericPrecision.RoundPresentationPixel(transform.Height * (start.Width / start.Height)));
        }

        NotifyInteractivePreviewChanged();
    }

    private void PreviewSelectedLayerOpacity(double value)
    {
        if (SelectedLayer?.Transform is not LayerTransformModel transform)
            return;

        transform.Opacity = EditorNumericPrecision.RoundOpacityUnit(value);
        NotifyInteractivePreviewChanged();
    }

    public TextBoxSizing ResolveTextBoxSizing(TextLayer layer)
    {
        if (_canvasTextBoxPreview
            && string.Equals(layer.Id, CanvasTextEditingLayerId, StringComparison.OrdinalIgnoreCase))
        {
            return _canvasTextBoxSizing;
        }

        if (TextScaleCatalog.IsFitBox(layer.TextFit))
            return TextBoxSizing.AutoHeight;

        return TextBoxSizingPolicy.Parse(layer.TextBoxSizing);
    }

    public bool TryGetCanvasTextBox(string layerId, out double x, out double y, out double width, out double height)
    {
        if (_canvasTextBoxPreview
            && string.Equals(layerId, CanvasTextEditingLayerId, StringComparison.OrdinalIgnoreCase))
        {
            x = _canvasTextBoxX;
            y = _canvasTextBoxY;
            width = _canvasTextBoxWidth;
            height = _canvasTextBoxHeight;
            return true;
        }

        x = y = width = height = 0;
        return false;
    }

    public void SetCanvasTextBoxPreview(string layerId, TextBoxSizingPolicy.FittedBox box, TextBoxSizing sizing)
    {
        if (!string.Equals(layerId, CanvasTextEditingLayerId, StringComparison.OrdinalIgnoreCase))
            return;

        bool same = _canvasTextBoxPreview
            && _canvasTextBoxSizing == sizing
            && !BoxDiffers(new LayerTransformModel
            {
                X = _canvasTextBoxX,
                Y = _canvasTextBoxY,
                Width = _canvasTextBoxWidth,
                Height = _canvasTextBoxHeight,
            }, box.X, box.Y, box.Width, box.Height);
        _canvasTextBoxPreview = true;
        _canvasTextBoxSizing = sizing;
        _canvasTextBoxX = box.X;
        _canvasTextBoxY = box.Y;
        _canvasTextBoxWidth = box.Width;
        _canvasTextBoxHeight = box.Height;
        if (same)
            return;

        RefreshAdornerLayout();
        NotifyCanvasTextBoxPreview();
    }

    private void ClearCanvasTextBoxPreview()
    {
        if (!_canvasTextBoxPreview && !_canvasTextBoxSizingDirty)
            return;

        _canvasTextBoxPreview = false;
        _canvasTextBoxSizingDirty = false;
        RefreshAdornerLayout();
        NotifyCanvasTextBoxPreview();
    }

    private void NotifyCanvasTextBoxPreview()
    {
        SuppressCanvasTextEditorSync = true;
        try
        {
            OnPropertyChanged(nameof(SelectedLayerX));
            OnPropertyChanged(nameof(SelectedLayerY));
            OnPropertyChanged(nameof(SelectedLayerWidth));
            OnPropertyChanged(nameof(SelectedLayerHeight));
            OnPropertyChanged(nameof(SelectedTextBoxSizing));
        }
        finally
        {
            SuppressCanvasTextEditorSync = false;
        }
    }

    private LayerTransformModel TransformForSelection(SlideLayer layer)
    {
        if (!_canvasTextBoxPreview
            || !string.Equals(layer.Id, CanvasTextEditingLayerId, StringComparison.OrdinalIgnoreCase))
        {
            return layer.Transform;
        }

        return new LayerTransformModel
        {
            X = _canvasTextBoxX,
            Y = _canvasTextBoxY,
            Width = _canvasTextBoxWidth,
            Height = _canvasTextBoxHeight,
            Rotation = layer.Transform.Rotation,
        };
    }

    private void ApplyTextBoxSizingAfterResize()
    {
        if (SelectedSlide == null)
            return;

        foreach (var (layerId, start) in _geometryPreviewStart)
        {
            if (SelectedSlide.Layers.FirstOrDefault(candidate =>
                    string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase)) is not TextLayer text)
            {
                continue;
            }

            bool widthChanged = Math.Abs(text.Transform.Width - start.Width) > 0.5;
            bool heightChanged = Math.Abs(text.Transform.Height - start.Height) > 0.5;
            TextBoxSizing sizing = TextBoxSizingPolicy.Parse(text.TextBoxSizing);
            TextBoxSizing next = sizing;
            if (sizing == TextBoxSizing.AutoWidth && heightChanged)
                next = TextBoxSizing.Fixed;
            else if (sizing == TextBoxSizing.AutoWidth && widthChanged)
                next = TextBoxSizing.AutoHeight;
            else if (sizing == TextBoxSizing.AutoHeight && heightChanged)
                next = TextBoxSizing.Fixed;

            if (next != sizing)
                text.TextBoxSizing = TextBoxSizingPolicy.ToDocument(next);

            if (next == TextBoxSizing.Fixed || (!widthChanged && !heightChanged) || MeasureTextBox == null)
                continue;

            string content = PresentationModelUtilities.ResolveTextBlock(SelectedSlide, text.TextBinding)?.Text
                ?? text.Content
                ?? string.Empty;
            if (MeasureTextBox(text, content, next) is not { } box)
                continue;

            text.Transform.X = box.X;
            text.Transform.Y = box.Y;
            text.Transform.Width = box.Width;
            text.Transform.Height = box.Height;
        }

        OnPropertyChanged(nameof(SelectedTextBoxSizing));
    }

    private void ApplyFittedTextBox(TextLayer text, string content, TextBoxSizing sizing)
    {
        if (sizing == TextBoxSizing.Fixed || MeasureTextBox == null)
            return;

        if (MeasureTextBox(text, content, sizing) is not { } box)
            return;

        text.Transform.X = box.X;
        text.Transform.Y = box.Y;
        text.Transform.Width = box.Width;
        text.Transform.Height = box.Height;
    }

    private string ReadSelectedTextContent()
    {
        if (SelectedSlide == null || SelectedLayer is not TextLayer textLayer)
            return string.Empty;

        return PresentationModelUtilities.ResolveTextBlock(SelectedSlide, textLayer.TextBinding)?.Text
            ?? textLayer.Content
            ?? string.Empty;
    }

    private bool TryPreviewTextBoxEdge(bool width, double value)
    {
        if (_interactiveGeometryPreview || !IsCanvasTextEditing || SelectedLayer is not TextLayer text)
            return false;

        if (!_canvasTextBoxPreview)
        {
            _canvasTextBoxX = text.Transform.X;
            _canvasTextBoxY = text.Transform.Y;
            _canvasTextBoxWidth = text.Transform.Width;
            _canvasTextBoxHeight = text.Transform.Height;
            _canvasTextBoxSizing = TextBoxSizingPolicy.Parse(text.TextBoxSizing);
            _canvasTextBoxPreview = true;
        }

        TextBoxSizing sizing = _canvasTextBoxSizing;
        if (width)
        {
            _canvasTextBoxWidth = value;
            if (sizing == TextBoxSizing.AutoWidth)
                sizing = TextBoxSizing.AutoHeight;
        }
        else
        {
            _canvasTextBoxHeight = value;
            if (sizing is TextBoxSizing.AutoHeight or TextBoxSizing.AutoWidth)
                sizing = TextBoxSizing.Fixed;
        }

        if (sizing != _canvasTextBoxSizing)
            _canvasTextBoxSizingDirty = true;

        _canvasTextBoxSizing = sizing;
        NotifyCanvasTextBoxPreview();
        RefitCanvasTextEditor?.Invoke();
        return true;
    }

    private void CommitTextBoxSizing(TextBoxSizing sizing)
    {
        if (IsCanvasTextEditing && SelectedLayer is TextLayer)
        {
            if (!_canvasTextBoxPreview && SelectedLayer.Transform is LayerTransformModel transform)
            {
                _canvasTextBoxX = transform.X;
                _canvasTextBoxY = transform.Y;
                _canvasTextBoxWidth = transform.Width;
                _canvasTextBoxHeight = transform.Height;
                _canvasTextBoxPreview = true;
            }

            if (_canvasTextBoxSizing != sizing)
                _canvasTextBoxSizingDirty = true;

            _canvasTextBoxSizing = sizing;
            NotifyCanvasTextBoxPreview();
            RefitCanvasTextEditor?.Invoke();
            return;
        }

        string content = ReadSelectedTextContent();
        CommitLayerMutation(layer =>
        {
            if (layer is not TextLayer text)
                return;

            text.TextBoxSizing = TextBoxSizingPolicy.ToDocument(sizing);
            ApplyFittedTextBox(text, content, sizing);
        });
        OnPropertyChanged(nameof(SelectedTextBoxSizing));
    }
}
