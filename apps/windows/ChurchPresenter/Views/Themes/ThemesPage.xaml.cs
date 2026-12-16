using System;
using System.ComponentModel;

using ChurchPresenter.Services.SlideCard;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Views;

public sealed partial class ThemesPage : Page
{
    private bool _selectionSyncQueued;

    public ThemesViewModel ViewModel { get; }

    public ThemesPage()
        : this(App.Services)
    {
    }

    private ThemesPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<ThemesViewModel>();
        InitializeComponent();
        DataContext = ViewModel;
        Loaded += ThemesPage_Loaded;
        Unloaded += ThemesPage_Unloaded;
        ActualThemeChanged += ThemesPage_ActualThemeChanged;
    }

    /// <summary>Text shown on the theme picker button.</summary>
    public static string PickerLabel(string themeName) =>
        string.IsNullOrWhiteSpace(themeName) ? "No theme" : themeName;

    /// <summary>Segoe Fluent glyph for the object type shown in the Objects list.</summary>
    public static string LayerGlyph(SlideLayer layer) => layer switch
    {
        TextLayer => "",
        ShapeLayer => "",
        _ => "",
    };

    private void ThemesPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        foreach (var slide in ViewModel.AllSlideCards)
            slide.NotifyThemeChromeChanged();
    }

    private async void ThemesPage_Loaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        await ViewModel.InitializeAsync();
        SyncSelectionControls();
        await ViewModel.WarmSlideCardsAsync();
    }

    private void ThemesPage_Unloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        SlideCardPageLifecycle.OnNavigatedFrom(this, ViewModel.AllSlideCards);
        base.OnNavigatedFrom(e);
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ThemesViewModel.SelectedTheme)
            or nameof(ThemesViewModel.SelectedThemeSlide)
            or nameof(ThemesViewModel.SelectedLayer))
        {
            QueueSelectionSync();
        }
    }

    // Selection properties change before the card and layer collections refill, so sync after the update settles.
    private void QueueSelectionSync()
    {
        if (_selectionSyncQueued)
            return;

        _selectionSyncQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _selectionSyncQueued = false;
            SyncSelectionControls();
        });
    }

    private void SyncSelectionControls()
    {
        ThemeSlidesList.SelectedItem = ViewModel.ThemeSlideCards.FirstOrDefault(card =>
            ViewModel.SelectedThemeSlide != null
            && string.Equals(card.Slide.Id, ViewModel.SelectedThemeSlide.Id, StringComparison.OrdinalIgnoreCase));
        ThemeObjectsList.SelectedItem = ViewModel.SelectedLayer;
        EnsureInspectorTabIsValid();
    }

    private void EnsureInspectorTabIsValid()
    {
        SelectorBarItem? current = ThemeInspectorTabs.SelectedItem;
        if (ViewModel.SelectedLayer == null)
            ThemeInspectorTabs.SelectedItem = ThemeSlideTab;
        else if (ReferenceEquals(current, TextTab) && !ViewModel.HasSelectedTextLayer)
            ThemeInspectorTabs.SelectedItem = ShapeTab;
        else
            ApplyInspectorTab(current);
    }

    private void ThemeInspectorTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        ApplyInspectorTab(sender.SelectedItem);
    }

    private void ApplyInspectorTab(SelectorBarItem? selected)
    {
        ThemeSlidePanel.Visibility = ToVisibility(selected == null || ReferenceEquals(selected, ThemeSlideTab));
        ShapePanel.Visibility = ToVisibility(ReferenceEquals(selected, ShapeTab));
        TextPanel.Visibility = ToVisibility(ReferenceEquals(selected, TextTab));
    }

    private static Visibility ToVisibility(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void ThemeSlidesList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is WorkspaceSlideCardItem card)
        {
            ViewModel.SelectThemeSlideById(card.Slide.Id);
            QueueSelectionSync();
        }
    }

    private void LayersList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SlideLayer layer)
        {
            ViewModel.SelectLayerById(layer.Id);
            ThemeInspectorTabs.SelectedItem = ShapeTab;
            QueueSelectionSync();
        }
    }

    private void ThemeObjectsList_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: SlideLayer layer })
        {
            ViewModel.SelectLayerById(layer.Id);
            ObjectContextFlyout.ShowAt(ThemeObjectsList, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions
            {
                Position = e.GetPosition(ThemeObjectsList),
            });
        }
    }

    private void SourceSlidesList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is WorkspaceSlideCardItem card)
            ViewModel.SelectSourceSlideById(card.Slide.Id);
    }

    private void AddSlideFlyoutAction_Click(object sender, RoutedEventArgs e)
    {
        AddSlideFlyout.Hide();
    }

    private void ThemePickerFlyout_Opening(object? sender, object e)
    {
        ThemePickerFlyout.Items.Clear();
        foreach (ThemeTemplate theme in ViewModel.Themes)
        {
            var item = new MenuFlyoutItem { Text = theme.Name, Tag = theme.Id };
            if (ReferenceEquals(theme, ViewModel.SelectedTheme))
                item.Icon = new FontIcon { Glyph = "" };
            item.Click += ThemePickerItem_Click;
            ThemePickerFlyout.Items.Add(item);
        }

        if (ViewModel.Themes.Count > 0)
            ThemePickerFlyout.Items.Add(new MenuFlyoutSeparator());

        var create = new MenuFlyoutItem { Text = "New theme", Icon = new FontIcon { Glyph = "" } };
        create.Click += (_, _) => ViewModel.CreateThemeCommand.Execute(null);
        ThemePickerFlyout.Items.Add(create);
    }

    private void ThemePickerItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: string themeId })
        {
            ViewModel.SelectThemeById(themeId);
            QueueSelectionSync();
        }
    }

    private void ThemeMoreFlyout_Opening(object? sender, object e)
    {
        if (AspectRatioSubItem.Items.Count == 0)
        {
            foreach (string ratio in ViewModel.AspectRatioChoices)
            {
                var item = new RadioMenuFlyoutItem { Text = ratio, Tag = ratio, GroupName = "ThemeAspectRatio" };
                item.Click += AspectRatioItem_Click;
                AspectRatioSubItem.Items.Add(item);
            }
        }

        AspectRatioSubItem.IsEnabled = ViewModel.HasSelectedTheme;
        foreach (MenuFlyoutItemBase entry in AspectRatioSubItem.Items)
        {
            if (entry is RadioMenuFlyoutItem radio)
                radio.IsChecked = string.Equals(radio.Tag as string, ViewModel.ThemeAspectRatio, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void AspectRatioItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioMenuFlyoutItem { Tag: string ratio })
            ViewModel.ThemeAspectRatio = ratio;
    }

    private async void RenameTheme_Click(object sender, RoutedEventArgs e)
    {
        var nameBox = new TextBox
        {
            Text = ViewModel.ThemeName,
            Header = "Theme name",
            SelectionStart = 0,
            SelectionLength = ViewModel.ThemeName.Length,
        };
        nameBox.SetValue(Microsoft.UI.Xaml.Automation.AutomationProperties.AutomationIdProperty, "ThemeRenameBox");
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
            ViewModel.ThemeName = nameBox.Text.Trim();
    }

    private async void DeleteTheme_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = $"Delete theme \"{ViewModel.ThemeName}\"?",
            Content = "The theme and all of its theme slides are removed from the library. This cannot be undone.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.DeleteThemeCommand.Execute(null);
            QueueSelectionSync();
        }
    }
}
