#nullable enable



using System.Collections.ObjectModel;

using ChurchPresenter.Adapters.Rendering.Pipeline;
using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Backend.Output;

using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Output;
using ChurchPresenter.Services.Pipeline;



using CommunityToolkit.Mvvm.ComponentModel;



using Microsoft.UI.Xaml;
using Microsoft.UI.Dispatching;



namespace ChurchPresenter.ViewModels;



/// <summary>
/// Operator program preview surface backed by the unified output pipeline.
/// </summary>
public partial class OutputViewModel : ObservableObject
{

    private const double DefaultFrameWidth = 1920;

    private const double DefaultFrameHeight = 1080;



    private readonly ILiveSessionQueryService _liveSession;

    private readonly IProgramRenderService _renderService;

    private readonly OperatorPreviewSession _previewSession;

    private readonly IOutputTopologyService _topology;

    private readonly DispatcherQueue? _dispatcherQueue;



    private string _programTitle = string.Empty;

    private bool _isBlackout;

    private bool _isClear;

    private MirrorSurfaceView? _previewMirror;

    private string? _selectedPreviewScreenId;



    public OutputViewModel(

        ILiveSessionQueryService liveSession,

        IProgramRenderService renderService,

        OperatorPreviewSession previewSession,

        IOutputTopologyService topology)

    {

        _liveSession = liveSession ?? throw new ArgumentNullException(nameof(liveSession));

        _renderService = renderService ?? throw new ArgumentNullException(nameof(renderService));

        _previewSession = previewSession ?? throw new ArgumentNullException(nameof(previewSession));

        _topology = topology ?? throw new ArgumentNullException(nameof(topology));

        _dispatcherQueue = DispatcherQueue.GetForCurrentThread() ?? App.MainWindow?.DispatcherQueue;


        _liveSession.Changed += (_, args) => RunOnUiThread(() => RefreshFromSnapshot(args.Snapshot), "live-session-changed");

        RefreshFromSnapshot(_liveSession.Current);

        RefreshPreviewTargets();

    }

    /// <summary>Selectable output screens (audience feeds + stage) the operator preview can mirror.</summary>
    public ObservableCollection<PreviewTargetOption> PreviewTargets { get; } = [];

    /// <summary>Display name of the currently mirrored screen, shown on the preview target picker.</summary>
    public string SelectedPreviewTargetName =>
        ResolveSelectedScreen() is { } screen ? screen.Name : "Audience";

    /// <summary>Id of the currently mirrored screen, used to mark the active preview-target menu item.</summary>
    public string? SelectedPreviewScreenId => ResolveSelectedScreen()?.Id;

    /// <summary>True when more than one output screen exists, so the picker is worth showing.</summary>
    public bool HasMultiplePreviewTargets => PreviewTargets.Count > 1;

    /// <summary>Visibility of the preview-target picker (always shown so the mirrored screen is named).</summary>
    public Visibility PreviewTargetPickerVisibility => Visibility.Visible;

    /// <summary>Re-targets the operator preview to mirror the given screen and replays its latest frame.</summary>
    public void SelectPreviewTarget(string screenId)
    {
        if (string.IsNullOrWhiteSpace(screenId))
            return;

        _selectedPreviewScreenId = screenId;

        _previewSession.SetTargetScreen(screenId);
        _previewSession.NudgeCanonicalRender(screenId);
        if (_previewMirror is not null)
            _previewSession.AttachToCard(_previewMirror);

        OnPropertyChanged(nameof(SelectedPreviewTargetName));
        RefreshFrameDimensions();
    }



    public string ProgramTitle

    {

        get => _programTitle;

        private set => SetProperty(ref _programTitle, value);

    }



    public bool IsBlackout

    {

        get => _isBlackout;

        private set => SetProperty(ref _isBlackout, value);

    }



    public bool IsClear

    {

        get => _isClear;

        private set => SetProperty(ref _isClear, value);

    }



    public double FrameWidth => ResolveSelectedScreen()?.RenderSize.Width ?? DefaultFrameWidth;



    public double FrameHeight => ResolveSelectedScreen()?.RenderSize.Height ?? DefaultFrameHeight;

    /// <summary>Attaches the session-owned preview brush to the in-tree preview card mirror.</summary>
    public void AttachPreview(MirrorSurfaceView previewMirror)
    {
        ArgumentNullException.ThrowIfNull(previewMirror);

        OutputScreen? selected = ResolveSelectedScreen();
        string screenId = selected?.Id ?? "audience";
        bool isNewAnchor = !ReferenceEquals(_previewMirror, previewMirror);
        bool screenChanged = !string.Equals(_selectedPreviewScreenId, screenId, StringComparison.OrdinalIgnoreCase);

        _previewMirror = previewMirror;
        _selectedPreviewScreenId = screenId;

        _previewSession.SetTargetScreen(screenId);
        _previewSession.AttachToCard(previewMirror);
        _previewSession.NotifyPreviewSurfaceReady();
        Hosting.ShowNavigationDiagnostics.Log(
            "PreviewSession.Attach",
            $"screen={screenId} newAnchor={isNewAnchor}");

        if (!isNewAnchor && !screenChanged)
            return;

        SchedulePreviewPipelineRefresh();
    }

    /// <summary>Rebinds an already-attached preview mirror after layout or topology changes.</summary>
    public void RepositionPreview(MirrorSurfaceView previewMirror)
    {
        ArgumentNullException.ThrowIfNull(previewMirror);
        if (_previewMirror is null || !ReferenceEquals(_previewMirror, previewMirror))
        {
            AttachPreview(previewMirror);
            return;
        }

        _previewSession.AttachToCard(previewMirror);
        _previewSession.NotifyPreviewSurfaceReady();
    }

    /// <summary>Clears the preview card fill when Show leaves the frame.</summary>
    public void DetachPreviewPage(MirrorSurfaceView previewMirror)
    {
        ArgumentNullException.ThrowIfNull(previewMirror);
        if (!ReferenceEquals(_previewMirror, previewMirror))
            return;

        _previewMirror = null;
        _previewSession.DetachFromCard();
        Hosting.ShowNavigationDiagnostics.Log(
            "PreviewSession.DetachPage",
            string.Empty);
    }



    private void RefreshFromSnapshot(LiveSessionQuerySnapshot snapshot)

    {

        ProgramTitle = BuildProgramTitle(snapshot);

        IsBlackout = snapshot.ActiveLayers.Any(static layer =>

            layer.Role == OutputLayerKind.Mask && layer.IsLive);

        IsClear = snapshot.ActiveLayers.All(static layer => !layer.IsLive);

        RefreshFrameDimensions();

    }



    private void RefreshFrameDimensions()
    {
        OnPropertyChanged(nameof(FrameWidth));
        OnPropertyChanged(nameof(FrameHeight));
        if (_previewMirror is not null)
            _previewSession.AttachToCard(_previewMirror);
    }

    private void SchedulePreviewPipelineRefresh()
    {
        if (!string.IsNullOrWhiteSpace(_selectedPreviewScreenId))
            _previewSession.NudgeCanonicalRender(_selectedPreviewScreenId);
    }

    private void RefreshPreviewTargets()
    {
        var screens = _topology.GetSnapshot().Screens;
        List<PreviewTargetOption> options = screens.Values
            .OrderBy(static screen => screen.Kind)
            .ThenBy(static screen => screen.Name, StringComparer.OrdinalIgnoreCase)
            .Select(static screen => new PreviewTargetOption(screen.Id, screen.Name, screen.Kind))
            .ToList();

        bool changed = options.Count != PreviewTargets.Count
            || options.Where((option, index) => !option.Equals(PreviewTargets[index])).Any();
        if (changed)
        {
            PreviewTargets.Clear();
            foreach (PreviewTargetOption option in options)
                PreviewTargets.Add(option);
            OnPropertyChanged(nameof(HasMultiplePreviewTargets));
            OnPropertyChanged(nameof(PreviewTargetPickerVisibility));
        }

        // Fall back to a valid target if the selected screen disappeared from the topology.
        string? previousScreenId = _selectedPreviewScreenId;
        if (_selectedPreviewScreenId == null
            || !options.Any(option => string.Equals(option.ScreenId, _selectedPreviewScreenId, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedPreviewScreenId = ResolveMainScreen()?.Id;
            OnPropertyChanged(nameof(SelectedPreviewTargetName));
        }

        if (!string.Equals(previousScreenId, _selectedPreviewScreenId, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(_selectedPreviewScreenId))
        {
            _previewSession.SetTargetScreen(_selectedPreviewScreenId);
            _previewSession.NudgeCanonicalRender(_selectedPreviewScreenId);
            if (_previewMirror is not null)
                _previewSession.AttachToCard(_previewMirror);
        }
    }

    private void RunOnUiThread(Action action, string reason)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (_dispatcherQueue == null || _dispatcherQueue.HasThreadAccess)
        {
            action();
            return;
        }

        _ = reason;
        _ = _dispatcherQueue.TryEnqueue(() => action());
    }



    private OutputScreen? ResolveMainScreen()
    {
        return _topology.GetSnapshot().Screens.Values
            .FirstOrDefault(static screen => screen.Kind == OutputScreenKind.Audience)
            ?? _topology.GetSnapshot().Screens.Values.FirstOrDefault();
    }

    private OutputScreen? ResolveSelectedScreen()
    {
        var screens = _topology.GetSnapshot().Screens;
        if (_selectedPreviewScreenId != null
            && screens.TryGetValue(_selectedPreviewScreenId, out OutputScreen? selected))
        {
            return selected;
        }

        return ResolveMainScreen();
    }



    private static string BuildProgramTitle(LiveSessionQuerySnapshot snapshot)

    {

        LiveLayerStateQuery? slideLayer = snapshot.ActiveLayers.FirstOrDefault(static layer =>

            layer.Role == OutputLayerKind.Slide && layer.IsLive);

        if (slideLayer == null)

            return string.Empty;



        return FirstNonEmpty(slideLayer.PayloadName, slideLayer.PayloadPresentationPath, slideLayer.PayloadSlideId);

    }



    private static string FirstNonEmpty(params string?[] values) =>

        values.FirstOrDefault(static value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;

}



/// <summary>A selectable output screen the operator preview can mirror.</summary>
public sealed record PreviewTargetOption(string ScreenId, string Name, OutputScreenKind Kind)
{
    /// <summary>True when this option mirrors a stage screen.</summary>
    public bool IsStage => Kind == OutputScreenKind.Stage;
}


