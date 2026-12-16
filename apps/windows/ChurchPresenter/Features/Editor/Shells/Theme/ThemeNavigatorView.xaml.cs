using System.ComponentModel;

using CommunityToolkit.Mvvm.Input;

using ChurchPresenter.Features.Editor.Navigator;
using ChurchPresenter.Services.SlideCard;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Shells;

/// <summary>
/// Navigator column of the Theme shell: theme picker and theme actions in the header card, the theme slides (same group expanders as the
/// slide navigator), and the add-theme-slide footer. It holds no document state (I79): every edit goes through <see cref="ThemeShellPlugin"/>
/// and the shared view model.
/// </summary>
public sealed partial class ThemeNavigatorView : UserControl, IEditorNavigatorHost
{
    private readonly ThemeShellPlugin _plugin;
    private FrameworkElement? _activeSlideDropTarget;
    private string? _activeDragSlideId;
    private EditorWorkspaceViewModel? _watched;

    public ThemeNavigatorView(ThemeShellPlugin plugin)
    {
        _plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
        DuplicateCommand = new AsyncRelayCommand(DuplicateThemeAsync, HasTheme);
        RenameCommand = new AsyncRelayCommand(RenameThemeAsync, HasTheme);
        AspectCommand = new RelayCommand<string>(SetAspectRatio, ratio => HasTheme() && !string.IsNullOrWhiteSpace(ratio));
        ApplyCommand = new AsyncRelayCommand(ApplyToPresentationAsync, HasTheme);
        DeleteCommand = new AsyncRelayCommand(DeleteThemeAsync, HasTheme);
        AddBlankCommand = new AsyncRelayCommand(AddBlankSlideAsync, HasTheme);
        AddFromPresentationCommand = new AsyncRelayCommand(AddFromPresentationSlideAsync, CanAddFromPresentation);
        InitializeComponent();
        DataContextChanged += (_, _) => Watch();
        Loaded += (_, _) => Watch();
        Unloaded += (_, _) => Unwatch();
    }

    public EditorWorkspaceViewModel? ViewModel => DataContext as EditorWorkspaceViewModel;

    // Plain commands, so mouse, keyboard, and UI Automation Invoke all run the same code. CanExecute is raised whenever the theme changes.
    public IAsyncRelayCommand DuplicateCommand { get; }

    public IAsyncRelayCommand RenameCommand { get; }

    public IRelayCommand<string> AspectCommand { get; }

    public IAsyncRelayCommand ApplyCommand { get; }

    public IAsyncRelayCommand DeleteCommand { get; }

    public IAsyncRelayCommand AddBlankCommand { get; }

    public IAsyncRelayCommand AddFromPresentationCommand { get; }

    private bool HasTheme() => ViewModel?.Project != null;

    private bool CanAddFromPresentation() =>
        HasTheme() && App.Services.GetRequiredService<IActivePresentationService>().CurrentProject != null;

    private void RefreshCommands()
    {
        DuplicateCommand.NotifyCanExecuteChanged();
        RenameCommand.NotifyCanExecuteChanged();
        AspectCommand.NotifyCanExecuteChanged();
        ApplyCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        AddBlankCommand.NotifyCanExecuteChanged();
        AddFromPresentationCommand.NotifyCanExecuteChanged();
    }

    // A menu item reads CanExecute when its Command is set. Items bound before a theme loads keep the stale answer,
    // so each opening sets the command again and the item asks again.
    private static void ReapplyCommands(IList<MenuFlyoutItemBase> items)
    {
        foreach (MenuFlyoutItemBase entry in items)
        {
            if (entry is MenuFlyoutSubItem sub)
                ReapplyCommands(sub.Items);
            else if (entry is MenuFlyoutItem { Command: { } command } item)
            {
                item.Command = null;
                item.Command = command;
            }
        }
    }

    private void ThemeMoreFlyout_Opening(object? sender, object e)
    {
        RefreshCommands();
        if (sender is MenuFlyout flyout)
            ReapplyCommands(flyout.Items);

        string? ratio = ViewModel?.Project?.Manifest.AspectRatio;
        Aspect16x9.IsChecked = string.Equals(ratio, "16:9", StringComparison.OrdinalIgnoreCase);
        Aspect4x3.IsChecked = string.Equals(ratio, "4:3", StringComparison.OrdinalIgnoreCase);
        Aspect16x10.IsChecked = string.Equals(ratio, "16:10", StringComparison.OrdinalIgnoreCase);
    }

    private void AddSlideFlyout_Opening(object? sender, object e)
    {
        RefreshCommands();
        if (sender is MenuFlyout flyout)
            ReapplyCommands(flyout.Items);
    }

    FrameworkElement? IEditorNavigatorHost.ActiveSlideDropTarget => _activeSlideDropTarget;

    string? IEditorNavigatorHost.ActiveDragSlideId => _activeDragSlideId;

    string IEditorNavigatorHost.GroupMenuText => "Maps to slide group";

    string IEditorNavigatorHost.ClearGroupText => "Default (fallback)";

    void IEditorNavigatorHost.SyncSelection()
    {
        if (!string.IsNullOrWhiteSpace(ViewModel?.SelectedSlide?.Id))
            ViewModel.SyncSlideCardSelection();
    }

    void IEditorNavigatorHost.BeginSlideDrag(string slideId) => _activeDragSlideId = slideId;

    void IEditorNavigatorHost.EndSlideDrag() => _activeDragSlideId = null;

    void IEditorNavigatorHost.SetActiveSlideDropIndicator(FrameworkElement target, EditorSlideDropIndicator indicator)
    {
        if (indicator == EditorSlideDropIndicator.None)
        {
            ClearDropIndicator();
            return;
        }

        if (!ReferenceEquals(_activeSlideDropTarget, target))
            ClearDropIndicator();

        EditorSlideGroupExpander.ShowSlideDropIndicator(target, indicator);
        _activeSlideDropTarget = target;
    }

    void IEditorNavigatorHost.ClearActiveSlideDropIndicator() => ClearDropIndicator();

    void IEditorNavigatorHost.AssignSlideGroup(string slideId, string? section)
    {
        EditorShellDocument? document = ViewModel?.ShellDocument;
        if (document != null)
            ViewModel!.AdoptDocument(_plugin.MapSlideToGroup(document, slideId, section), "Mapped theme slide to a slide group");
    }

    private void ClearDropIndicator()
    {
        if (_activeSlideDropTarget != null)
            EditorSlideGroupExpander.ClearSlideDropIndicator(_activeSlideDropTarget);

        _activeSlideDropTarget = null;
    }

    private void SyncSelection() => ((IEditorNavigatorHost)this).SyncSelection();

    private void Watch()
    {
        Unwatch();
        _watched = ViewModel;
        if (_watched != null)
            _watched.PropertyChanged += Watched_PropertyChanged;

        RefreshPickerLabel();
        RefreshCommands();
    }

    private void Unwatch()
    {
        if (_watched != null)
            _watched.PropertyChanged -= Watched_PropertyChanged;

        _watched = null;
    }

    private void Watched_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditorWorkspaceViewModel.PresentationTitle) or nameof(EditorWorkspaceViewModel.Project))
            RefreshPickerLabel();

        if (e.PropertyName is nameof(EditorWorkspaceViewModel.Project) or nameof(EditorWorkspaceViewModel.HasProject)
            or nameof(EditorWorkspaceViewModel.DocumentKey))
            RefreshCommands();
    }

    // Every adopt goes through here, so the theme commands refresh even when the view model raises no property change.
    private void Adopt(EditorShellDocument document, string status)
    {
        ViewModel!.AdoptDocument(document, status);
        SyncSelection();
        RefreshCommands();
    }

    private void RefreshPickerLabel()
    {
        string name = ViewModel?.Project == null ? string.Empty : ViewModel.PresentationTitle;
        ThemePickerLabel.Text = string.IsNullOrWhiteSpace(name) ? "No theme" : name;
    }

    // A failed theme command must not escape an async command or an async void handler: it lights the Editor status icon (I175) and keeps the document.
    private async Task GuardAsync(Func<Task> action, string what)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ViewModel?.ReportFailure($"Could not {what}: {ex.Message}");
        }
    }

    // ---- Theme picker ----

    private async void ThemePickerButton_Click(object sender, RoutedEventArgs e) =>
        await GuardAsync(ShowThemePickerAsync, "list the themes");

    private async Task ShowThemePickerAsync()
    {
        IReadOnlyList<ThemeTemplate> themes = await _plugin.ListThemesAsync(CancellationToken.None);
        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft };
        string? current = ViewModel?.DocumentKey;
        foreach (ThemeTemplate theme in themes)
        {
            var item = new MenuFlyoutItem { Text = theme.Name, Tag = theme.Id };
            if (string.Equals(theme.Id, current, StringComparison.OrdinalIgnoreCase))
                item.Icon = new FontIcon { Glyph = "" };
            AutomationProperties.SetAutomationId(item, "ThemePick_" + theme.Id);
            string themeId = theme.Id;
            item.Command = new AsyncRelayCommand(() => SwitchThemeAsync(themeId));
            menu.Items.Add(item);
        }

        if (themes.Count > 0)
            menu.Items.Add(new MenuFlyoutSeparator());

        var create = new MenuFlyoutItem { Text = "New theme", Icon = new FontIcon { Glyph = "" } };
        AutomationProperties.SetAutomationId(create, "ThemeNavNewTheme");
        create.Command = new AsyncRelayCommand(CreateThemeAsync);
        menu.Items.Add(create);
        menu.ShowAt(ThemePickerButton);
    }

    // Flush first; the view model prompts Save/Discard/Cancel only when the document is still dirty (AUTH-005).
    private async Task<bool> LeaveCurrentThemeAsync() =>
        ViewModel == null || await ViewModel.ConfirmNavigateAwayAsync();

    private async Task SwitchThemeAsync(string themeId)
    {
        if (ViewModel == null || string.Equals(ViewModel.DocumentKey, themeId, StringComparison.OrdinalIgnoreCase))
            return;

        if (!await LeaveCurrentThemeAsync())
            return;

        await ViewModel.InitializeAsync(themeId);
        SyncSelection();
    }

    private Task CreateThemeAsync() => GuardAsync(CreateThemeCoreAsync, "create the theme");

    private async Task CreateThemeCoreAsync()
    {
        if (ViewModel == null || !await LeaveCurrentThemeAsync())
            return;

        EditorShellDocument created = await _plugin.CreateThemeAsync(ViewModel.Project?.Manifest.AspectRatio, CancellationToken.None);
        Adopt(created, "Created theme");
    }

    // ---- Theme actions menu ----

    private Task DuplicateThemeAsync() => GuardAsync(DuplicateThemeCoreAsync, "duplicate the theme");

    private async Task DuplicateThemeCoreAsync()
    {
        if (ViewModel == null || !await LeaveCurrentThemeAsync() || string.IsNullOrWhiteSpace(ViewModel.DocumentKey))
            return;

        EditorShellDocument copy = await _plugin.DuplicateThemeAsync(ViewModel.DocumentKey, CancellationToken.None);
        Adopt(copy, "Duplicated theme");
    }

    private async Task RenameThemeAsync()
    {
        EditorShellDocument? document = ViewModel?.ShellDocument;
        if (document == null)
            return;

        var nameBox = new TextBox { Text = document.Project.Manifest.Title, Header = "Theme name" };
        AutomationProperties.SetAutomationId(nameBox, "ThemeRenameBox");
        nameBox.SelectAll();
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Rename theme",
            Content = nameBox,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(nameBox.Text))
        {
            Adopt(_plugin.RenameTheme(document, nameBox.Text), "Renamed theme");
        }
    }

    // Same mutation path as the Size row: resizes the working project, normalizes slides, refreshes the canvas, and marks the document dirty.
    private void SetAspectRatio(string? ratio)
    {
        EditorWorkspaceViewModel? vm = ViewModel;
        if (vm?.Project == null || string.IsNullOrWhiteSpace(ratio))
            return;

        vm.ApplySlideSize(PresentationModelUtilities.GetBaseSlideSize(ratio));

        // The Size row names a size by its reduced ratio (1920x1200 is "8:5"). A theme keeps the ratio the user chose.
        vm.PresentationAspectRatio = ratio;
        SyncSelection();
        RefreshCommands();
    }

    private Task ApplyToPresentationAsync() => GuardAsync(ApplyToPresentationCoreAsync, "apply the theme");

    private async Task ApplyToPresentationCoreAsync()
    {
        if (ViewModel == null)
            return;

        await ViewModel.FlushPendingSaveAsync();
        EditorShellDocument? document = ViewModel.ShellDocument;
        if (document == null)
            return;

        string message;
        try
        {
            await _plugin.ApplyToOpenPresentationAsync(document, CancellationToken.None);
            message = $"Applied \"{document.Project.Manifest.Title}\" to the open presentation by slide group.";
        }
        catch (InvalidOperationException ex)
        {
            message = ex.Message;
        }

        await new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Apply to open presentation",
            Content = message,
            CloseButtonText = "OK",
        }.ShowAsync();
    }

    private Task DeleteThemeAsync() => GuardAsync(DeleteThemeCoreAsync, "delete the theme");

    private async Task DeleteThemeCoreAsync()
    {
        EditorShellDocument? document = ViewModel?.ShellDocument;
        if (document == null)
            return;

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = $"Delete theme \"{document.Project.Manifest.Title}\"?",
            Content = "The theme and all of its theme slides are removed from the library. Presentations keep their copy. This cannot be undone.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        await _plugin.DeleteThemeAsync(document.Key, CancellationToken.None);
        await ViewModel!.InitializeAsync();
        SyncSelection();
    }

    // ---- Add theme slide ----

    private async Task AddBlankSlideAsync()
    {
        EditorShellDocument? document = ViewModel?.ShellDocument;
        if (document == null)
            return;

        EditorShellDocument next = await _plugin.AddSlideAsync(document, ViewModel!.SelectedSlide?.Id, CancellationToken.None);
        Adopt(next, "Added theme slide");
    }

    private async Task AddFromPresentationSlideAsync()
    {
        EditorShellDocument? document = ViewModel?.ShellDocument;
        PresentationProject? source = App.Services.GetRequiredService<IActivePresentationService>().CurrentProject;
        if (document == null || source == null)
            return;

        var list = new ListView
        {
            MaxHeight = 360,
            SelectionMode = ListViewSelectionMode.Single,
            ItemTemplate = (DataTemplate)Resources["SourceSlideTemplate"],
        };
        AutomationProperties.SetAutomationId(list, "ThemeSourceSlidesList");
        for (int index = 0; index < source.Slides.Count; index++)
            list.Items.Add(new WorkspaceSlideCardItem(source.Slides[index], index + 1, source, SlideCardThumbnailScope.ThemesPane));

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Add from presentation slide",
            Content = list,
            PrimaryButtonText = "Add to this theme",
            SecondaryButtonText = "Create new theme",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };

        ContentDialogResult result = await dialog.ShowAsync();
        if (result == ContentDialogResult.None || list.SelectedItem is not WorkspaceSlideCardItem card)
            return;

        PresentationSlide clone = PresentationModelUtilities.CloneSlide(card.Slide);
        if (result == ContentDialogResult.Primary)
        {
            Adopt(_plugin.AddSlideFromPresentationSlide(document, clone), "Added theme slide from presentation");
            return;
        }

        if (!await LeaveCurrentThemeAsync())
            return;

        string name = string.IsNullOrWhiteSpace(clone.SectionLabel) ? "Imported Theme" : clone.SectionLabel;
        EditorShellDocument created = await _plugin.CreateThemeFromSlideAsync(
            name,
            clone,
            document.Project.Manifest.AspectRatio,
            CancellationToken.None);
        Adopt(created, "Created theme from presentation slide");
    }
}
