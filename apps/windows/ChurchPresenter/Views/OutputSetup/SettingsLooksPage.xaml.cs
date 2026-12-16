using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Editor;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Views;

/// <summary>
/// Settings > Screens > Looks: a tab per Look, a gallery of audience-screen tiles, and one settings panel for the
/// selected tiles. The page only reads and writes <see cref="LooksEditorViewModel"/>.
/// </summary>
public sealed partial class SettingsLooksPage : Page
{
    // A tile slot is the item margin (8) and padding (2 × 8) around its content. The narrowest slot still fits the
    // 196 px layer stack; the widest keeps the stack from floating in a wide, empty card.
    private const double MinTileWidth = 236;
    private const double MaxTileWidth = 300;

    // Layer stack (7 layers: 242, then 30 for each more), then spacing and the name (4 + 4 + 20), theme (4 + 16), and mask (4 + 16) lines: 310, plus the
    // padding (16) and margin (8), so the selection border hugs the content.
    private const double TileExtraHeight = 92;

    private readonly Dictionary<LookListItem, SelectorBarItem> _tabs = [];

    // True while the page itself changes a selection, so the change does not echo back into the view model.
    private bool _tabSync;
    private bool _gallerySync;

    public LooksEditorViewModel ViewModel { get; }

    public SettingsLooksPage()
        : this(App.Services)
    {
    }

    private SettingsLooksPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<LooksEditorViewModel>();
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    internal static Visibility ToVisibility(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    internal static Visibility HiddenWhen(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    internal static Visibility ShowWhenNull(object? value) => value is null ? Visibility.Visible : Visibility.Collapsed;

    internal static Visibility HasText(string? value) => string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;

    // Built-in layers keep their old ids ("LooksSwitch_Slide", "LooksSwitch_LiveVideo"); a custom layer uses its own id.
    internal static string SwitchId(LayerId layer) =>
        BuiltInLayerIds.TryGetKind(layer, out OutputLayerKind kind) ? $"LooksSwitch_{kind}" : $"LooksSwitch_{layer.Value}";

    // Accent shades from light to dark, one per stack slot: the top of the output is lightest, so depth scans at a glance.
    private static readonly string[] SheetShades =
    [
        "SystemAccentColorLight3", "SystemAccentColorLight2", "SystemAccentColorLight1", "SystemAccentColor",
        "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3",
    ];

    // Seven 30 px slots of 44 px diamonds fill the 242 px stack card with an 8 px margin; the 62 px box is 9 px taller
    // than its diamond at each edge, so it starts 1 px above the slot top.
    internal static Thickness SlotMargin(double top) => new(0, top - 1, 0, 0);

    internal static Brush SheetBrush(int slot) => new SolidColorBrush(SheetColor(slot));

    // The icon is dark on a light sheet and light on a dark one, whatever the accent colour is. Past seven layers the
    // shades repeat, so every sheet keeps a different tone from its neighbours.
    internal static Brush SheetIconBrush(int slot)
    {
        Windows.UI.Color sheet = SheetColor(slot);
        double luminance = (0.2126 * sheet.R + 0.7152 * sheet.G + 0.0722 * sheet.B) / 255.0;
        return new SolidColorBrush(luminance > 0.55 ? Windows.UI.Color.FromArgb(0xE6, 0, 0, 0) : Windows.UI.Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
    }

    private static Windows.UI.Color SheetColor(int slot)
    {
        string key = SheetShades[Math.Abs(slot) % SheetShades.Length];
        return Application.Current.Resources.TryGetValue(key, out object? value) && value is Windows.UI.Color color
            ? color
            : Windows.UI.Color.FromArgb(0xFF, 0x00, 0x78, 0xD4);
    }

    // ── Lifetime ─────────────────────────────────────────────────────────────

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ActualThemeChanged += OnActualThemeChanged;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        ViewModel.Looks.CollectionChanged += Looks_CollectionChanged;
        ViewModel.Screens.CollectionChanged += Screens_CollectionChanged;
        await ViewModel.LoadAsync();
        RebuildTabs();
        UpdateTileWidth();
        SyncGallerySelection();
    }

    // The sheets take their colours when a tile is bound, so a theme change binds the tiles again. The selection is kept.
    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        _gallerySync = true;
        try
        {
            Gallery.ItemsSource = null;
            Gallery.ItemsSource = ViewModel.Screens;
        }
        finally
        {
            _gallerySync = false;
        }

        QueueGallerySync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ActualThemeChanged -= OnActualThemeChanged;
        ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        ViewModel.Looks.CollectionChanged -= Looks_CollectionChanged;
        ViewModel.Screens.CollectionChanged -= Screens_CollectionChanged;
        foreach (LookListItem look in _tabs.Keys)
            look.PropertyChanged -= Look_PropertyChanged;
        ViewModel.Detach();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(LooksEditorViewModel.SelectedLook):
                SelectTab();
                QueueGallerySync();
                break;
            case nameof(LooksEditorViewModel.StackHeight):
                UpdateTileWidth();
                break;
            case nameof(LooksEditorViewModel.HasScreens):
            case nameof(LooksEditorViewModel.SelectionTitle):
                QueueGallerySync();
                break;
        }
    }

    private void Looks_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildTabs();

    private void Screens_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateTileWidth();
        QueueGallerySync();
    }

    // ── Look tabs ────────────────────────────────────────────────────────────

    private void RebuildTabs()
    {
        _tabSync = true;
        try
        {
            foreach (LookListItem look in _tabs.Keys)
                look.PropertyChanged -= Look_PropertyChanged;
            _tabs.Clear();
            LookTabs.Items.Clear();
            foreach (LookListItem look in ViewModel.Looks)
            {
                SelectorBarItem tab = CreateTab(look);
                look.PropertyChanged += Look_PropertyChanged;
                _tabs[look] = tab;
                LookTabs.Items.Add(tab);
            }
        }
        finally
        {
            _tabSync = false;
        }

        SelectTab();
    }

    private SelectorBarItem CreateTab(LookListItem look)
    {
        var tab = new SelectorBarItem { Tag = look };
        AutomationProperties.SetAutomationId(tab, $"LookTab_{look.Id}");
        tab.DoubleTapped += async (_, _) => await RenameAsync(look);
        tab.ContextFlyout = CreateTabMenu(look);
        UpdateTab(tab, look);
        return tab;
    }

    // The tab shows only the name; the Live indicator on the right of the bar marks the live Look while it is selected.
    private static void UpdateTab(SelectorBarItem tab, LookListItem look) => tab.Text = look.Name;

    private void Look_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is LookListItem look && _tabs.TryGetValue(look, out SelectorBarItem? tab))
            UpdateTab(tab, look);
    }

    private void SelectTab()
    {
        if (ViewModel.SelectedLook is not { } look || !_tabs.TryGetValue(look, out SelectorBarItem? tab))
            return;

        _tabSync = true;
        try
        {
            LookTabs.SelectedItem = tab;
        }
        finally
        {
            _tabSync = false;
        }
    }

    private void LookTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (!_tabSync && sender.SelectedItem?.Tag is LookListItem look)
            ViewModel.SelectedLook = look;
    }

    private MenuFlyout CreateTabMenu(LookListItem look)
    {
        var makeLive = new MenuFlyoutItem { Text = "Make live", Icon = new FontIcon { Glyph = "" } };
        makeLive.Click += async (_, _) => await ViewModel.MakeLiveAsync(look);
        var rename = new MenuFlyoutItem { Text = "Rename", Icon = new FontIcon { Glyph = "" } };
        rename.Click += async (_, _) => await RenameAsync(look);
        var duplicate = new MenuFlyoutItem { Text = "Duplicate", Icon = new FontIcon { Glyph = "" } };
        duplicate.Click += async (_, _) => await ViewModel.DuplicateAsync(look);
        var delete = new MenuFlyoutItem { Text = "Delete", Icon = new FontIcon { Glyph = "" } };
        delete.Click += async (_, _) => await DeleteAsync(look);

        var menu = new MenuFlyout();
        menu.Items.Add(makeLive);
        menu.Items.Add(rename);
        menu.Items.Add(duplicate);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(delete);
        menu.Opening += (_, _) =>
        {
            makeLive.IsEnabled = !look.IsLive;
            delete.IsEnabled = ViewModel.CanDelete(look);
        };
        return menu;
    }

    private async void NewLook_Click(object sender, RoutedEventArgs e) => await ViewModel.NewLookAsync();

    private async void MakeLive_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedLook is { } look)
            await ViewModel.MakeLiveAsync(look);
    }

    private async Task RenameAsync(LookListItem look)
    {
        var box = new TextBox { Header = "Name", Text = look.Name, SelectionStart = 0, SelectionLength = look.Name.Length };
        AutomationProperties.SetAutomationId(box, "LooksRenameBox");
        var dialog = new ContentDialog
        {
            Title = "Rename look",
            Content = box,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        box.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = box.Text.Trim().Length > 0;
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && box.Text.Trim() != look.Name)
            await ViewModel.RenameAsync(look, box.Text.Trim());
    }

    private async Task DeleteAsync(LookListItem look)
    {
        var dialog = new ContentDialog
        {
            Title = $"Delete “{look.Name}”?",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await ViewModel.DeleteAsync(look);
    }

    // ── Gallery ──────────────────────────────────────────────────────────────

    private void Gallery_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_gallerySync)
            return;

        ViewModel.SetScreenSelection(Gallery.SelectedItems.Cast<LookScreenTile>().ToList());
        QueueGallerySync();
    }

    // The view model can replace an empty selection with the first screen, so the grid follows it afterwards.
    // A lambda, not a method group: CsWinRT throws InvalidCastException for a method-group DispatcherQueueHandler.
    private void QueueGallerySync() => DispatcherQueue.TryEnqueue(() => SyncGallerySelection());

    private void SyncGallerySelection()
    {
        IReadOnlyList<LookScreenTile> wanted = ViewModel.SelectedScreens;
        if (wanted.Count == Gallery.SelectedItems.Count && wanted.All(Gallery.SelectedItems.Contains))
            return;

        _gallerySync = true;
        try
        {
            Gallery.SelectedItems.Clear();
            foreach (LookScreenTile tile in wanted.Where(ViewModel.Screens.Contains))
                Gallery.SelectedItems.Add(tile);
        }
        finally
        {
            _gallerySync = false;
        }
    }

    private void Gallery_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateTileWidth();

    // The fewest columns that keep tiles at MaxTileWidth or less, but never so many that a tile is under MinTileWidth.
    // Columns fill the whole row, so the gallery has no ragged gap on the right.
    private void UpdateTileWidth()
    {
        // 8 px stays free for the vertical scroll bar.
        double available = Gallery.ActualWidth - 8;
        if (Gallery.ItemsPanelRoot is not ItemsWrapGrid panel || available <= 0)
            return;

        int fit = Math.Max(1, (int)(available / MinTileWidth));
        int columns = Math.Min(fit, Math.Max(1, (int)Math.Ceiling(available / MaxTileWidth)));
        double width = Math.Floor(available / columns);
        panel.ItemWidth = width;
        // ItemsWrapGrid sizes every tile like the first one it measures, so give it the full tile height up front.
        panel.ItemHeight = TileExtraHeight + ViewModel.StackHeight;
    }

    private void SetUpScreens_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsScreensPage));

    // ── Settings panel ───────────────────────────────────────────────────────

    // The Slide row adopts the theme picker and the Mask row the mask picker; the rows are generated, so the page places them.
    private void LayerRows_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not StackPanel { Children: [_, _, Border slot] })
            return;

        FrameworkElement? picker = ViewModel.Layers[args.Index].Layer.Value switch
        {
            BuiltInLayerIds.Slide => ThemePickerButton,
            BuiltInLayerIds.Mask => MaskPickerButton,
            _ => null,
        };
        if (picker is null)
            return;

        if (picker.Parent is Panel panel)
            panel.Children.Remove(picker);
        else if (picker.Parent is Border owner)
            owner.Child = null;
        slot.Child = picker;
    }

    private void LayerRows_ElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is StackPanel { Children: [_, _, Border { Child: FrameworkElement picker } slot] })
        {
            slot.Child = null;
            PickerStore.Children.Add(picker);
        }
    }

    // The theme picker is created each time the flyout opens, so the current choice and recent picks are fresh.
    private void ThemeFlyout_Opening(object? sender, object e)
    {
        if (sender is Flyout flyout)
            flyout.Content = CreateThemePicker(flyout);
    }

    private ThemeVariantPicker CreateThemePicker(Flyout flyout)
    {
        string current = ViewModel.SelectedThemeIds is [{ } only] ? only : string.Empty;
        var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var picker = new ThemeVariantPicker(ViewModel.Themes, ViewModel.RecentThemePicks(), current, labels);
        picker.Picked += async (_, id) =>
        {
            picker.DispatcherQueue.TryEnqueue(() => flyout.Hide());
            await ViewModel.ChooseThemeAsync(id);
        };
        picker.AddRequested += (_, _) =>
        {
            flyout.Hide();
            if (App.MainWindow is MainWindow window)
                window.NavigateToThemeLibraryPage();
        };
        return picker;
    }

    // The mask menu is filled when it opens: one radio item per mask, the current one checked.
    private void MaskMenu_Opening(object? sender, object e)
    {
        if (sender is not MenuFlyout menu)
            return;

        menu.Items.Clear();
        foreach (LookPickerOption option in ViewModel.MaskOptions)
        {
            var item = new RadioMenuFlyoutItem
            {
                Text = option.Label,
                GroupName = "LookMask",
                IsChecked = option.Id == ViewModel.SelectedMaskId,
            };
            item.Click += (_, _) => ViewModel.ChooseMask(option.Id);
            menu.Items.Add(item);
        }
    }
}
