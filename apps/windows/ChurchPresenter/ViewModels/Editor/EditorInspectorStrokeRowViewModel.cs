using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

public sealed partial class EditorInspectorStrokeRowViewModel : ObservableObject
{
    private readonly EditorWorkspaceViewModel _workspace;

    public EditorInspectorStrokeRowViewModel(EditorWorkspaceViewModel workspace, int index)
    {
        _workspace = workspace;
        _index = index;
        BoundId = workspace.GetStrokeAt(index)?.Id ?? string.Empty;
    }

    internal string BoundId { get; private set; }

    private int _index;

    public int Index
    {
        get => _index;
        internal set
        {
            if (_index == value)
                return;
            _index = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FieldAutomationId));
            OnPropertyChanged(nameof(PositionFieldAutomationId));
            OnPropertyChanged(nameof(WidthFieldAutomationId));
        }
    }

    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        private set => SetProperty(ref _isSelected, value);
    }

    public string FieldAutomationId => $"InspectorStroke{Index}";

    public string PositionFieldAutomationId => $"{FieldAutomationId}Position";

    public string WidthFieldAutomationId => $"{FieldAutomationId}Width";

    public IReadOnlyList<string> StrokePositionOptions => _workspace.StrokePositionOptions;

    public IReadOnlyList<string> StrokeStyleOptions => StrokePaintOptions.StyleValues;

    public IReadOnlyList<string> StrokeWidthProfileOptions => StrokePaintOptions.WidthProfileValues;

    public string ColorText
    {
        get => _workspace.ResolveStrokeColor(Index);
        set => _workspace.SetStrokeColorAt(Index, value);
    }

    public double PaintOpacity
    {
        get => GetStroke()?.Opacity ?? 1;
        set => _workspace.SetStrokeOpacityAt(Index, value);
    }

    public bool IsPaintEnabled
    {
        get => GetStroke() is { Enabled: var enabled } ? enabled is not false : false;
        set => _workspace.SetStrokeEnabledAt(Index, value);
    }

    public string PaintKind
    {
        get => _workspace.ResolveStrokeKind(Index);
        set => _workspace.SetStrokeKindAt(Index, value);
    }

    public int SelectedStopIndex
    {
        get => _workspace.GetStrokeGradientStopIndex(Index);
        set => _workspace.SetStrokeGradientStopIndex(Index, value);
    }

    private int _previewRevision;

    public IReadOnlyList<GradientStop> GradientStopItems => GetStroke()?.Gradient?.Stops ?? [];

    public int PreviewRevision => _previewRevision;

    public double GradientAngle
    {
        get => GetStroke()?.Gradient?.Angle ?? 90;
        set => _workspace.SetStrokeGradientAngleAt(Index, value);
    }

    public double Width
    {
        get => GetStroke()?.Width ?? 1;
        set => _workspace.SetStrokeWidthAt(Index, value);
    }

    public string Position
    {
        get => GetStroke()?.Position ?? "center";
        set => _workspace.SetStrokePositionAt(Index, value);
    }

    public string Style
    {
        get => StrokePaintOptions.NormalizeStyle(GetStroke()?.Style);
        set => _workspace.SetStrokeStyleAt(Index, value);
    }

    public string Join
    {
        get => StrokePaintOptions.NormalizeJoin(GetStroke()?.Join);
        set => _workspace.SetStrokeJoinAt(Index, value);
    }

    public bool IsMiterJoin =>
        string.Equals(Join, "miter", StringComparison.Ordinal);

    public double MiterAngle
    {
        get => StrokePaintOptions.NormalizeMiterAngle(GetStroke()?.MiterAngle);
        set => _workspace.SetStrokeMiterAngleAt(Index, value);
    }

    public string WidthProfile
    {
        get => StrokePaintOptions.NormalizeWidthProfile(GetStroke()?.WidthProfile);
        set => _workspace.SetStrokeWidthProfileAt(Index, value);
    }

    public bool WidthProfileReversed
    {
        get => GetStroke()?.WidthProfileReversed is true;
        set => _workspace.SetStrokeWidthProfileReversedAt(Index, value);
    }

    [RelayCommand]
    private void Remove() => _workspace.RemoveStrokeAt(Index);

    internal void Select() => _workspace.SelectStrokeRow(Index);

    internal void Deselect()
    {
        if (_workspace.SelectedStrokeRowIndex == Index)
            _workspace.SelectStrokeRow(-1);
    }

    internal void NotifySelection() => IsSelected = _workspace.SelectedStrokeRowIndex == Index;

    [RelayCommand]
    private void AddGradientStop() => _workspace.AddStrokeGradientStopAt(Index);

    internal void AddGradientStopAt(double position) => _workspace.AddStrokeGradientStopAt(Index, position);

    internal void ReverseGradient() => _workspace.ReverseStrokeGradientAt(Index);

    internal void RotateGradient() => _workspace.RotateStrokeGradientAt(Index);

    internal void RemoveGradientStop(int stopIndex) => _workspace.RemoveStrokeGradientStopAt(Index, stopIndex);

    internal void SetGradientStopPosition(int stopIndex, double position) =>
        _workspace.SetStrokeGradientStopPositionAt(Index, stopIndex, position);

    internal void SetGradientStopOpacity(int stopIndex, double opacity) =>
        _workspace.SetStrokeGradientStopOpacityAt(Index, stopIndex, opacity);

    internal void SetGradientStopColor(int stopIndex, string hex) =>
        _workspace.SetStrokeGradientStopColorAt(Index, stopIndex, hex);

    [RelayCommand]
    private void FlipWidthProfile() => WidthProfileReversed = !WidthProfileReversed;

    [RelayCommand]
    private void MirrorWidthProfile() =>
        WidthProfile = StrokePaintOptions.MirrorWidthProfile(WidthProfile);

    internal void BindIndex(int index)
    {
        Index = index;
        BoundId = GetStroke()?.Id ?? BoundId;
        NotifyAll();
        NotifySelection();
    }

    internal void NotifyAll()
    {
        OnPropertyChanged(nameof(ColorText));
        OnPropertyChanged(nameof(PaintOpacity));
        OnPropertyChanged(nameof(IsPaintEnabled));
        OnPropertyChanged(nameof(PaintKind));
        OnPropertyChanged(nameof(SelectedStopIndex));
        OnPropertyChanged(nameof(GradientStopItems));
        OnPropertyChanged(nameof(GradientAngle));
        _previewRevision++;
        OnPropertyChanged(nameof(PreviewRevision));
        OnPropertyChanged(nameof(Width));
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(Style));
        OnPropertyChanged(nameof(Join));
        OnPropertyChanged(nameof(IsMiterJoin));
        OnPropertyChanged(nameof(MiterAngle));
        OnPropertyChanged(nameof(WidthProfile));
        OnPropertyChanged(nameof(WidthProfileReversed));
    }

    private LayerStrokeModel? GetStroke() => _workspace.GetStrokeAt(Index);
}
