using ChurchPresenter.ViewModels;
using ChurchPresenter.Services.Documents;

using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.UI;

namespace ChurchPresenter.Features.Editor.Navigator;

/// <summary>
/// Slide-group expander that applies WinUI lightweight styling resources
/// (<c>ExpanderHeaderBackground</c>, <c>ExpanderContentBackground</c>, foreground/chevron colors)
/// from the section group palette.
/// </summary>
public sealed partial class EditorSlideGroupExpander : UserControl
{
    private const float GroupPanelBackgroundOpacity = 0.58f;

    private static readonly SolidColorBrush TransparentBrush = new(Colors.Transparent);

    private WorkspaceSlideCardItem? _groupMenuCard;

    public static readonly DependencyProperty GroupProperty =
        DependencyProperty.Register(
            nameof(Group),
            typeof(EditorSlideGroupItem),
            typeof(EditorSlideGroupExpander),
            new PropertyMetadata(null, OnGroupChanged));

    public EditorSlideGroupExpander()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        ActualThemeChanged += (_, _) => RefreshGroupTheme();
        GroupExpander.Loaded += (_, _) => RefreshGroupTheme();
        GroupExpander.RegisterPropertyChangedCallback(Expander.IsExpandedProperty, OnExpanderIsExpandedChanged);
    }

    public EditorSlideGroupItem? Group
    {
        get => (EditorSlideGroupItem?)GetValue(GroupProperty);
        set => SetValue(GroupProperty, value);
    }

    private EditorWorkspaceViewModel? ViewModel => FindNavigator()?.ViewModel;

    private static void OnGroupChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is EditorSlideGroupExpander expander)
            expander.SyncFromGroup();
    }

    private void OnExpanderIsExpandedChanged(DependencyObject sender, DependencyProperty dp)
    {
        if (Group is null || GroupExpander.IsExpanded == Group.IsExpanded)
            return;

        Group.IsExpanded = GroupExpander.IsExpanded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        RefreshGroupTheme();
    }

    private void SyncFromGroup()
    {
        if (Group is null)
        {
            ApplyNeutralExpanderTheme();
            return;
        }

        GroupExpander.Header = Group;
        GroupExpander.IsExpanded = Group.IsExpanded;
        RefreshGroupTheme();
    }

    private void RefreshGroupTheme()
    {
        if (Group is null)
            return;

        ApplyGroupTheme(Group);
    }

    private void ApplyGroupTheme(EditorSlideGroupItem group)
    {
        if (!group.HasSlideGroup)
        {
            ApplyNeutralExpanderTheme();
            return;
        }

        SolidColorBrush backgroundBrush = CreateGroupPanelBackground(group.HeaderBackgroundBrush);
        ApplyColoredExpanderTheme(backgroundBrush, group.HeaderForegroundBrush);
    }

    private void ApplyNeutralExpanderTheme()
    {
        Brush headerBackground = LookupThemeBrush("SlideCardUngroupedFillBrush")
            ?? new SolidColorBrush(Color.FromArgb(255, 60, 60, 60));
        Brush contentBackground = headerBackground;
        Brush foreground = LookupThemeBrush("TextFillColorPrimaryBrush")
            ?? new SolidColorBrush(Colors.White);
        Brush chevron = LookupThemeBrush("TextFillColorSecondaryBrush")
            ?? foreground;
        Brush border = LookupThemeBrush("SlideCardUngroupedStrokeBrush")
            ?? new SolidColorBrush(Color.FromArgb(255, 90, 90, 90));

        GroupExpander.Background = contentBackground;
        GroupExpander.Foreground = foreground;
        GroupExpander.BorderBrush = border;
        GroupExpander.BorderThickness = new Thickness(1, 0, 1, 1);
        GroupExpander.Padding = new Thickness(8);

        ApplyExpanderResourceTheme(
            headerBackground,
            contentBackground,
            foreground,
            chevron,
            border,
            headerBorderThickness: new Thickness(1));
    }

    private void ApplyColoredExpanderTheme(SolidColorBrush backgroundBrush, SolidColorBrush foreground)
    {
        GroupExpander.Background = backgroundBrush;
        GroupExpander.Foreground = foreground;
        GroupExpander.BorderBrush = backgroundBrush;
        GroupExpander.BorderThickness = new Thickness(0);
        GroupExpander.Padding = new Thickness(8);

        ApplyExpanderResourceTheme(
            backgroundBrush,
            backgroundBrush,
            foreground,
            foreground,
            backgroundBrush);
    }

    private void ApplyExpanderResourceTheme(
        Brush headerBackground,
        Brush contentBackground,
        Brush foreground,
        Brush chevronForeground,
        Brush borderBrush,
        Thickness? headerBorderThickness = null)
    {
        ResourceDictionary resources = GroupExpander.Resources;
        Thickness resolvedHeaderBorderThickness = headerBorderThickness ?? new Thickness(0);

        resources["ExpanderHeaderBackground"] = headerBackground;
        resources["ExpanderHeaderForeground"] = foreground;
        resources["ExpanderHeaderForegroundPointerOver"] = foreground;
        resources["ExpanderHeaderForegroundPressed"] = foreground;
        resources["ExpanderHeaderBorderBrush"] = borderBrush;
        resources["ExpanderHeaderBorderPointerOverBrush"] = borderBrush;
        resources["ExpanderHeaderBorderPressedBrush"] = borderBrush;
        resources["ExpanderHeaderBorderThickness"] = resolvedHeaderBorderThickness;
        resources["ExpanderContentBackground"] = contentBackground;
        resources["ExpanderContentBorderBrush"] = borderBrush;
        resources["ExpanderChevronForeground"] = chevronForeground;
        resources["ExpanderChevronPointerOverForeground"] = chevronForeground;
        resources["ExpanderChevronPressedForeground"] = chevronForeground;
        resources["ExpanderChevronBackground"] = TransparentBrush;
        resources["ExpanderChevronPointerOverBackground"] = TransparentBrush;
        resources["ExpanderChevronPressedBackground"] = TransparentBrush;
        resources["ExpanderChevronBorderBrush"] = TransparentBrush;
        resources["ExpanderChevronBorderPointerOverBrush"] = TransparentBrush;
        resources["ExpanderChevronBorderPressedBrush"] = TransparentBrush;
    }

    private Brush? LookupThemeBrush(string key)
    {
        if (Application.Current.Resources.TryGetValue(key, out object? resource) && resource is Brush brush)
            return brush;

        return null;
    }

    private static SolidColorBrush CreateGroupPanelBackground(SolidColorBrush source)
    {
        var color = source.Color;
        byte alpha = (byte)Math.Clamp((int)Math.Round(255 * GroupPanelBackgroundOpacity), 0, 255);
        return new SolidColorBrush(Windows.UI.Color.FromArgb(alpha, color.R, color.G, color.B));
    }

    private SlideNavigatorView? FindNavigator()
    {
        DependencyObject? current = this;
        while (current != null)
        {
            if (current is SlideNavigatorView navigator)
                return navigator;

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private void SlideCard_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is WorkspaceSlideCardItem card)
        {
            ViewModel?.SelectSlideById(card.Slide.Id);
            FindNavigator()?.SyncSelection();
        }
    }

    private void AddSlideAfterMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is WorkspaceSlideCardItem card)
        {
            ViewModel?.SelectSlideById(card.Slide.Id);
            ViewModel?.AddSlideAfterSlide(card.Slide.Id);
            FindNavigator()?.SyncSelection();
        }
    }

    private void DuplicateSlideMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is WorkspaceSlideCardItem card)
        {
            ViewModel?.SelectSlideById(card.Slide.Id);
            ViewModel?.DuplicateSlideCommand.Execute(null);
            FindNavigator()?.SyncSelection();
        }
    }

    private void DeleteSlideMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is WorkspaceSlideCardItem card)
        {
            ViewModel?.SelectSlideById(card.Slide.Id);
            ViewModel?.DeleteSlideCommand.Execute(null);
            FindNavigator()?.SyncSelection();
        }
    }

    private void MoveSlideUpMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is WorkspaceSlideCardItem card)
        {
            ViewModel?.SelectSlideById(card.Slide.Id);
            ViewModel?.MoveSlideUpCommand.Execute(null);
            FindNavigator()?.SyncSelection();
        }
    }

    private void MoveSlideDownMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is WorkspaceSlideCardItem card)
        {
            ViewModel?.SelectSlideById(card.Slide.Id);
            ViewModel?.MoveSlideDownCommand.Execute(null);
            FindNavigator()?.SyncSelection();
        }
    }

    private void SlideContextFlyout_Opening(object sender, object e)
    {
        if (sender is not MenuFlyout flyout)
            return;

        var card = (flyout.Target as FrameworkElement)?.DataContext as WorkspaceSlideCardItem;
        _groupMenuCard = card;
        foreach (var item in flyout.Items.OfType<MenuFlyoutItem>())
        {
            if (item.Tag as string == "EnableDisable")
                item.Text = card?.Slide.Disabled == true ? "Enable" : "Disable";
        }

        RebuildSlideGroupMenu(flyout, card);
    }

    private void RebuildSlideGroupMenu(MenuFlyout flyout, WorkspaceSlideCardItem? card)
    {
        var menu = flyout.Items.OfType<MenuFlyoutSubItem>().FirstOrDefault(item =>
            string.Equals(item.Name, "SlideGroupMenu", StringComparison.Ordinal)
            || string.Equals(item.Text, "Group", StringComparison.Ordinal));
        if (menu == null)
            return;

        menu.Items.Clear();
        if (card == null || ViewModel == null)
        {
            menu.IsEnabled = false;
            return;
        }

        menu.IsEnabled = true;
        foreach (string section in PresentationModelUtilities.SongSections)
        {
            var item = new MenuFlyoutItem
            {
                Text = PresentationModelUtilities.FormatSectionLabel(section),
                Tag = section,
            };
            item.Click += SlideGroupMenuItem_Click;
            menu.Items.Add(item);
        }

        menu.Items.Add(new MenuFlyoutSeparator());
        var clearItem = new MenuFlyoutItem { Text = "Clear Group", Tag = string.Empty };
        clearItem.Click += SlideGroupMenuItem_Click;
        menu.Items.Add(clearItem);
    }

    private void SlideGroupMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem menuItem || _groupMenuCard == null)
            return;

        var section = menuItem.Tag as string;
        ViewModel?.AssignSlideGroup(_groupMenuCard.Slide.Id, string.IsNullOrWhiteSpace(section) ? null : section);
        FindNavigator()?.SyncSelection();
    }

    private void ToggleSlideEnabledMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not WorkspaceSlideCardItem card || ViewModel == null)
            return;

        ViewModel.SelectSlideById(card.Slide.Id);
        ViewModel.SelectedSlideEnabled = !ViewModel.SelectedSlideEnabled;
        FindNavigator()?.SyncSelection();
    }

    private async void EditSlideTransitionMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not WorkspaceSlideCardItem card
            || ViewModel == null
            || XamlRoot == null)
            return;

        ViewModel.SelectSlideById(card.Slide.Id);
        FindNavigator()?.SyncSelection();
        await ViewModel.PromptSlideTransitionAsync(XamlRoot);
    }

    private void CopyTextStyleMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is WorkspaceSlideCardItem card)
        {
            ViewModel?.SelectSlideById(card.Slide.Id);
            ViewModel?.CopySlideTextStyleCommand.Execute(null);
        }
    }

    private void ApplyThemeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is WorkspaceSlideCardItem card)
        {
            ViewModel?.SelectSlideById(card.Slide.Id);
            ViewModel?.ApplyThemeToSlideCommand.Execute(null);
        }
    }
}
