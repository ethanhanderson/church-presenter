using System;
using System.ComponentModel;
using System.Linq;

using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.SlideCard;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

using Windows.System;
using Windows.UI.Core;

namespace ChurchPresenter.Views;

public sealed partial class ReflowPage : Page
{
    private string? _focusedSlideId;

    // Completes after the first load, so the first-open entrance shows a filled page (I176).
    private readonly TaskCompletionSource _firstLoad = new();

    public ReflowViewModel ViewModel { get; }

    public ReflowPage()
        : this(App.Services)
    {
    }

    private ReflowPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<ReflowViewModel>();
        InitializeComponent();
        DataContext = ViewModel;

        // First open after launch only (I176): the text editor comes in from the left and the slide thumbnails from the right.
        Controls.Common.ContentEntrance.RunOnFirstOpen(
            ChurchPresenter.Services.Shell.FirstOpenKeys.Reflow,
            new Controls.Common.EntranceRegion(ReflowTextPanel, Controls.Common.EntranceEdge.Left, _firstLoad.Task),
            new Controls.Common.EntranceRegion(ReflowThumbnailPanel, Controls.Common.EntranceEdge.Right, _firstLoad.Task));
        Loaded += ReflowPage_Loaded;
        Unloaded += ReflowPage_Unloaded;
        ActualThemeChanged += ReflowPage_ActualThemeChanged;
    }

    private void ReflowPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        foreach (var slide in ViewModel.Slides)
            slide.NotifyThemeChromeChanged();
    }

    private async void ReflowPage_Loaded(object sender, RoutedEventArgs e)
    {
        ViewModel.TextGroupsChanged += ViewModel_TextGroupsChanged;
        ViewModel.FocusRequested += ViewModel_FocusRequested;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        try
        {
            // The page is kept between visits (I178): a revisit rebinds the lists only when the presentation was reloaded.
            PresentationProject? before = ViewModel.Project;
            if (_firstLoad.Task.IsCompleted)
                await ViewModel.ResumeAsync();
            else
                await ViewModel.InitializeAsync();

            if (!ReferenceEquals(before, ViewModel.Project) || TextList.ItemsSource is null)
                BindTextGroups();

            ShowSelection();
        }
        finally
        {
            Hosting.ShowNavigationDiagnostics.Log("PageReady", $"page=Reflow revisit={_firstLoad.Task.IsCompleted}");
            _firstLoad.TrySetResult();
        }

        await ViewModel.WarmSlideCardsAsync();
    }

    private void ReflowPage_Unloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.TextGroupsChanged -= ViewModel_TextGroupsChanged;
        ViewModel.FocusRequested -= ViewModel_FocusRequested;
        ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        SlideCardPageLifecycle.OnNavigatedFrom(this, ViewModel.Slides);
        base.OnNavigatedFrom(e);
    }

    private void BindTextGroups()
    {
        if (ViewModel.HasSectionGroups)
        {
            TextGroupsSource.Source = ViewModel.TextGroups;
            TextList.ItemsSource = TextGroupsSource.View;
            return;
        }

        TextList.ItemsSource = ViewModel.TextGroups.SelectMany(group => group).ToList();
    }

    private void ViewModel_TextGroupsChanged(object? sender, EventArgs e) => BindTextGroups();

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReflowViewModel.SelectedSlideItem))
            ShowSelection();
    }

    /// <summary>Mirrors the selected slide into the thumbnail grid and the text list.</summary>
    private void ShowSelection()
    {
        WorkspaceSlideCardItem? card = ViewModel.SelectedSlideItem;
        if (!ReferenceEquals(ThumbnailGrid.SelectedItem, card))
            ThumbnailGrid.SelectedItem = card;

        if (card != null)
            ThumbnailGrid.ScrollIntoView(card);

        ReflowTextItem? text = ViewModel.FindTextItem(card?.Slide.Id);
        if (text == null || ReferenceEquals(TextList.SelectedItem, text))
            return;

        TextList.SelectedItem = text;
        TextList.ScrollIntoView(text);
    }

    private void ThumbnailGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.FirstOrDefault() is WorkspaceSlideCardItem item)
            ViewModel.SelectSlideById(item.Slide.Id);
    }

    private void ReflowTextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { Tag: string slideId })
            return;

        _focusedSlideId = slideId;
        ViewModel.SelectSlideById(slideId);
    }

    private async void ReflowTextBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not TextBox { Tag: string slideId } box)
            return;

        if (e.Key == VirtualKey.Enter && IsControlDown())
        {
            e.Handled = true;
            await ViewModel.InsertSlideBreakAsync(slideId, box.SelectionStart);
        }
        else if (e.Key == VirtualKey.Back && box.SelectionStart == 0 && box.SelectionLength == 0 && ViewModel.FindTextItem(slideId)?.IsFirst == false)
        {
            e.Handled = true;
            await ViewModel.CombineWithPreviousAsync(slideId);
        }
    }

    /// <summary>Keeps navigation keys inside the text block so the list does not take focus when the caret cannot move.</summary>
    private void ReflowTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Home or VirtualKey.End or VirtualKey.PageUp or VirtualKey.PageDown)
            e.Handled = true;
    }

    private static bool IsControlDown() =>
        InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);

    private async void InsertSlideBreakButton_Click(object sender, RoutedEventArgs e)
    {
        var slideId = _focusedSlideId ?? ViewModel.SelectedSlideItem?.Slide.Id;
        if (slideId == null)
            return;

        var caret = FindTextBox(slideId)?.SelectionStart ?? int.MaxValue;
        await ViewModel.InsertSlideBreakAsync(slideId, caret);
    }

    private void ViewModel_FocusRequested(object? sender, ReflowFocusRequest request) =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => FocusBlock(request));

    private void FocusBlock(ReflowFocusRequest request)
    {
        ReflowTextItem? item = ViewModel.FindTextItem(request.SlideId);
        if (item == null)
            return;

        TextList.ScrollIntoView(item);
        TextBox? box = FindTextBox(request.SlideId);
        if (box == null)
            return;

        box.Focus(FocusState.Programmatic);
        box.SelectionStart = Math.Min(request.CaretIndex, box.Text.Length);
    }

    /// <summary>Finds the block TextBox of a slide. The section ComboBox holds its own hidden TextBox, so match on the tag.</summary>
    private TextBox? FindTextBox(string slideId)
    {
        ReflowTextItem? item = ViewModel.FindTextItem(slideId);
        if (item == null || TextList.ContainerFromItem(item) is not DependencyObject container)
            return null;

        return FindDescendant<TextBox>(container, box => Equals(box.Tag, slideId));
    }

    private static T? FindDescendant<T>(DependencyObject root, Func<T, bool> match)
        where T : DependencyObject
    {
        for (var index = 0; index < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, index);
            if (child is T found && match(found))
                return found;

            T? nested = FindDescendant(child, match);
            if (nested != null)
                return nested;
        }

        return null;
    }

    private void PresentationThemePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (((ComboBox)sender).SelectedItem is ThemeTemplate theme && theme.Id != ViewModel.PresentationTheme?.Id)
            ViewModel.SelectPresentationTheme(theme.Id);
    }

    private void SlideStylePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (((ComboBox)sender).SelectedItem is ThemeTemplateSlide slide && slide.Id != ViewModel.SelectedSlideStyle?.Id)
            ViewModel.SelectSlideStyle(slide.Id);
    }
}
