using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using ChurchPresenter.Features.Show.Deck.Navigation;
using ChurchPresenter.Features.Show.Deck.Pages;
using ChurchPresenter.Features.Show.Sources;
using ChurchPresenter.Services.Show;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Features.Show.Deck;

public sealed partial class ShowDeckView : UserControl
{
    private bool _suppressContentNavigationSync;

    private Flyout? _transitionFlyout;
    private TransitionPickerDialogContent? _transitionFlyoutContent;
    private Button? _transitionFlyoutRemoveButton;

    internal ShowViewModel Vm => ViewModel ?? throw new InvalidOperationException($"{nameof(ViewModel)} is not set.");

    public ShowDeckView()
    {
        InitializeComponent();
        DeckContentFrame.Navigating += DeckContentFrame_Navigating;
        DeckContentFrame.Navigated += DeckContentFrame_Navigated;
        Loaded += ShowDeckView_Loaded;
    }

    public bool ShowsDeckToolbar
    {
        get => (bool)GetValue(ShowsDeckToolbarProperty);
        private set => SetValue(ShowsDeckToolbarProperty, value);
    }

    public static readonly DependencyProperty ShowsDeckToolbarProperty =
        DependencyProperty.Register(
            nameof(ShowsDeckToolbar),
            typeof(bool),
            typeof(ShowDeckView),
            new PropertyMetadata(false));

    private void ShowDeckView_Loaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null && DeckContentFrame.Content is null)
            SyncDeckContentNavigation(suppressTransition: true);
    }

    public ShowViewModel? ViewModel
    {
        get => TryGetViewModel();
        set => SetValue(ViewModelProperty, value);
    }

    private ShowViewModel? TryGetViewModel()
    {
        try
        {
            return (ShowViewModel?)GetValue(ViewModelProperty);
        }
        catch (COMException)
        {
            return null;
        }
    }

    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(
            nameof(ViewModel),
            typeof(ShowViewModel),
            typeof(ShowDeckView),
            new PropertyMetadata(null, OnViewModelChanged));

    public Control? KeyboardFocusTarget
    {
        get => (Control?)GetValue(KeyboardFocusTargetProperty);
        set => SetValue(KeyboardFocusTargetProperty, value);
    }

    public static readonly DependencyProperty KeyboardFocusTargetProperty =
        DependencyProperty.Register(
            nameof(KeyboardFocusTarget),
            typeof(Control),
            typeof(ShowDeckView),
            new PropertyMetadata(null, OnKeyboardFocusTargetChanged));

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ShowDeckView view)
            return;

        if (e.OldValue is ShowViewModel oldVm)
        {
            oldVm.PropertyChanged -= view.ViewModel_PropertyChanged;
            oldVm.BrowseStackScrollToSelectionRequested -= view.OnBrowseStackScrollToSelectionRequested;
        }

        if (e.NewValue is ShowViewModel newVm)
        {
            newVm.PropertyChanged += view.ViewModel_PropertyChanged;
            newVm.BrowseStackScrollToSelectionRequested += view.OnBrowseStackScrollToSelectionRequested;
            view.SyncDeckContentNavigation(suppressTransition: true);
        }
    }

    public void NavigateForSourceSelection(
        ShowSourceNavigationSelection selection,
        Action? onApplyCompleted = null)
    {
        if (ViewModel is null)
        {
            onApplyCompleted?.Invoke();
            return;
        }

        ShowDeckContentNavigation.NavigateForSourceSelection(
            DeckContentFrame,
            ViewModel,
            selection,
            suppress => _suppressContentNavigationSync = suppress,
            onApplyCompleted);
    }

    internal void OnThemeChanged()
    {
        ViewModel?.NotifySlideDeckThemeChromeChanged();
        if (ViewModel is not null)
            App.Services?.GetService<IShowDeckThumbnailService>()?.OnThemeChanged(ViewModel);
    }

    public void RestoreKeyboardFocus() =>
        KeyboardFocusTarget?.Focus(FocusState.Programmatic);

    public async Task<bool> TryHandlePreviewKeyDownAsync(KeyRoutedEventArgs e)
    {
        if (ActiveContentPresenter is { } presenter
            && await presenter.TryHandlePreviewKeyDownAsync(e).ConfigureAwait(true))
        {
            RestoreKeyboardFocus();
            return true;
        }

        return false;
    }

    public bool TryHandlePreviewKeyUp(KeyRoutedEventArgs e)
    {
        if (ActiveContentPresenter?.TryHandlePreviewKeyUp(e) != true)
            return false;

        RestoreKeyboardFocus();
        return true;
    }

    public static bool IsPointerInsideSlideCard(DependencyObject? source) =>
        ShowDeckContentPresenter.IsPointerInsideSlideCard(source);

    public void ClearSlideSelectionIfOutsideDeck(PointerRoutedEventArgs e) =>
        ActiveContentPresenter?.ClearSlideSelectionIfOutsideDeck(e);

    private void DeckRoot_PointerPressed(object sender, PointerRoutedEventArgs e) =>
        ClearSlideSelectionIfOutsideDeck(e);

    private void OnBrowseStackScrollToSelectionRequested(object? sender, EventArgs e) =>
        ActiveContentPresenter?.ScrollBrowseStackToSelectedPresentation();

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_suppressContentNavigationSync)
            return;

        ShowViewModel? viewModel = sender as ShowViewModel ?? TryGetViewModel();
        if (viewModel is null)
            return;

        if (string.IsNullOrWhiteSpace(e.PropertyName)
            || e.PropertyName is nameof(ShowViewModel.SelectedLibraryId)
                or nameof(ShowViewModel.SelectedPlaylistId))
        {
            SyncDeckContentNavigation(viewModel, suppressTransition: false);
            return;
        }

        // Playlist/library browse already owns the center column. OpenDocument/path
        // changes must not re-navigate that page (it recreates every slide card).
        if (viewModel.ShowBrowseStack)
            return;

        if (e.PropertyName is nameof(ShowViewModel.OpenDocument)
            or nameof(ShowViewModel.SelectedPresentationPath))
        {
            SyncDeckContentNavigation(viewModel, suppressTransition: false);
        }
    }

    private void SyncDeckContentNavigation(bool suppressTransition)
    {
        ShowViewModel? viewModel = TryGetViewModel();
        if (viewModel is null)
            return;

        SyncDeckContentNavigation(viewModel, suppressTransition);
    }

    private void SyncDeckContentNavigation(ShowViewModel viewModel, bool suppressTransition)
    {
        ShowDeckContentNavigation.NavigateForViewModelState(DeckContentFrame, viewModel, suppressTransition);
    }

    private void DeckContentFrame_Navigating(object sender, NavigatingCancelEventArgs e)
    {
        if (DeckContentFrame.Content is IShowDeckContentPage outgoing)
            outgoing.FreezeForNavigation();
    }

    private async void DeckContentFrame_Navigated(object sender, NavigationEventArgs e)
    {
        if (e.Content is Page page)
            await ShowDeckContentNavigation.ApplyIncomingPageAsync(page, e).ConfigureAwait(true);

        UpdateDeckToolbarVisibility();

        if (ActiveContentPresenter is { } presenter)
        {
            presenter.DragPreviewHost = SlideDeckDragPreviewHost;
            presenter.KeyboardFocusTarget = KeyboardFocusTarget;
        }
    }

    private void UpdateDeckToolbarVisibility()
    {
        ShowsDeckToolbar = DeckContentFrame.Content is Page page && page is not ShowDeckHomePage;
    }

    private static void OnKeyboardFocusTargetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ShowDeckView view)
            view.SyncKeyboardFocusTargetToPresenter();
    }

    private void SyncKeyboardFocusTargetToPresenter()
    {
        if (ActiveContentPresenter is { } presenter)
            presenter.KeyboardFocusTarget = KeyboardFocusTarget;
    }

    private ShowDeckContentPresenter? ActiveContentPresenter =>
        DeckContentFrame.Content is IShowDeckContentPage page ? page.ContentPresenter : null;
}
