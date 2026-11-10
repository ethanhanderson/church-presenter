using System.Threading.Tasks;

using ChurchPresenter.Services.SlideCard;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Features.Editor;

public sealed partial class EditorWorkspacePage : Page
{
    public EditorWorkspaceViewModel ViewModel { get; }
    private bool _processingAccelerators;

    public EditorWorkspacePage()
        : this(App.Services)
    {
    }

    private EditorWorkspacePage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        InitializeComponent();
        ViewModel = services.GetRequiredService<EditorWorkspaceViewModel>();
        DataContext = ViewModel;
        Loaded += EditorWorkspacePage_Loaded;
        ActualThemeChanged += EditorWorkspacePage_ActualThemeChanged;
    }

    private void EditorWorkspacePage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        foreach (var slide in ViewModel.Slides)
            slide.NotifyThemeChromeChanged();
    }

    private async void EditorWorkspacePage_Loaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.InitializeAsync().ConfigureAwait(true);
        SlideNavigator.SyncSelection();
        InspectorPanel.LayersTreeView.SyncSelection();
        await ViewModel.WarmSlideCardsAsync().ConfigureAwait(true);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        SlideCardPageLifecycle.OnNavigatedFrom(this, ViewModel.Slides);
        base.OnNavigatedFrom(e);
    }

    protected override void OnProcessKeyboardAccelerators(ProcessKeyboardAcceleratorEventArgs args)
    {
        if (args.Handled || _processingAccelerators)
            return;

        // TryInvokeKeyboardAccelerator(this) re-enters this override; the guard
        // lets the inner call return so Page accelerators still run from a TextBox.
        _processingAccelerators = true;
        try
        {
            TryInvokeKeyboardAccelerator(args);
        }
        finally
        {
            _processingAccelerators = false;
        }
    }

    private void SaveKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.FlushNowCommand.CanExecute(null))
            ViewModel.FlushNowCommand.Execute(null);
        args.Handled = true;
    }

    private void SaveAsKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.SaveAsCommand.CanExecute(null))
            ViewModel.SaveAsCommand.Execute(null);
        args.Handled = true;
    }

    private void DuplicateKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.HasCanvasLayerSelection && ViewModel.DuplicateLayerCommand.CanExecute(null))
            ViewModel.DuplicateLayerCommand.Execute(null);
        else if (ViewModel.DuplicateSlideCommand.CanExecute(null))
            ViewModel.DuplicateSlideCommand.Execute(null);
        args.Handled = true;
    }

    private void TidyUpKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.TidyUpCommand.CanExecute(null))
            ViewModel.TidyUpCommand.Execute(null);
        args.Handled = true;
    }

    private void DistributeVerticalKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.DistributeVerticalCommand.CanExecute(null))
            ViewModel.DistributeVerticalCommand.Execute(null);
        args.Handled = true;
    }

    private void DistributeHorizontalKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.DistributeHorizontalCommand.CanExecute(null))
            ViewModel.DistributeHorizontalCommand.Execute(null);
        args.Handled = true;
    }

    private void AlignLeftKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.AlignLeftCommand.CanExecute(null))
            ViewModel.AlignLeftCommand.Execute(null);
        args.Handled = true;
    }

    private void AlignCenterKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.AlignCenterCommand.CanExecute(null))
            ViewModel.AlignCenterCommand.Execute(null);
        args.Handled = true;
    }

    private void AlignRightKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.AlignRightCommand.CanExecute(null))
            ViewModel.AlignRightCommand.Execute(null);
        args.Handled = true;
    }

    private void AlignTopKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.AlignTopCommand.CanExecute(null))
            ViewModel.AlignTopCommand.Execute(null);
        args.Handled = true;
    }

    private void AlignMiddleKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.AlignMiddleCommand.CanExecute(null))
            ViewModel.AlignMiddleCommand.Execute(null);
        args.Handled = true;
    }

    private void AlignBottomKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.AlignBottomCommand.CanExecute(null))
            ViewModel.AlignBottomCommand.Execute(null);
        args.Handled = true;
    }

    private void DeleteKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (InspectorPanel.LayersTreeView.IsRenamingLayer)
            return;

        if (InspectorPanel.LayersTreeView.IsLayersInputFocused)
        {
            InspectorPanel.LayersTreeView.DeleteSelectedLayerFromList();
            args.Handled = true;
            return;
        }

        if (ViewModel.HasSelectedLayer && ViewModel.DeleteLayerCommand.CanExecute(null))
            ViewModel.DeleteLayerCommand.Execute(null);
        else if (ViewModel.DeleteSlideCommand.CanExecute(null))
            ViewModel.DeleteSlideCommand.Execute(null);

        args.Handled = true;
    }
}
