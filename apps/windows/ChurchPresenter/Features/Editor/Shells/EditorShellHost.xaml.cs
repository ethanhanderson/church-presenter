using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace ChurchPresenter.Features.Editor.Shells;

/// <summary>
/// Shared Editor view chrome: navigator slot (from the plugin), canvas host, layers panel, and inspector, plus the Editor keyboard accelerators.
/// Both Editor pages host one. It reads <c>EditorWorkspaceViewModel.Capabilities</c> (through the bound views) to hide sections and never checks the shell kind.
/// </summary>
public sealed partial class EditorShellHost : UserControl
{
    // Column 0 holds the navigator panel plus its 8 DIP outer margin.
    private const double DefaultNavigatorColumnWidth = 268;
    private const double MinNavigatorColumnWidth = 208;
    private const double MaxNavigatorColumnWidth = 488;

    private EditorWorkspaceViewModel? _viewModel;
    private bool _processingAccelerators;
    private double _navigatorDragStartWidth = DefaultNavigatorColumnWidth;

    public EditorShellHost()
    {
        InitializeComponent();
        NavigatorSplitter.DragStarted += (_, _) => _navigatorDragStartWidth = HostRoot.ColumnDefinitions[0].ActualWidth;
        NavigatorSplitter.DragDelta += (_, delta) => ApplyNavigatorColumnWidth(_navigatorDragStartWidth + delta);
        NavigatorSplitter.ResetRequested += (_, _) => ApplyNavigatorColumnWidth(DefaultNavigatorColumnWidth);
    }

    /// <summary>
    /// Requires: <paramref name="viewModel"/> has the same <paramref name="plugin"/> attached through <c>AttachShell</c>.
    /// Ensures: puts the plugin navigator content in the navigator slot and binds the shared canvas, layers panel, and inspector to the view model.
    /// </summary>
    public void Attach(EditorWorkspaceViewModel viewModel, IEditorShellPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(plugin);
        _viewModel = viewModel;
        DataContext = viewModel;
        NavigatorSlot.Content = plugin.CreateNavigatorContent(viewModel);
    }

    /// <summary>
    /// Plays the first-open entrance of the page that hosts this shell (I176): the navigator from the left, the inspector from the
    /// right, and the canvas slides up. All three wait for <paramref name="contentReady"/>, the page's first document load.
    /// Requires: called from the page constructor, before the first frame.
    /// </summary>
    internal void RunFirstOpenEntrance(string pageKey, Task contentReady) =>
        Controls.Common.ContentEntrance.RunOnFirstOpen(
            pageKey,
            new Controls.Common.EntranceRegion(NavigatorPanel, Controls.Common.EntranceEdge.Left, contentReady),
            new Controls.Common.EntranceRegion(CanvasPanel, Controls.Common.EntranceEdge.Bottom, contentReady),
            new Controls.Common.EntranceRegion(InspectorColumn, Controls.Common.EntranceEdge.Right, contentReady));

    /// <summary>Ensures: re-syncs the slide list and layers tree selection after a document load.</summary>
    public void SyncSelection()
    {
        if (!string.IsNullOrWhiteSpace(_viewModel?.SelectedSlide?.Id))
            _viewModel.SyncSlideCardSelection();

        InspectorPanel.LayersTreeView.SyncSelection();
    }

    private void ApplyNavigatorColumnWidth(double width) =>
        HostRoot.ColumnDefinitions[0].Width = new GridLength(
            Math.Clamp(width, MinNavigatorColumnWidth, MaxNavigatorColumnWidth),
            GridUnitType.Pixel);

    protected override void OnProcessKeyboardAccelerators(ProcessKeyboardAcceleratorEventArgs args)
    {
        if (args.Handled || _processingAccelerators)
            return;

        // TryInvokeKeyboardAccelerator(this) re-enters this override; the guard
        // lets the inner call return so the accelerators still run from a TextBox.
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

    private static void Run(Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args, CommunityToolkit.Mvvm.Input.IRelayCommand? command)
    {
        if (command != null && command.CanExecute(null))
            command.Execute(null);
        args.Handled = true;
    }

    private void SaveKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.FlushNowCommand);

    private void SaveAsKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.SaveAsCommand);

    private void DuplicateKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_viewModel == null)
            return;

        Run(args, _viewModel.HasCanvasLayerSelection && _viewModel.DuplicateLayerCommand.CanExecute(null)
            ? _viewModel.DuplicateLayerCommand
            : _viewModel.DuplicateSlideCommand);
    }

    private void TidyUpKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.TidyUpCommand);

    private void DistributeVerticalKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.DistributeVerticalCommand);

    private void DistributeHorizontalKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.DistributeHorizontalCommand);

    private void AlignLeftKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.AlignLeftCommand);

    private void AlignCenterKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.AlignCenterCommand);

    private void AlignRightKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.AlignRightCommand);

    private void AlignTopKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.AlignTopCommand);

    private void AlignMiddleKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.AlignMiddleCommand);

    private void AlignBottomKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        Run(args, _viewModel?.AlignBottomCommand);

    private void DeleteKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_viewModel == null || InspectorPanel.LayersTreeView.IsRenamingLayer)
            return;

        if (InspectorPanel.LayersTreeView.IsLayersInputFocused)
        {
            InspectorPanel.LayersTreeView.DeleteSelectedLayerFromList();
            args.Handled = true;
            return;
        }

        Run(args, _viewModel.HasSelectedLayer && _viewModel.DeleteLayerCommand.CanExecute(null)
            ? _viewModel.DeleteLayerCommand
            : _viewModel.DeleteSlideCommand);
    }
}
