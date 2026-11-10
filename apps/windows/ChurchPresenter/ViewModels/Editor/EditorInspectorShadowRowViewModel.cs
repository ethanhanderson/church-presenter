using ChurchPresenter.Models.Documents;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

public sealed partial class EditorInspectorShadowRowViewModel : ObservableObject
{
    private readonly EditorWorkspaceViewModel _workspace;

    public EditorInspectorShadowRowViewModel(EditorWorkspaceViewModel workspace, int index)
    {
        _workspace = workspace;
        _index = index;
        BoundId = workspace.GetShadowAt(index)?.Id ?? string.Empty;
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
            OnPropertyChanged(nameof(AngleFieldAutomationId));
            OnPropertyChanged(nameof(OffsetFieldAutomationId));
            OnPropertyChanged(nameof(RadiusFieldAutomationId));
        }
    }

    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        private set => SetProperty(ref _isSelected, value);
    }

    public string FieldAutomationId => $"InspectorShadow{Index}";

    public string AngleFieldAutomationId => $"{FieldAutomationId}Angle";

    public string OffsetFieldAutomationId => $"{FieldAutomationId}Offset";

    public string RadiusFieldAutomationId => $"{FieldAutomationId}Radius";

    public string ColorText
    {
        get => GetShadow()?.Color ?? "#000000";
        set => _workspace.SetShadowColorAt(Index, value);
    }

    public double PaintOpacity
    {
        get => GetShadow()?.Opacity ?? 0.5;
        set => _workspace.SetShadowOpacityAt(Index, value);
    }

    public bool IsPaintEnabled
    {
        get => GetShadow()?.Enabled ?? false;
        set => _workspace.SetShadowEnabledAt(Index, value);
    }

    public double Angle
    {
        get => GetShadow()?.Angle ?? 135;
        set => _workspace.SetShadowAngleAt(Index, value);
    }

    public double Offset
    {
        get => GetShadow()?.Offset ?? 8;
        set => _workspace.SetShadowOffsetAt(Index, value);
    }

    public double Radius
    {
        get => GetShadow()?.Radius ?? 8;
        set => _workspace.SetShadowRadiusAt(Index, value);
    }

    [RelayCommand]
    private void Remove() => _workspace.RemoveShadowAt(Index);

    internal void Select() => _workspace.SelectShadowRow(Index);

    internal void Deselect()
    {
        if (_workspace.SelectedShadowRowIndex == Index)
            _workspace.SelectShadowRow(-1);
    }

    internal void NotifySelection() => IsSelected = _workspace.SelectedShadowRowIndex == Index;

    internal void BindIndex(int index)
    {
        Index = index;
        BoundId = GetShadow()?.Id ?? BoundId;
        NotifyAll();
        NotifySelection();
    }

    internal void NotifyAll()
    {
        OnPropertyChanged(nameof(ColorText));
        OnPropertyChanged(nameof(PaintOpacity));
        OnPropertyChanged(nameof(IsPaintEnabled));
        OnPropertyChanged(nameof(Angle));
        OnPropertyChanged(nameof(Offset));
        OnPropertyChanged(nameof(Radius));
    }

    private LayerShadowModel? GetShadow() => _workspace.GetShadowAt(Index);
}
