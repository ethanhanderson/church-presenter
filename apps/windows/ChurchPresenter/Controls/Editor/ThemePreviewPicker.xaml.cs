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
        SelectedThemePreview.Source = preview.Thumbnail;
        SelectedThemePreview.Visibility = preview.ThemePreviewVisibility;
        SelectedNoThemePreview.Visibility = preview.NoThemePreviewVisibility;
    }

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
        var cts = new CancellationTokenSource();
        _thumbnailCts = cts;

        if (App.Services?.GetService<ThumbnailEngine>() is not { } engine)
            return;

        try
        {
            foreach (ThemePreviewChoice choice in _themeChoices.Concat(_styleChoices).ToList())
            {
                cts.Token.ThrowIfCancellationRequested();
                if (choice.PreviewProject is not { } project || choice.PreviewSlide is not { } slide)
                    continue;

                try
                {
                    choice.Thumbnail = await engine.RenderSlideAsync(
                        project,
                        slide,
                        RenderIntent.Thumbnail,
                        cancellationToken: cts.Token);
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
    }

    private void CancelThumbnails()
    {
        _thumbnailCts?.Cancel();
        _thumbnailCts?.Dispose();
        _thumbnailCts = null;
    }
}
