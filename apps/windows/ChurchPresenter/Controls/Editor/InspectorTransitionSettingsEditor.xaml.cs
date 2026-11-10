using ChurchPresenter.ViewModels;

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

public sealed class InspectorTransitionOption
{
    public required string Key { get; init; }

    public required string Name { get; init; }
}

public sealed partial class InspectorTransitionSettingsEditor : UserControl
{
    private readonly List<InspectorTransitionOption> _options = [];
    private readonly InspectorTransitionPreviewPlayer _preview;
    private bool _syncing;
    private bool _retainAfterNestedPopup;
    private EditorWorkspaceViewModel? _workspace;

    public InspectorTransitionSettingsEditor()
    {
        InitializeComponent();
        _preview = new InspectorTransitionPreviewPlayer(PreviewFrame, PreviewCard);
        DataContextChanged += OnDataContextChanged;
        DurationField.RegisterPropertyChangedCallback(PrefixedNumberField.ValueProperty, OnDurationValueChanged);
        Loaded += (_, _) => SyncFromWorkspace();
        Unloaded += (_, _) => _preview.Stop();
    }

    public event EventHandler? CloseRequested;

    internal void ResumePreview() => _preview.Resume();

    internal void StopPreview() => _preview.Stop();

    internal bool KeepHostFlyoutOpen =>
        _retainAfterNestedPopup
        || AnimationBox is { IsDropDownOpen: true }
        || EasingBox is { IsDropDownOpen: true }
        || HasPointerCaptureInSubtree(this);

    internal bool HasNestedPopup =>
        _retainAfterNestedPopup
        || AnimationBox is { IsDropDownOpen: true }
        || EasingBox is { IsDropDownOpen: true };

    public EditorWorkspaceViewModel? Workspace => DataContext as EditorWorkspaceViewModel;

    public void SyncFromWorkspace()
    {
        if (AnimationBox is null || Workspace is null)
            return;

        _syncing = true;
        try
        {
            RebuildOptions();
            string key = Workspace.SelectedSlideTransitionPickerKey;
            AnimationBox.SelectedItem = _options.FirstOrDefault(option =>
                string.Equals(option.Key, key, StringComparison.OrdinalIgnoreCase))
                ?? _options.FirstOrDefault();
            SyncFields();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnDataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (_workspace is not null)
            _workspace.PropertyChanged -= OnWorkspacePropertyChanged;

        _workspace = args.NewValue as EditorWorkspaceViewModel;
        if (_workspace is not null)
            _workspace.PropertyChanged += OnWorkspacePropertyChanged;

        SyncFromWorkspace();
    }

    private void OnWorkspacePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_syncing)
            return;

        if (e.PropertyName is nameof(EditorWorkspaceViewModel.SavedSlideTransitionPresets))
        {
            SyncFromWorkspace();
            return;
        }

        if (e.PropertyName is nameof(EditorWorkspaceViewModel.SelectedSlideTransitionPickerKey)
            or nameof(EditorWorkspaceViewModel.SelectedSlideTransitionType)
            or nameof(EditorWorkspaceViewModel.SelectedSlideTransitionLabel)
            or null)
        {
            SyncSelectionAndFields();
        }
    }

    private void SyncSelectionAndFields()
    {
        if (AnimationBox is null || Workspace is null)
            return;

        _syncing = true;
        try
        {
            string key = Workspace.SelectedSlideTransitionPickerKey;
            InspectorTransitionOption? match = _options.FirstOrDefault(option =>
                string.Equals(option.Key, key, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                SyncFromWorkspace();
                return;
            }

            if (!ReferenceEquals(AnimationBox.SelectedItem, match))
                AnimationBox.SelectedItem = match;

            SyncFields();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void RebuildOptions()
    {
        _options.Clear();
        foreach (TransitionDefinition definition in TransitionCatalog.All)
        {
            _options.Add(new InspectorTransitionOption
            {
                Key = definition.Key,
                Name = definition.Name,
            });
        }

        foreach (SavedTransitionPreset preset in Workspace?.SavedSlideTransitionPresets ?? [])
        {
            _options.Add(new InspectorTransitionOption
            {
                Key = "preset:" + preset.Id,
                Name = preset.Name,
            });
        }

        AnimationBox.ItemsSource = null;
        AnimationBox.ItemsSource = _options;
    }

    private void SyncFields()
    {
        SlideTransition? transition = Workspace?.GetSelectedSlideTransitionForPicker();
        TransitionDefinition? definition = TransitionCatalog.Find(transition?.Type);
        bool isCut = string.Equals(definition?.Key, "cut", StringComparison.OrdinalIgnoreCase);
        bool hasDirection = definition?.Params.Any(param => param.Key == "direction") == true;

        DirectionRow.Visibility = hasDirection ? Visibility.Visible : Visibility.Collapsed;
        EasingRow.Visibility = isCut ? Visibility.Collapsed : Visibility.Visible;
        DurationRow.Visibility = isCut ? Visibility.Collapsed : Visibility.Visible;

        string direction = transition?.GetParameter("direction", "fromLeft") ?? "fromLeft";
        SetDirectionButton(FromLeftButton, FromLeftIcon, direction, "fromLeft");
        SetDirectionButton(FromRightButton, FromRightIcon, direction, "fromRight");
        SetDirectionButton(FromBottomButton, FromBottomIcon, direction, "fromBottom");
        SetDirectionButton(FromTopButton, FromTopIcon, direction, "fromTop");

        string easing = transition?.Easing?.Trim() ?? string.Empty;
        ComboBoxItem? easingItem = EasingBox.Items
            .OfType<ComboBoxItem>()
            .FirstOrDefault(item => string.Equals(item.Tag as string, easing, StringComparison.OrdinalIgnoreCase));
        EasingBox.SelectedItem = easingItem ?? EasingBox.Items.OfType<ComboBoxItem>().FirstOrDefault();

        if (!isCut)
        {
            double duration = transition?.Duration > 0 ? transition.Duration : 400;
            if (Math.Abs(DurationField.Value - duration) > 0.5)
                DurationField.Value = duration;
        }

        int previewDuration = isCut ? 0 : transition is { Duration: > 0 } ? transition.Duration : 400;
        _preview.Request(
            transition?.Type,
            transition?.GetParameter("direction", "fromLeft"),
            transition?.Easing,
            previewDuration);
    }

    private void AnimationBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || Workspace is null || AnimationBox.SelectedItem is not InspectorTransitionOption option)
            return;

        if (option.Key.StartsWith("preset:", StringComparison.OrdinalIgnoreCase))
            Workspace.ApplySavedSlideTransitionPreset(option.Key["preset:".Length..]);
        else
            Workspace.ApplyCatalogSlideTransition(option.Key);
    }

    private void EasingBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || Workspace is null || EasingBox.SelectedItem is not ComboBoxItem item)
            return;

        Workspace.SetSelectedSlideTransitionEasing(item.Tag as string);
    }

    private void DirectionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_syncing || Workspace is null || sender is not FrameworkElement { Tag: string direction })
            return;

        Workspace.SetSelectedSlideTransitionDirection(direction);
    }

    private void OnDurationValueChanged(DependencyObject sender, DependencyProperty dp)
    {
        if (_syncing || Workspace is null || DurationRow.Visibility != Visibility.Visible)
            return;

        int duration = (int)Math.Round(DurationField.Value);
        if (duration < 100)
            return;

        Workspace.SetSelectedSlideTransitionDuration(duration);
    }

    private void SaveAsNewButton_Click(object sender, RoutedEventArgs e)
    {
        SaveNameRow.Visibility = Visibility.Visible;
        PresetNameBox.Focus(FocusState.Programmatic);
    }

    private async void ConfirmSaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (Workspace is null)
            return;

        string? id = await Workspace.SaveSelectedSlideTransitionPresetAsync(PresetNameBox.Text);
        if (string.IsNullOrWhiteSpace(id))
            return;

        PresetNameBox.Text = string.Empty;
        SaveNameRow.Visibility = Visibility.Collapsed;
        SyncFromWorkspace();
    }

    private void PreviewFrame_PointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) =>
        _preview.PlayFromPointer();

    private void CloseButton_Click(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);

    private void NestedComboBox_DropDownOpened(object sender, object e) =>
        _retainAfterNestedPopup = true;

    private void NestedComboBox_DropDownClosed(object sender, object e)
    {
        _retainAfterNestedPopup = true;
        DispatcherQueue.TryEnqueue(
            DispatcherQueuePriority.Low,
            () => _retainAfterNestedPopup = false);
    }

    private static void SetDirectionButton(ToggleButton button, FontIcon icon, string current, string value)
    {
        button.IsChecked = string.Equals(current, value, StringComparison.OrdinalIgnoreCase);
        string key = button.IsChecked == true
            ? "TextOnAccentFillColorPrimaryBrush"
            : "TextFillColorPrimaryBrush";
        if (Application.Current.Resources.TryGetValue(key, out object resource) && resource is Brush brush)
            icon.Foreground = brush;
    }

    private static bool HasPointerCaptureInSubtree(DependencyObject root)
    {
        if (root is UIElement { PointerCaptures.Count: > 0 })
            return true;

        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            if (HasPointerCaptureInSubtree(VisualTreeHelper.GetChild(root, index)))
                return true;
        }

        return false;
    }
}
