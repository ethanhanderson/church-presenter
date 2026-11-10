using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Inspector;

public sealed partial class PropertiesStackView : UserControl
{
    private bool _layerSectionsWarmed;

    public PropertiesStackView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        DataContextChanged += OnDataContextChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => TryWarmLayerPropertySections();

    private void OnDataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args) =>
        TryWarmLayerPropertySections();

    private void TryWarmLayerPropertySections()
    {
        if (_layerSectionsWarmed || !IsLoaded || DataContext is not EditorWorkspaceViewModel workspace)
            return;

        _layerSectionsWarmed = true;
        workspace.WarmLayerPropertySections(() =>
        {
            double width = ActualWidth > 1 ? ActualWidth : 276;
            Width = width;
            InvalidateMeasure();
            UpdateLayout();
            ClearValue(WidthProperty);
            InvalidateMeasure();
            UpdateLayout();
        });
    }
}
