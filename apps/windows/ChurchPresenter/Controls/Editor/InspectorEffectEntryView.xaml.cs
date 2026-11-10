using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorEffectEntryView : UserControl
{
    private bool _hideFromEditorClose;
    private bool _ownsInteractivePreview;
    private EditorInspectorEffectRowViewModel? _row;

    public InspectorEffectEntryView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => HookRow();
        Loaded += (_, _) =>
        {
            HookRow();
            OpenPendingSettings();
        };
    }

    private void HookRow()
    {
        if (_row != null)
            _row.PropertyChanged -= OnRowPropertyChanged;

        _row = DataContext as EditorInspectorEffectRowViewModel;
        if (_row != null)
            _row.PropertyChanged += OnRowPropertyChanged;

        if (SettingsEditor != null)
            SettingsEditor.DataContext = _row;

        UpdateChrome();
    }

    private void OnRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditorInspectorEffectRowViewModel.IsSelected)
            or nameof(EditorInspectorEffectRowViewModel.IsPaintEnabled)
            or null)
        {
            UpdateChrome();
        }
    }

    private void UpdateChrome()
    {
        if (RowChrome == null)
            return;

        RowChrome.Background = _row is { IsSelected: true }
            ? Application.Current.Resources["SubtleFillColorSecondaryBrush"] as Brush ?? new SolidColorBrush(Microsoft.UI.Colors.Transparent)
            : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
    }

    private void OpenPendingSettings()
    {
        if (_row == null || SettingsFlyout == null || RowButton == null)
            return;

        EditorWorkspaceViewModel? workspace = FindWorkspace(this);
        if (workspace?.ConsumePendingEffectSettings(_row.Index) == true)
            SettingsFlyout.ShowAt(RowButton);
    }

    private void RowButton_Click(object sender, RoutedEventArgs e) => _row?.Select();

    private void VisibilityButton_Click(object sender, RoutedEventArgs e)
    {
        if (_row?.ToggleVisibleCommand.CanExecute(null) == true)
            _row.ToggleVisibleCommand.Execute(null);
    }

    private void RemoveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_row?.RemoveCommand.CanExecute(null) == true)
            _row.RemoveCommand.Execute(null);
    }

    private void SettingsFlyout_Opening(object sender, object e)
    {
        if (SettingsEditor != null)
            SettingsEditor.DataContext = _row;

        _row?.Select();
        BeginEffectSettingsPreview();
    }

    private void SettingsFlyout_Closed(object sender, object e)
    {
        _hideFromEditorClose = false;
        EndEffectSettingsPreview();
    }

    private void BeginEffectSettingsPreview()
    {
        if (FindWorkspace(this) is not EditorWorkspaceViewModel workspace)
            return;

        bool already = workspace.IsInteractiveGeometryPreview;
        workspace.BeginInteractiveGeometryPreview();
        workspace.ArmInteractiveEffectPreview(_row?.Index ?? -1);
        _ownsInteractivePreview = !already && workspace.IsInteractiveGeometryPreview;
    }

    private void EndEffectSettingsPreview()
    {
        if (!_ownsInteractivePreview)
            return;

        _ownsInteractivePreview = false;
        FindWorkspace(this)?.EndInteractiveGeometryPreview();
    }

    private void SettingsFlyout_Closing(FlyoutBase sender, FlyoutBaseClosingEventArgs args)
    {
        if (_hideFromEditorClose)
        {
            _hideFromEditorClose = false;
            return;
        }

        if (SettingsEditor?.KeepHostFlyoutOpen == true || SettingsEditor?.SuppressDismiss == true)
        {
            SettingsEditor.ClearSuppressDismiss();
            args.Cancel = true;
        }
    }

    private void SettingsEditor_CloseRequested(object? sender, EventArgs e)
    {
        _hideFromEditorClose = true;
        SettingsFlyout.Hide();
    }

    private static EditorWorkspaceViewModel? FindWorkspace(DependencyObject start)
    {
        DependencyObject? current = start;
        while (current != null)
        {
            if (current is FrameworkElement { DataContext: EditorWorkspaceViewModel workspace })
                return workspace;

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}
