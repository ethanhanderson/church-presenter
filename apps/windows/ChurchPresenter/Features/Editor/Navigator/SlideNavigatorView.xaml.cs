using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.System;

namespace ChurchPresenter.Features.Editor.Navigator;

public sealed partial class SlideNavigatorView : UserControl, IEditorNavigatorHost
{
    private FrameworkElement? _activeSlideDropTarget;
    private bool _isRenamingTitle;
    private bool _committingTitleRename;
    private MenuFlyout? _titleMenu;

    public SlideNavigatorView()
    {
        InitializeComponent();
    }

    public EditorWorkspaceViewModel? ViewModel => DataContext as EditorWorkspaceViewModel;

    internal FrameworkElement? ActiveSlideDropTarget => _activeSlideDropTarget;

    FrameworkElement? IEditorNavigatorHost.ActiveSlideDropTarget => _activeSlideDropTarget;

    string? IEditorNavigatorHost.ActiveDragSlideId => ActiveDragSlideId;

    string IEditorNavigatorHost.GroupMenuText => "Group";

    string IEditorNavigatorHost.ClearGroupText => "Clear Group";

    void IEditorNavigatorHost.SyncSelection() => SyncSelection();

    void IEditorNavigatorHost.BeginSlideDrag(string slideId) => BeginSlideDrag(slideId);

    void IEditorNavigatorHost.EndSlideDrag() => EndSlideDrag();

    void IEditorNavigatorHost.SetActiveSlideDropIndicator(FrameworkElement target, EditorSlideDropIndicator indicator) =>
        SetActiveSlideDropIndicator(target, indicator);

    void IEditorNavigatorHost.ClearActiveSlideDropIndicator() => ClearActiveSlideDropIndicator();

    void IEditorNavigatorHost.AssignSlideGroup(string slideId, string? section) => ViewModel?.AssignSlideGroup(slideId, section);

    internal string? ActiveDragSlideId { get; set; }

    internal void SyncSelection()
    {
        if (string.IsNullOrWhiteSpace(ViewModel?.SelectedSlide?.Id))
            return;

        ViewModel.SyncSlideCardSelection();
    }

    internal void BeginSlideDrag(string slideId) => ActiveDragSlideId = slideId;

    internal void EndSlideDrag() => ActiveDragSlideId = null;

    internal void SetActiveSlideDropIndicator(FrameworkElement target, EditorSlideDropIndicator indicator)
    {
        if (indicator == EditorSlideDropIndicator.None)
        {
            ClearActiveSlideDropIndicator();
            return;
        }

        if (!ReferenceEquals(_activeSlideDropTarget, target))
            ClearActiveSlideDropIndicator();

        EditorSlideGroupExpander.ShowSlideDropIndicator(target, indicator);
        _activeSlideDropTarget = target;
    }

    internal void ClearActiveSlideDropIndicator()
    {
        if (_activeSlideDropTarget != null)
            EditorSlideGroupExpander.ClearSlideDropIndicator(_activeSlideDropTarget);

        _activeSlideDropTarget = null;
    }

    internal async Task PromptSlideSizeChangeAsync()
    {
        if (ViewModel?.Project == null)
            return;

        var current = PresentationSizeChoices.Create(
            "Current",
            PresentationModelUtilities.GetBaseSlideSize(ViewModel.Project.Manifest.AspectRatio, ViewModel.Project.Manifest.SlideSize).Width,
            PresentationModelUtilities.GetBaseSlideSize(ViewModel.Project.Manifest.AspectRatio, ViewModel.Project.Manifest.SlideSize).Height);
        var custom = await PresentationSizeChoices.PromptCustomAsync(this, current);
        if (custom != null)
            ViewModel.ApplySlideSize(custom.Size);
    }

    internal Task PromptPresentationDefaultTransitionAsync()
    {
        if (ViewModel == null || XamlRoot == null)
            return Task.CompletedTask;

        return ViewModel.PromptPresentationDefaultTransitionAsync(XamlRoot);
    }

    internal Task PromptPresentationInfoAsync()
    {
        if (ViewModel == null)
            return Task.CompletedTask;

        return ViewModel.ShowPresentationInfoAsync(this);
    }

    private void PresentationTitleText_Click(object sender, RoutedEventArgs e) => BeginTitleRename();

    private void PresentationTitleText_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.F2)
            return;

        BeginTitleRename();
        e.Handled = true;
    }

    private void PresentationTitleMenuButton_Click(object sender, RoutedEventArgs e)
    {
        _titleMenu ??= new MenuFlyout();
        RebuildTitleMenu(_titleMenu);
        _titleMenu.ShowAt(PresentationTitleMenuButton);
    }

    private void RebuildTitleMenu(MenuFlyout flyout)
    {
        flyout.Items.Clear();
        if (ViewModel?.Project == null)
            return;

        var renameItem = new MenuFlyoutItem { Text = "Rename" };
        renameItem.Click += (_, _) => BeginTitleRename();
        flyout.Items.Add(renameItem);

        var sizeMenu = new MenuFlyoutSubItem { Text = "Slide size" };
        PresentationSizeChoices.FillResizeSubItem(
            sizeMenu,
            BuildConfiguredScreenSizeChoices(),
            choice => ViewModel.ApplySlideSize(choice.Size),
            PromptSlideSizeChangeAsync);
        flyout.Items.Add(sizeMenu);

        var transitionItem = new MenuFlyoutItem { Text = "Default transition…" };
        transitionItem.Click += async (_, _) => await PromptPresentationDefaultTransitionAsync();
        flyout.Items.Add(transitionItem);

        flyout.Items.Add(BuildDefaultThemeMenu());
        flyout.Items.Add(BuildDestinationMenu());

        var infoItem = new MenuFlyoutItem
        {
            Text = "Presentation info…",
        };
        AutomationProperties.SetAutomationId(infoItem, "EditorPresentationInfo");
        AutomationProperties.SetName(infoItem, "Presentation info");
        infoItem.Click += async (_, _) => await PromptPresentationInfoAsync();
        flyout.Items.Add(infoItem);

        flyout.Items.Add(new MenuFlyoutSeparator());
        var saveAsItem = new MenuFlyoutItem
        {
            Text = "Save As",
            Command = ViewModel.SaveAsCommand,
        };
        flyout.Items.Add(saveAsItem);
    }

    private MenuFlyoutSubItem BuildDefaultThemeMenu()
    {
        var menu = new MenuFlyoutSubItem { Text = "Default theme" };
        if (ViewModel == null)
            return menu;

        string? currentId = ViewModel.Project?.Manifest.ThemeBinding?.ThemeId ?? ViewModel.Project?.Manifest.ThemeId;
        foreach (var theme in ViewModel.AvailableThemes)
        {
            var item = new MenuFlyoutItem { Text = theme.Name };
            if (string.Equals(theme.Id, currentId, StringComparison.OrdinalIgnoreCase))
                item.Icon = new FontIcon { Glyph = "\uE73E" };
            var themeId = theme.Id;
            item.Click += (_, _) => ViewModel.SetPresentationDefaultTheme(themeId);
            menu.Items.Add(item);
        }

        if (menu.Items.Count == 0)
            menu.Items.Add(new MenuFlyoutItem { Text = "No themes available", IsEnabled = false });

        return menu;
    }

    private MenuFlyoutSubItem BuildDestinationMenu()
    {
        var menu = new MenuFlyoutSubItem { Text = "Destination" };
        var scope = TryResolveCatalogScope();
        if (scope == null || ViewModel == null)
        {
            menu.IsEnabled = false;
            menu.Items.Add(new MenuFlyoutItem { Text = "Save the presentation first", IsEnabled = false });
            return menu;
        }

        var stack = App.Services.GetRequiredService<ChurchPresenter.Backend.Layers.ILayerStackService>().Current;
        foreach (var choice in PresentationDestinationResolver.SlideChoices(stack, scope.Value.Reference.DestinationLayerId))
            AddDestinationItem(menu, scope.Value, choice);

        return menu;
    }

    private void AddDestinationItem(
        MenuFlyoutSubItem menu,
        (string? LibraryId, string? PlaylistId, PresentationRefDto Reference) scope,
        LayerDestinationChoice choice)
    {
        var item = new MenuFlyoutItem { Text = choice.Label };
        if (choice.IsChecked)
            item.Icon = new FontIcon { Glyph = "\uE73E" };
        AutomationProperties.SetAutomationId(item, $"EditorDestinationMenu.{choice.Id}");
        item.Click += async (_, _) =>
        {
            var actions = App.Services.GetRequiredService<IPresentationItemActionService>();
            await actions.SetPresentationReferenceDestinationAsync(
                scope.LibraryId,
                scope.PlaylistId,
                scope.Reference.Path,
                choice.Id);
        };
        menu.Items.Add(item);
    }

    private (string? LibraryId, string? PlaylistId, PresentationRefDto Reference)? TryResolveCatalogScope()
    {
        if (string.IsNullOrWhiteSpace(ViewModel?.CurrentPath))
            return null;

        var catalog = App.Services.GetRequiredService<ICatalogService>();
        var content = App.Services.GetRequiredService<IContentDirectoryService>();
        string relative;
        try
        {
            relative = content.ToContentRelativePath(content.ResolvePresentationPath(ViewModel.CurrentPath));
        }
        catch
        {
            relative = ViewModel.CurrentPath.Replace('\\', '/');
        }

        foreach (var library in catalog.Catalog.Libraries)
        {
            var match = library.Presentations.FirstOrDefault(item => PathsEqual(item.Path, relative) || PathsEqual(item.Path, ViewModel.CurrentPath));
            if (match != null)
                return (library.Id, null, match);
        }

        foreach (var playlist in catalog.Catalog.Playlists)
        {
            var match = playlist.Items.FirstOrDefault(item => PathsEqual(item.Path, relative) || PathsEqual(item.Path, ViewModel.CurrentPath));
            if (match != null)
                return (null, playlist.Id, match);
        }

        return null;
    }

    private static bool PathsEqual(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            return false;

        return string.Equals(
            left.Replace('\\', '/').Trim(),
            right.Replace('\\', '/').Trim(),
            StringComparison.OrdinalIgnoreCase);
    }

    internal IReadOnlyList<PresentationSizeChoice> BuildConfiguredScreenSizeChoices() =>
        PresentationSizeChoices.FromConfiguredScreens(App.Services?.GetService<IOutputTopologyService>());

    private void BeginTitleRename()
    {
        if (_isRenamingTitle || ViewModel == null)
            return;

        _isRenamingTitle = true;
        PresentationTitleEdit.Text = ViewModel.PresentationTitle;
        PresentationTitleText.Visibility = Visibility.Collapsed;
        PresentationTitleEdit.Visibility = Visibility.Visible;
        PresentationTitleEdit.Focus(FocusState.Programmatic);
        PresentationTitleEdit.SelectAll();
    }

    private async void PresentationTitleEdit_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await CommitTitleRenameAsync();
        }
        else if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            CancelTitleRename();
        }
    }

    private async void PresentationTitleEdit_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_isRenamingTitle && !_committingTitleRename)
            await CommitTitleRenameAsync();
    }

    private async Task CommitTitleRenameAsync()
    {
        if (!_isRenamingTitle || ViewModel == null || _committingTitleRename)
            return;

        _committingTitleRename = true;
        try
        {
            var next = PresentationTitleEdit.Text?.Trim() ?? string.Empty;
            EndTitleRename();
            if (!string.IsNullOrWhiteSpace(next))
                await ViewModel.RenamePresentationFromTitleAsync(next);
        }
        finally
        {
            _committingTitleRename = false;
        }
    }

    private void CancelTitleRename() => EndTitleRename();

    private void EndTitleRename()
    {
        _isRenamingTitle = false;
        PresentationTitleEdit.Visibility = Visibility.Collapsed;
        PresentationTitleText.Visibility = Visibility.Visible;
    }
}
