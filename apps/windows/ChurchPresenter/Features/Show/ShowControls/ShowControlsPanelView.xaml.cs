using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show.ShowControls;

public sealed partial class ShowControlsPanelView : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ShowViewModel),
        typeof(ShowControlsPanelView),
        new PropertyMetadata(null));

    public ShowControlsPanelView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private ShowViewModel? _attached;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _attached = ViewModel;
        _attached?.AttachTimersView();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _attached?.DetachTimersView();
        _attached = null;
    }

    public ShowViewModel? ViewModel
    {
        get => (ShowViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    private bool _macroEditorOpen;

    // Opens the full macro editor (C808) from the Macros panel (C825), on the asked macro when there is one. The editor saves only through
    // its session (I172); closing never saves. The panel watches the library, so it shows the edits without a reload. Only one ContentDialog
    // can be open, so a second request while the editor is open does nothing. An async void handler must never throw into the dispatcher.
    private async void MacrosPanel_OpenEditorRequested(object? sender, string? macroId)
    {
        if (ViewModel is not { } show || _macroEditorOpen)
            return;

        _macroEditorOpen = true;
        try
        {
            await Macros.MacroEditorDialog.ShowAsync(this, show.CreateMacroEditor(), macroId);
        }
        catch (Exception ex)
        {
            show.ReportAlert(OperatorAlertArea.ShowControls, OperatorAlert.Failure($"Macro editor failed: {ex.Message}"));
        }
        finally
        {
            _macroEditorOpen = false;
        }
    }
}
