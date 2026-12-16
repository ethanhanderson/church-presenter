using System;
using System.Linq;
using System.Threading.Tasks;

using ChurchPresenter.Features.Show.MediaDrawer;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace ChurchPresenter.Features.Show.Deck;

public sealed partial class ShowDeckContentPresenter : UserControl
{
    internal const int MaxTopLevelThemeMenuItems = 8;

    private readonly IPresentationProjectService _projects;
    private readonly IPresentationItemActionService _presentationActions;
    private readonly IThemeLibraryService _themeLibrary;
    private readonly IThemeApplicationService _themeApplier;
    private readonly ISettingsService _settings;
    private readonly IBundleAssetCacheService _assetCache;
    private readonly IQuickEditTextLayerService _quickEditTextLayers;
    private readonly ISlideItemActionService _slideItemActions;
    private readonly ISlideClipboardService _slideClipboard;
    private readonly ISlideTextStyleClipboardService _textStyleClipboard;
    private readonly IMediaLibraryService _mediaLibrary;
    private readonly IShowTimerService _timers;
    private readonly ILogger<ShowDeckContentPresenter> _logger;

    internal Flyout? _activeQuickEditFlyout;
    internal Flyout? _transitionFlyout;
    internal TransitionPickerDialogContent? _transitionFlyoutContent;
    internal Button? _transitionFlyoutRemoveButton;
    internal ShowPresentationDeckSection? _autoAdvanceFlyoutSection;
    internal ShowSlideDeckItem? _contextMenuSlideItem;
    internal FrameworkElement? _contextMenuSlideTarget;

    private bool _navigationFrozen;
    private string _lastSurfaceBindingSignature = string.Empty;
    private SingleDeckSurface _loadedSingleDeckSurfaces;

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ShowViewModel),
        typeof(ShowDeckContentPresenter),
        new PropertyMetadata(null, OnViewModelChanged));

    public static readonly DependencyProperty ContentModeProperty = DependencyProperty.Register(
        nameof(ContentMode),
        typeof(ShowDeckContentMode),
        typeof(ShowDeckContentPresenter),
        new PropertyMetadata(ShowDeckContentMode.Home, OnSurfacePropertyChanged));

    public static readonly DependencyProperty DragPreviewHostProperty = DependencyProperty.Register(
        nameof(DragPreviewHost),
        typeof(Grid),
        typeof(ShowDeckContentPresenter),
        new PropertyMetadata(null));

    public ShowDeckContentPresenter()
    {
        InitializeComponent();

        var services = App.Services;
        _projects = services.GetRequiredService<IPresentationProjectService>();
        _presentationActions = services.GetRequiredService<IPresentationItemActionService>();
        _themeLibrary = services.GetRequiredService<IThemeLibraryService>();
        _themeApplier = services.GetRequiredService<IThemeApplicationService>();
        _settings = services.GetRequiredService<ISettingsService>();
        _assetCache = services.GetRequiredService<IBundleAssetCacheService>();
        _quickEditTextLayers = services.GetRequiredService<IQuickEditTextLayerService>();
        _slideItemActions = services.GetRequiredService<ISlideItemActionService>();
        _slideClipboard = services.GetRequiredService<ISlideClipboardService>();
        _textStyleClipboard = services.GetRequiredService<ISlideTextStyleClipboardService>();
        _mediaLibrary = services.GetRequiredService<IMediaLibraryService>();
        _timers = services.GetRequiredService<IShowTimerService>();
        _logger = services.GetRequiredService<ILogger<ShowDeckContentPresenter>>();
    }

    public ShowViewModel? ViewModel
    {
        get => (ShowViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public ShowDeckContentMode ContentMode
    {
        get => (ShowDeckContentMode)GetValue(ContentModeProperty);
        set => SetValue(ContentModeProperty, value);
    }

    public Grid? DragPreviewHost
    {
        get => (Grid?)GetValue(DragPreviewHostProperty);
        set => SetValue(DragPreviewHostProperty, value);
    }

    public Control? KeyboardFocusTarget
    {
        get => (Control?)GetValue(KeyboardFocusTargetProperty);
        set => SetValue(KeyboardFocusTargetProperty, value);
    }

    public static readonly DependencyProperty KeyboardFocusTargetProperty = DependencyProperty.Register(
        nameof(KeyboardFocusTarget),
        typeof(Control),
        typeof(ShowDeckContentPresenter),
        new PropertyMetadata(null));

    internal ShowViewModel Vm => ViewModel ?? throw new InvalidOperationException($"{nameof(ViewModel)} is not set.");

    public bool IsHomeSurface => ContentMode == ShowDeckContentMode.Home;

    public bool IsBrowseSurface => ContentMode == ShowDeckContentMode.Browse;

    public bool IsPresentationSurface => ContentMode == ShowDeckContentMode.Presentation;

    public bool IsDeckContentSurface => !IsHomeSurface;

    public bool ShowHomeSourcesEmpty =>
        IsHomeSurface && ViewModel?.ShowPresentationSourcesEmpty == true;

    public bool ShowHomeSelectPrompt =>
        IsHomeSurface && ViewModel?.ShowPresentationHomePrompt == true;

    public bool ShowBrowseStackSurface =>
        IsBrowseSurface && ViewModel?.ShowBrowseStack == true;

    public bool ShowBrowseStackEmptySurface =>
        IsBrowseSurface && ViewModel?.ShowBrowseStackEmpty == true;

    public bool ShowSingleDeckStandardThumbnail =>
        IsPresentationSurface && ViewModel?.ShowSingleDeckStandardThumbnail == true;

    public bool ShowSingleDeckStandardText =>
        IsPresentationSurface && ViewModel?.ShowSingleDeckStandardText == true;

    public bool ShowSingleDeckStandardList =>
        IsPresentationSurface && ViewModel?.ShowSingleDeckStandardList == true;

    public bool ShowSingleDeckLyricGroupHeaderThumbnail =>
        IsPresentationSurface && ViewModel?.ShowSingleDeckLyricGroupHeaderThumbnail == true;

    public bool ShowSingleDeckLyricGroupHeaderText =>
        IsPresentationSurface && ViewModel?.ShowSingleDeckLyricGroupHeaderText == true;

    public bool ShowSingleDeckLyricGroupHeaderList =>
        IsPresentationSurface && ViewModel?.ShowSingleDeckLyricGroupHeaderList == true;

    // x:Load flags for the six single-deck surfaces. A surface loads the first time it is shown and is never unloaded, because an
    // unload discards its realized cards and scroll position; a hidden surface stays collapsed. Only the view the operator uses is built.
    public bool LoadSingleDeckStandardThumbnail => LatchSurface(SingleDeckSurface.StandardThumbnail, ShowSingleDeckStandardThumbnail);

    public bool LoadSingleDeckStandardText => LatchSurface(SingleDeckSurface.StandardText, ShowSingleDeckStandardText);

    public bool LoadSingleDeckStandardList => LatchSurface(SingleDeckSurface.StandardList, ShowSingleDeckStandardList);

    public bool LoadSingleDeckLyricGroupHeaderThumbnail =>
        LatchSurface(SingleDeckSurface.LyricGroupThumbnail, ShowSingleDeckLyricGroupHeaderThumbnail);

    public bool LoadSingleDeckLyricGroupHeaderText => LatchSurface(SingleDeckSurface.LyricGroupText, ShowSingleDeckLyricGroupHeaderText);

    public bool LoadSingleDeckLyricGroupHeaderList => LatchSurface(SingleDeckSurface.LyricGroupList, ShowSingleDeckLyricGroupHeaderList);

    private bool LatchSurface(SingleDeckSurface surface, bool shown)
    {
        if (shown)
            _loadedSingleDeckSurfaces |= surface;

        return (_loadedSingleDeckSurfaces & surface) != 0;
    }

    [Flags]
    private enum SingleDeckSurface
    {
        None = 0,
        StandardThumbnail = 1,
        StandardText = 2,
        StandardList = 4,
        LyricGroupThumbnail = 8,
        LyricGroupText = 16,
        LyricGroupList = 32,
    }

    public async Task<bool> TryHandlePreviewKeyDownAsync(KeyRoutedEventArgs e)
    {
        if (ViewModel is null)
            return false;

        if (await TryHandleSelectedSlideShortcutAsync(e.Key).ConfigureAwait(true))
        {
            BringSelectedSlideDeckItemIntoView();
            return true;
        }

        if (IsSlideSeekKey(e.Key))
        {
            await ViewModel.StartSlideSeekAsync(e.Key).ConfigureAwait(true);
            BringSelectedSlideDeckItemIntoView();
            return true;
        }

        if (!await ViewModel.HandleKeyAsync(e.Key).ConfigureAwait(true))
            return false;

        BringSelectedSlideDeckItemIntoView();
        return true;
    }

    public bool TryHandlePreviewKeyUp(KeyRoutedEventArgs e)
    {
        if (ViewModel is null || !IsSlideSeekKey(e.Key))
            return false;

        ViewModel.StopSlideSeek();
        return true;
    }

    public static bool IsPointerInsideSlideCard(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is FrameworkElement { Tag: SlideCardItem or ShowSlideDeckItem })
                return true;

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void DeckRoot_PointerPressed(object sender, PointerRoutedEventArgs e) =>
        ClearSlideSelectionIfOutsideDeck(e);

    public void RestoreKeyboardFocus() =>
        KeyboardFocusTarget?.Focus(FocusState.Programmatic);

    public void ClearSlideSelectionIfOutsideDeck(PointerRoutedEventArgs e)
    {
        if (ViewModel is null)
            return;

        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
            return;

        if (IsPointerInsideSlideCard(e.OriginalSource as DependencyObject))
            return;

        ViewModel.ClearSlideSelection();
    }

    private void SlideDeckItem_DragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(MediaDrawerView.MediaItemDragFormat))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Add media cue to slide";
        e.DragUIOverride.IsCaptionVisible = true;
    }

    private async void SlideDeckItem_Drop(object sender, DragEventArgs e)
    {
        if (ViewModel is null)
            return;

        if (sender is not FrameworkElement { Tag: ShowSlideDeckItem slideItem })
            return;
        if (!e.DataView.Contains(MediaDrawerView.MediaItemDragFormat))
            return;

        var itemId = await e.DataView.GetDataAsync(MediaDrawerView.MediaItemDragFormat) as string;
        if (string.IsNullOrWhiteSpace(itemId))
            return;

        var mediaItem = ViewModel.MediaPanelItems.FirstOrDefault(item =>
            string.Equals(item.Id, itemId, StringComparison.OrdinalIgnoreCase))?.MediaItem;
        if (mediaItem == null)
            return;

        var presentationPath = slideItem.PresentationPath ?? ViewModel.OpenDocument?.SourcePath;
        if (string.IsNullOrWhiteSpace(presentationPath))
            return;

        await ViewModel.AddMediaItemToSlideAsync(presentationPath, slideItem.Slide.Id, mediaItem).ConfigureAwait(true);
    }

    internal void FreezeForNavigation()
    {
        if (_navigationFrozen)
            return;

        if (ViewModel is ShowViewModel vm)
            vm.PropertyChanged -= ViewModel_PropertyChanged;

        _navigationFrozen = true;
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ShowDeckContentPresenter presenter)
            return;

        if (e.OldValue is ShowViewModel oldVm)
            oldVm.PropertyChanged -= presenter.ViewModel_PropertyChanged;

        if (e.NewValue is ShowViewModel newVm)
        {
            presenter._navigationFrozen = false;
            presenter._lastSurfaceBindingSignature = string.Empty;
            newVm.PropertyChanged += presenter.ViewModel_PropertyChanged;
        }

        presenter.RefreshSurfaceBindings();
    }

    private static void OnSurfacePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ShowDeckContentPresenter presenter)
        {
            presenter._lastSurfaceBindingSignature = string.Empty;
            presenter.RefreshSurfaceBindings();
        }
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_navigationFrozen)
            return;

        if (string.IsNullOrWhiteSpace(e.PropertyName)
            || e.PropertyName is nameof(ShowViewModel.ShowPresentationSourcesEmpty)
                or nameof(ShowViewModel.ShowPresentationHomePrompt)
                or nameof(ShowViewModel.ShowBrowseStack)
                or nameof(ShowViewModel.ShowBrowseStackEmpty)
                or nameof(ShowViewModel.ShowSingleDeckStandardThumbnail)
                or nameof(ShowViewModel.ShowSingleDeckStandardText)
                or nameof(ShowViewModel.ShowSingleDeckStandardList)
                or nameof(ShowViewModel.ShowSingleDeckLyricGroupHeaderThumbnail)
                or nameof(ShowViewModel.ShowSingleDeckLyricGroupHeaderText)
                or nameof(ShowViewModel.ShowSingleDeckLyricGroupHeaderList))
        {
            RefreshSurfaceBindings();
        }
    }

    private void RefreshSurfaceBindings()
    {
        string signature = BuildSurfaceBindingSignature();
        if (signature == _lastSurfaceBindingSignature)
            return;

        _lastSurfaceBindingSignature = signature;
        Bindings.Update();
    }

    private string BuildSurfaceBindingSignature() =>
        string.Join(
            '|',
            ShowHomeSourcesEmpty,
            ShowHomeSelectPrompt,
            ShowBrowseStackSurface,
            ShowBrowseStackEmptySurface,
            ShowSingleDeckStandardThumbnail,
            ShowSingleDeckStandardText,
            ShowSingleDeckStandardList,
            ShowSingleDeckLyricGroupHeaderThumbnail,
            ShowSingleDeckLyricGroupHeaderText,
            ShowSingleDeckLyricGroupHeaderList);
}
