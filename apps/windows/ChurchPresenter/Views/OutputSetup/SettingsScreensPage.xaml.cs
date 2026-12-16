using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Output.Screens;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Views;

/// <summary>One monitor tile of the screen preview, in canvas pixels.</summary>
/// <param name="Width">Tile width.</param>
/// <param name="Height">Tile height.</param>
/// <param name="AutomationId">UI Automation id.</param>
/// <param name="AutomationName">UI Automation name.</param>
/// <param name="SlotText">One-based slot number.</param>
/// <param name="Title">Monitor name, or "Empty".</param>
/// <param name="Detail">Second line such as "Same picture"; empty for none.</param>
/// <param name="IsEmpty">True for a free slot.</param>
public sealed record PreviewTileVisual(
    double Width,
    double Height,
    string AutomationId,
    string AutomationName,
    string SlotText,
    string Title,
    string Detail,
    bool IsEmpty)
{
    /// <summary>True for a connected monitor.</summary>
    public bool IsNormal => !IsEmpty;

    /// <summary>True when <see cref="Detail"/> shows.</summary>
    public bool HasDetail => Detail.Length > 0;
}

/// <summary>One blend zone of the screen preview, in canvas pixels.</summary>
/// <param name="Width">Zone width.</param>
/// <param name="Height">Zone height.</param>
/// <param name="FadesLeft">True when the zone is on the tile's left edge, so the fade is strongest at the left.</param>
public sealed record PreviewZoneVisual(double Width, double Height, bool FadesLeft);

/// <summary>Settings > Screens: audience and stage screens, their arrangement and monitors, and links to Looks and Clear groups.</summary>
public sealed partial class SettingsScreensPage : Page
{
    private const double PreviewPadding = 16;

    // Keeps wide arrangements clear of the Identify button in the top-right corner of the preview.
    private const double PreviewSideReserve = 132;

    public SettingsViewModel ViewModel { get; }

    public ScreensConfigurationViewModel Screens { get; }

    public SettingsScreensPage()
        : this(App.Services)
    {
    }

    private SettingsScreensPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<SettingsViewModel>();
        Screens = services.GetRequiredService<ScreensConfigurationViewModel>();
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>Collapsed when the flag is true; for an x:Bind Visibility that shows on the opposite flag.</summary>
    public static Visibility HiddenWhen(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Screens.PropertyChanged += Screens_PropertyChanged;
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        await Screens.AttachAsync();
        DrawPreview();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Screens.PropertyChanged -= Screens_PropertyChanged;
        Screens.Detach();
    }

    // ── Screens ───────────────────────────────────────────────────────────────

    private async void AddAudienceScreen_Click(object sender, RoutedEventArgs e) =>
        await Screens.AddAudienceScreenAsync();

    private async void AddStageScreen_Click(object sender, RoutedEventArgs e) =>
        await Screens.AddStageScreenAsync();

    private void IdentifyScreen_Click(object sender, RoutedEventArgs e) =>
        Screens.SetIdentifying(sender is ToggleButton { IsChecked: true });

    private async void RenameScreen_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ScreenRowItem item })
            return;

        var box = new TextBox { Header = "Name", Text = item.Name, SelectionStart = 0, SelectionLength = item.Name.Length };
        AutomationProperties.SetAutomationId(box, item.NameAutomationId);
        var dialog = new ContentDialog
        {
            Title = "Rename screen",
            Content = box,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        box.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = box.Text.Trim().Length > 0;
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && box.Text.Trim() != item.Name)
            await Screens.RenameAsync(item.Id, box.Text.Trim());
    }

    private async void DeleteScreen_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ScreenRowItem item } || !item.CanDelete)
            return;

        string body = item.Kind == OutputScreenKind.Audience
            ? "Its monitor choices are removed, and its column leaves every look."
            : "Its monitor choices are removed.";
        var dialog = new ContentDialog
        {
            Title = $"Delete {item.Name}?",
            Content = new TextBlock { Text = body, TextWrapping = TextWrapping.WrapWholeWords },
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await Screens.DeleteAsync(item.Id);
    }

    private async void Arrangement_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { Tag: ScreenRowItem item } combo)
            return;

        int index = combo.SelectedIndex;
        if (index < 0 || index >= item.ArrangementTypes.Count || item.ArrangementTypes[index] == item.Arrangement.Type)
            return;

        await Screens.SetArrangementTypeAsync(item.Id, item.ArrangementTypes[index]);
    }

    private async void Rows_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (sender.Tag is not ScreenRowItem item)
            return;

        if (double.IsNaN(args.NewValue))
        {
            item.ResetControls();
            return;
        }

        int rows = (int)Math.Round(args.NewValue);
        if (rows != item.Arrangement.Rows)
            await Screens.SetArrangementAsync(item.Id, item.Arrangement with { Rows = rows });
    }

    private async void Columns_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (sender.Tag is not ScreenRowItem item)
            return;

        if (double.IsNaN(args.NewValue))
        {
            item.ResetControls();
            return;
        }

        int columns = (int)Math.Round(args.NewValue);
        if (columns != item.Arrangement.Columns)
            await Screens.SetArrangementAsync(item.Id, item.Arrangement with { Columns = columns });
    }

    private async void Overlap_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (sender.Tag is not ScreenRowItem item)
            return;

        if (double.IsNaN(args.NewValue))
        {
            item.ResetControls();
            return;
        }

        int overlap = (int)Math.Round(args.NewValue);
        if (overlap != item.Arrangement.OverlapPx)
            await Screens.SetArrangementAsync(item.Id, item.Arrangement with { OverlapPx = overlap });
    }

    private async void SlotCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { Tag: ScreenSlotRow row } || e.AddedItems.Count == 0)
            return;

        if (e.AddedItems[0] is SlotOption option && option.Key != row.CurrentKey)
            await Screens.AssignDisplayAsync(row.ScreenId, row.Slot, option.Key);
    }

    // ── Preview ───────────────────────────────────────────────────────────────

    private void Screens_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ScreensConfigurationViewModel.PreviewVersion) or nameof(ScreensConfigurationViewModel.PreviewIsMirror))
            DrawPreview();
    }

    private void PreviewCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawPreview();

    // Draws the selected screen as the audience sees it, fitted into the canvas.
    private void DrawPreview()
    {
        PreviewCanvas.Children.Clear();
        double canvasWidth = PreviewCanvas.ActualWidth;
        double canvasHeight = PreviewCanvas.ActualHeight;
        if (canvasWidth < 60 || canvasHeight < 60 || Screens.PreviewTiles.Count == 0)
            return;

        double aspect = Math.Max(0.1, Screens.PreviewAspect);
        double width = Math.Min(canvasWidth - (PreviewSideReserve * 2), (canvasHeight - (PreviewPadding * 2)) * aspect);
        double height = width / aspect;
        double left = (canvasWidth - width) / 2;
        double top = (canvasHeight - height) / 2;

        foreach (ArrangementPreviewTile tile in Screens.PreviewTiles)
            AddPreviewElement(CreateTileVisual(tile, width, height), "PreviewTileTemplate", left + (tile.X * width), top + (tile.Y * height));

        foreach (ArrangementPreviewTile tile in Screens.PreviewTiles)
        {
            foreach (PreviewBlendZone zone in tile.BlendZones)
            {
                double zoneLeft = left + ((tile.X + (zone.Left * tile.Width)) * width);
                AddPreviewElement(new PreviewZoneVisual(zone.Width * tile.Width * width, tile.Height * height, zone.Left < 0.5),"PreviewZoneTemplate", zoneLeft, top + (tile.Y * height));
            }
        }
    }

    private PreviewTileVisual CreateTileVisual(ArrangementPreviewTile tile, double width, double height)
    {
        bool empty = tile.MonitorName.Length == 0;
        string title = empty ? "Empty" : tile.MonitorName;
        string detail = Screens.PreviewIsMirror && !empty ? "Same picture" : string.Empty;
        return new PreviewTileVisual(
            Math.Max(8, tile.Width * width),
            Math.Max(8, tile.Height * height),
            $"ScreenPreviewTile_{tile.Slot}",
            $"Position {tile.Slot + 1}: {title}{(detail.Length > 0 ? ", " + detail : string.Empty)}",
            (tile.Slot + 1).ToString(),
            title,
            detail,
            empty);
    }

    private void AddPreviewElement(object content, string templateKey, double x, double y)
    {
        var host = new ContentControl
        {
            Content = content,
            ContentTemplate = (DataTemplate)Resources[templateKey],
            IsTabStop = false,
        };
        Canvas.SetLeft(host, x);
        Canvas.SetTop(host, y);
        PreviewCanvas.Children.Add(host);
    }

    // ── Navigation cards ──────────────────────────────────────────────────────

    private void Looks_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsLooksPage));

    private void Layers_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsLayersPage));

    private void ClearGroups_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsClearGroupsPage));

    private void Audio_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsAudioPage));
}
