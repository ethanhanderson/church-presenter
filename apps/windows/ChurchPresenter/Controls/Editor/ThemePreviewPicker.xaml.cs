using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows.Input;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class ThemePreviewPicker : UserControl
{
    public static readonly DependencyProperty ThemesProperty =
        DependencyProperty.Register(
            nameof(Themes),
            typeof(object),
            typeof(ThemePreviewPicker),
            new PropertyMetadata(null, OnItemSourceChanged));

    public static readonly DependencyProperty SelectedThemeProperty =
        DependencyProperty.Register(
            nameof(SelectedTheme),
            typeof(ThemeTemplate),
            typeof(ThemePreviewPicker),
            new PropertyMetadata(null, OnSelectedChanged));

    public static readonly DependencyProperty SelectedThemeSlideProperty =
        DependencyProperty.Register(
            nameof(SelectedThemeSlide),
            typeof(ThemeTemplateSlide),
            typeof(ThemePreviewPicker),
            new PropertyMetadata(null, OnSelectedChanged));

    public static readonly DependencyProperty PlaceholderTextProperty =
        DependencyProperty.Register(
            nameof(PlaceholderText),
            typeof(string),
            typeof(ThemePreviewPicker),
            new PropertyMetadata("Theme", OnPlaceholderTextChanged));

    public static readonly DependencyProperty ShowInstanceActionsProperty =
        DependencyProperty.Register(
            nameof(ShowInstanceActions),
            typeof(bool),
            typeof(ThemePreviewPicker),
            new PropertyMetadata(false, OnInstanceActionsChanged));

    public static readonly DependencyProperty CustomizeCommandProperty =
        DependencyProperty.Register(
            nameof(CustomizeCommand),
            typeof(ICommand),
            typeof(ThemePreviewPicker),
            new PropertyMetadata(null, OnInstanceActionsChanged));

    public static readonly DependencyProperty RemoveCommandProperty =
        DependencyProperty.Register(
            nameof(RemoveCommand),
            typeof(ICommand),
            typeof(ThemePreviewPicker),
            new PropertyMetadata(null, OnInstanceActionsChanged));

    public static readonly DependencyProperty CanCustomizeProperty =
        DependencyProperty.Register(
            nameof(CanCustomize),
            typeof(bool),
            typeof(ThemePreviewPicker),
            new PropertyMetadata(false, OnInstanceActionsChanged));

    public static readonly DependencyProperty CanRemoveProperty =
        DependencyProperty.Register(
            nameof(CanRemove),
            typeof(bool),
            typeof(ThemePreviewPicker),
            new PropertyMetadata(false, OnInstanceActionsChanged));

    private readonly ObservableCollection<ThemePreviewChoice> _themeChoices = [];
    private readonly ObservableCollection<ThemePreviewChoice> _styleChoices = [];
    private INotifyCollectionChanged? _itemsListener;
    private CancellationTokenSource? _thumbnailCts;

    // Pixels of each rendered theme slide by "themeId/slideId", kept across list rebuilds so the button preview
    // can make its own display source.
    private readonly Dictionary<string, DeckThumbnailRasterBundle> _pixels = new(StringComparer.OrdinalIgnoreCase);
    private int _selectedPreviewVersion;

    // 16:9 at twice the 96 px row preview, so previews stay sharp at 200% scale without full-size rasters.
    private static readonly PixelSize PreviewRasterSize = new(192, 108);

    public ThemePreviewPicker()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            ApplyPlaceholderChrome();
            ApplyInstanceActions();
            RebuildChoices();
            _ = RenderThumbnailsAsync();
        };
        Unloaded += (_, _) =>
        {
            CancelThumbnails();
            DetachItemsListener();
            // A display source is single use: an Image that leaves the tree must not show it again when it returns.
            _selectedPreviewVersion++;
            SelectedThemePreview.Source = null;
            _pixels.Clear();
        };
    }

    public event TypedEventHandler<ThemePreviewPicker, ThemeTemplate>? ThemeChosen;

    public event TypedEventHandler<ThemePreviewPicker, ThemeTemplateSlide>? ThemeSlideChosen;

    public ObservableCollection<ThemePreviewChoice> ThemeChoices => _themeChoices;

    public ObservableCollection<ThemePreviewChoice> StyleChoices => _styleChoices;

    public object? Themes
    {
        get => GetValue(ThemesProperty);
        set => SetValue(ThemesProperty, value);
    }

    public ThemeTemplate? SelectedTheme
    {
        get => (ThemeTemplate?)GetValue(SelectedThemeProperty);
        set => SetValue(SelectedThemeProperty, value);
    }

    public ThemeTemplateSlide? SelectedThemeSlide
    {
        get => (ThemeTemplateSlide?)GetValue(SelectedThemeSlideProperty);
        set => SetValue(SelectedThemeSlideProperty, value);
    }

    public string PlaceholderText
    {
        get => (string)GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    public bool ShowInstanceActions
    {
        get => (bool)GetValue(ShowInstanceActionsProperty);
        set => SetValue(ShowInstanceActionsProperty, value);
    }

    public ICommand? CustomizeCommand
    {
        get => (ICommand?)GetValue(CustomizeCommandProperty);
        set => SetValue(CustomizeCommandProperty, value);
    }

    public ICommand? RemoveCommand
    {
        get => (ICommand?)GetValue(RemoveCommandProperty);
        set => SetValue(RemoveCommandProperty, value);
    }

    public bool CanCustomize
    {
        get => (bool)GetValue(CanCustomizeProperty);
        set => SetValue(CanCustomizeProperty, value);
    }

    public bool CanRemove
    {
        get => (bool)GetValue(CanRemoveProperty);
        set => SetValue(CanRemoveProperty, value);
    }

    public void ShowPicker(FrameworkElement? placementTarget = null) =>
        ThemePickerFlyout.ShowAt(placementTarget ?? ThemePickerButton);

    private static void OnItemSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var picker = (ThemePreviewPicker)d;
        picker.AttachItemsListener();
        picker.RebuildChoices();
        _ = picker.RenderThumbnailsAsync();
    }

    private static void OnSelectedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var picker = (ThemePreviewPicker)d;
        picker.RebuildStyleChoices();
        picker.ApplySelected();
        _ = picker.RenderThumbnailsAsync();
    }

    private static void OnPlaceholderTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ThemePreviewPicker)d).ApplyPlaceholderChrome();

    private static void OnInstanceActionsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ThemePreviewPicker)d).ApplyInstanceActions();

    private void AttachItemsListener()
    {
        DetachItemsListener();
        if (Themes is INotifyCollectionChanged listener)
        {
            _itemsListener = listener;
            listener.CollectionChanged += Items_CollectionChanged;
        }
    }

    private void DetachItemsListener()
    {
        if (_itemsListener != null)
            _itemsListener.CollectionChanged -= Items_CollectionChanged;
        _itemsListener = null;
    }

    private void Items_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RebuildChoices();
        _ = RenderThumbnailsAsync();
    }

    private void RebuildChoices()
    {
        _themeChoices.Clear();
        foreach (ThemeTemplate theme in EnumerateThemes())
        {
            var name = string.IsNullOrWhiteSpace(theme.Name) ? PlaceholderText : theme.Name;
            _themeChoices.Add(new ThemePreviewChoice(theme, name));
        }

        RebuildStyleChoices();
        ApplySelected();
    }

    private void RebuildStyleChoices()
    {
        _styleChoices.Clear();
        var theme = SelectedTheme ?? EnumerateThemes().FirstOrDefault();
        foreach (ThemeTemplateSlide slide in theme?.Slides ?? [])
        {
            if (string.IsNullOrWhiteSpace(slide.Id))
                continue;

            var name = string.IsNullOrWhiteSpace(slide.Name) ? "Style" : slide.Name!;
            _styleChoices.Add(new ThemePreviewChoice(theme, slide, name));
        }
    }

    private IEnumerable<ThemeTemplate> EnumerateThemes()
    {
        if (Themes is not IEnumerable items)
            yield break;

        foreach (var item in items)
        {
            if (item is ThemeTemplate theme && !string.IsNullOrWhiteSpace(theme.Id))
                yield return theme;
        }
    }

    private void ThemeList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not ThemePreviewChoice { Theme: { } theme })
            return;

        ThemeChosen?.Invoke(this, theme);
    }

    private void StyleList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not ThemePreviewChoice { ThemeSlide: { } slide })
            return;

        ThemeSlideChosen?.Invoke(this, slide);
    }

    private void ApplySelected()
    {
        foreach (var choice in _themeChoices)
            choice.IsSelected = string.Equals(choice.Theme?.Id, SelectedTheme?.Id, StringComparison.OrdinalIgnoreCase);

        foreach (var choice in _styleChoices)
            choice.IsSelected = string.Equals(choice.ThemeSlide?.Id, SelectedThemeSlide?.Id, StringComparison.OrdinalIgnoreCase);

        var selectedStyle = _styleChoices.FirstOrDefault(choice => choice.IsSelected);
        var selectedTheme = _themeChoices.FirstOrDefault(choice => choice.IsSelected);
        var preview = selectedStyle ?? selectedTheme;

        if (preview == null)
        {
            SelectedThemeText.Text = PlaceholderText;
            SelectedThemePreview.Source = null;
            SelectedThemePreview.Visibility = Visibility.Collapsed;
            SelectedNoThemePreview.Visibility = Visibility.Visible;
            return;
        }

        var themeName = selectedTheme?.Name ?? SelectedTheme?.Name ?? PlaceholderText;
        var styleName = selectedStyle?.Name;
        SelectedThemeText.Text = string.IsNullOrWhiteSpace(styleName)
            ? themeName
            : string.Equals(themeName, styleName, StringComparison.OrdinalIgnoreCase)
                ? themeName
                : $"{themeName} · {styleName}";
        SelectedThemePreview.Visibility = preview.ThemePreviewVisibility;
        SelectedNoThemePreview.Visibility = preview.NoThemePreviewVisibility;
        _ = ShowSelectedPreviewAsync(preview);
    }

    // The list row's source is single use (its bitmap is disposed after the first copy), so the button preview gets
    // its own source made from the cached pixels. Sharing one source between two Images fails fast in XAML.
    private async Task ShowSelectedPreviewAsync(ThemePreviewChoice preview)
    {
        int version = ++_selectedPreviewVersion;
        if (!_pixels.TryGetValue(PixelKey(preview), out DeckThumbnailRasterBundle? bundle))
        {
            // Keep the last preview while the rows render; clear it when no render pass will replace it.
            if (_thumbnailCts is null)
                SelectedThemePreview.Source = null;

            return;
        }

        ImageSource? source = await DeckThumbnailPixelSnapshot.CreateDisplaySourceAsync(
            bundle.Pixels, bundle.Width, bundle.Height, preview.ThemeSlide?.Id ?? preview.Theme?.Id);
        if (version != _selectedPreviewVersion)
            return;

        SelectedThemePreview.Source = source;
    }

    private static string PixelKey(ThemePreviewChoice choice) => $"{choice.Theme?.Id}/{choice.ThemeSlide?.Id}";

    private void ApplyPlaceholderChrome()
    {
        AutomationProperties.SetName(ThemePickerButton, PlaceholderText);
        ApplySelected();
    }

    private void ApplyInstanceActions()
    {
        if (InstanceActionsPanel == null || CustomizeButton == null || RemoveButton == null)
            return;

        InstanceActionsPanel.Visibility = ShowInstanceActions ? Visibility.Visible : Visibility.Collapsed;
        CustomizeButton.Command = CustomizeCommand;
        CustomizeButton.IsEnabled = CanCustomize;
        RemoveButton.Command = RemoveCommand;
        RemoveButton.IsEnabled = CanRemove;
    }

    private void ThemePickerFlyout_Opening(object sender, object e)
    {
        RebuildChoices();
        _ = RenderThumbnailsAsync();
    }

    private async Task RenderThumbnailsAsync()
    {
        CancelThumbnails();
        // This pass owns its source and disposes it; CancelThumbnails only cancels, because a cancelled pass
        // still reads the token when its await resumes.
        using var cts = new CancellationTokenSource();
        _thumbnailCts = cts;

        if (App.Services?.GetService<ThumbnailEngine>() is not { } engine)
        {
            ReleaseThumbnailSource(cts);
            return;
        }

        try
        {
            foreach (ThemePreviewChoice choice in _themeChoices.Concat(_styleChoices).ToList())
            {
                cts.Token.ThrowIfCancellationRequested();
                if (choice.PreviewProject is not { } project || choice.PreviewSlide is not { } slide)
                    continue;

                try
                {
                    DeckThumbnailRasterBundle bundle = await engine.RenderSlideBundleAsync(
                        project,
                        slide,
                        RenderIntent.Thumbnail,
                        targetRasterSize: PreviewRasterSize,
                        cancellationToken: cts.Token);
                    _pixels[PixelKey(choice)] = bundle;
                    choice.Thumbnail = bundle.Source;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception)
                {
                    // Leave the placeholder pattern when a theme preview fails to rasterize.
                }
            }

            if (!cts.IsCancellationRequested)
                ApplySelected();
        }
        catch (OperationCanceledException)
        {
            // A newer theme list replaced this raster pass.
        }
        finally
        {
            ReleaseThumbnailSource(cts);
        }
    }

    private void CancelThumbnails()
    {
        _thumbnailCts?.Cancel();
        _thumbnailCts = null;
    }

    // Forget the source only when no newer pass replaced it, so the field never holds a disposed source.
    private void ReleaseThumbnailSource(CancellationTokenSource cts)
    {
        if (ReferenceEquals(_thumbnailCts, cts))
            _thumbnailCts = null;
    }
}
