using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.ViewModels;

public sealed class EditorSlideNavigatorViewModel : ObservableObject
{
    private readonly EditorWorkspaceViewModel _workspace;

    public EditorSlideNavigatorViewModel(EditorWorkspaceViewModel workspace)
    {
        _workspace = workspace;
        _workspace.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(EditorWorkspaceViewModel.SlideGroups)
                or nameof(EditorWorkspaceViewModel.HasProject)
                or nameof(EditorWorkspaceViewModel.PresentationTitle))
            {
                OnPropertyChanged(nameof(SlideGroups));
                OnPropertyChanged(nameof(HasProject));
                OnPropertyChanged(nameof(PresentationTitle));
            }
        };
    }

    public System.Collections.ObjectModel.ObservableCollection<EditorSlideGroupItem> SlideGroups => _workspace.SlideGroups;

    public bool HasProject => _workspace.HasProject;

    public string PresentationTitle => _workspace.PresentationTitle;

    public CommunityToolkit.Mvvm.Input.IRelayCommand AddSlideCommand => _workspace.AddSlideCommand;
}

public sealed class EditorLayersViewModel : ObservableObject
{
    private readonly EditorWorkspaceViewModel _workspace;

    public EditorLayersViewModel(EditorWorkspaceViewModel workspace)
    {
        _workspace = workspace;
        _workspace.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(EditorWorkspaceViewModel.FilteredLayers)
                or nameof(EditorWorkspaceViewModel.LayerSearchFilter))
            {
                OnPropertyChanged(nameof(FilteredLayers));
                OnPropertyChanged(nameof(LayerSearchFilter));
            }
        };
    }

    public IEnumerable<ChurchPresenter.Models.Documents.SlideLayer> FilteredLayers => _workspace.FilteredLayers;

    public string LayerSearchFilter
    {
        get => _workspace.LayerSearchFilter;
        set => _workspace.LayerSearchFilter = value;
    }
}

public sealed class EditorPropertiesViewModel : ObservableObject
{
    private readonly EditorWorkspaceViewModel _workspace;

    public EditorPropertiesViewModel(EditorWorkspaceViewModel workspace) => _workspace = workspace;

    public EditorWorkspaceViewModel Workspace => _workspace;
}
