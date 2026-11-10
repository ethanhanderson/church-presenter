using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

public sealed partial class EditorInspectorFillRowViewModel : ObservableObject
{
    private readonly EditorWorkspaceViewModel _workspace;

    public EditorInspectorFillRowViewModel(EditorWorkspaceViewModel workspace, int index)
    {
        _workspace = workspace;
        _index = index;
        BoundId = workspace.GetFillAt(index)?.Id ?? string.Empty;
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
        }
    }

    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        private set => SetProperty(ref _isSelected, value);
    }

    public string FieldAutomationId => $"InspectorFill{Index}";

    public string ColorText
    {
        get => _workspace.ResolveFillColor(Index);
        set => _workspace.SetFillColorAt(Index, value);
    }

    public double PaintOpacity
    {
        get => GetFill()?.Opacity ?? 1;
        set => _workspace.SetFillOpacityAt(Index, value);
    }

    public bool IsPaintEnabled
    {
        get => GetFill() is { Enabled: var enabled } ? enabled is not false : false;
        set => _workspace.SetFillEnabledAt(Index, value);
    }

    public string PaintKind
    {
        get => GetFill()?.Kind ?? "solid";
        set => _workspace.SetFillKindAt(Index, value);
    }

    public int SelectedStopIndex
    {
        get => _workspace.GetFillGradientStopIndex(Index);
        set => _workspace.SetFillGradientStopIndex(Index, value);
    }

    private int _previewRevision;

    public IReadOnlyList<GradientStop> GradientStopItems => GetFill()?.Gradient?.Stops ?? [];

    public int PreviewRevision => _previewRevision;

    public double GradientAngle
    {
        get => GetFill()?.Gradient?.Angle ?? 90;
        set => _workspace.SetFillGradientAngleAt(Index, value);
    }

    public string ImageLabel
    {
        get
        {
            string? mediaId = GetFill()?.MediaId;
            return string.IsNullOrWhiteSpace(mediaId) ? string.Empty : System.IO.Path.GetFileName(mediaId);
        }
    }

    public string ImagePath => GetFill()?.MediaId ?? string.Empty;

    [RelayCommand]
    private void Remove() => _workspace.RemoveFillAt(Index);

    internal void Select() => _workspace.SelectFillRow(Index);

    internal void Deselect()
    {
        if (_workspace.SelectedFillRowIndex == Index)
            _workspace.SelectFillRow(-1);
    }

    internal void NotifySelection() => IsSelected = _workspace.SelectedFillRowIndex == Index;

    [RelayCommand]
    private async Task PickImageAsync() => await _workspace.PickFillImageAtAsync(Index).ConfigureAwait(true);

    [RelayCommand]
    private void AddGradientStop() => _workspace.AddFillGradientStopAt(Index);

    internal void AddGradientStopAt(double position) => _workspace.AddFillGradientStopAt(Index, position);

    internal void ReverseGradient() => _workspace.ReverseFillGradientAt(Index);

    internal void RotateGradient() => _workspace.RotateFillGradientAt(Index);

    internal void RemoveGradientStop(int stopIndex) => _workspace.RemoveFillGradientStopAt(Index, stopIndex);

    internal void SetGradientStopPosition(int stopIndex, double position) =>
        _workspace.SetFillGradientStopPositionAt(Index, stopIndex, position);

    internal void SetGradientStopOpacity(int stopIndex, double opacity) =>
        _workspace.SetFillGradientStopOpacityAt(Index, stopIndex, opacity);

    internal void SetGradientStopColor(int stopIndex, string hex) =>
        _workspace.SetFillGradientStopColorAt(Index, stopIndex, hex);

    internal void BindIndex(int index)
    {
        Index = index;
        BoundId = GetFill()?.Id ?? BoundId;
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
        OnPropertyChanged(nameof(ImageLabel));
        OnPropertyChanged(nameof(ImagePath));
        _previewRevision++;
        OnPropertyChanged(nameof(PreviewRevision));
    }

    private LayerFillModel? GetFill() => _workspace.GetFillAt(Index);
}
