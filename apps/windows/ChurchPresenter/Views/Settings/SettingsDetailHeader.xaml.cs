using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Views;

public sealed partial class SettingsDetailHeader : UserControl
{
    public static readonly DependencyProperty ParentSegmentTextProperty = DependencyProperty.Register(
        nameof(ParentSegmentText),
        typeof(string),
        typeof(SettingsDetailHeader),
        new PropertyMetadata("Settings", OnSegmentPropertyChanged));

    /// <summary>Optional second segment for a third-level page (Settings › Screens › Looks). Empty on second-level pages.</summary>
    public static readonly DependencyProperty MiddleSegmentTextProperty = DependencyProperty.Register(
        nameof(MiddleSegmentText),
        typeof(string),
        typeof(SettingsDetailHeader),
        new PropertyMetadata(string.Empty, OnSegmentPropertyChanged));

    public static readonly DependencyProperty CurrentSegmentTextProperty = DependencyProperty.Register(
        nameof(CurrentSegmentText),
        typeof(string),
        typeof(SettingsDetailHeader),
        new PropertyMetadata(string.Empty, OnSegmentPropertyChanged));

    public string ParentSegmentText
    {
        get => (string)GetValue(ParentSegmentTextProperty);
        set => SetValue(ParentSegmentTextProperty, value);
    }

    public string MiddleSegmentText
    {
        get => (string)GetValue(MiddleSegmentTextProperty);
        set => SetValue(MiddleSegmentTextProperty, value);
    }

    public string CurrentSegmentText
    {
        get => (string)GetValue(CurrentSegmentTextProperty);
        set => SetValue(CurrentSegmentTextProperty, value);
    }

    public SettingsDetailHeader()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        ParentLink.PointerEntered += ParentLink_PointerEntered;
        ParentLink.PointerExited += ParentLink_PointerExited;
        MiddleLink.PointerEntered += ParentLink_PointerEntered;
        MiddleLink.PointerExited += ParentLink_PointerExited;
        RefreshAutomationName();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ParentLink.PointerEntered -= ParentLink_PointerEntered;
        ParentLink.PointerExited -= ParentLink_PointerExited;
        MiddleLink.PointerEntered -= ParentLink_PointerEntered;
        MiddleLink.PointerExited -= ParentLink_PointerExited;
    }

    private static void OnSegmentPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SettingsDetailHeader header)
            header.RefreshAutomationName();
    }

    private void RefreshAutomationName()
    {
        string middle = MiddleSegmentText ?? string.Empty;
        Visibility middleVisibility = string.IsNullOrEmpty(middle) ? Visibility.Collapsed : Visibility.Visible;
        MiddleLink.Visibility = middleVisibility;
        MiddleChevron.Visibility = middleVisibility;

        string trail = string.Join(
            " > ",
            new[] { ParentSegmentText, middle, CurrentSegmentText }.Where(segment => !string.IsNullOrEmpty(segment)));
        AutomationProperties.SetName(this, trail);
    }

    private void ParentLink_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        // Same as current-page title + shell nav: theme primary text (dark in light, light in dark).
        ((Control)sender).Foreground = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
    }

    private void ParentLink_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        ((Control)sender).Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
    }

    // On a third-level page the first segment is two steps back (the hub); the middle segment is one step back.
    private void ParentLink_Click(object sender, RoutedEventArgs e)
    {
        Frame? frame = FindParentFrame();
        if (!string.IsNullOrEmpty(MiddleSegmentText))
            SettingsNavigation.GoBackWithoutTransition(frame);
        SettingsNavigation.GoBack(frame);
    }

    private void MiddleLink_Click(object sender, RoutedEventArgs e) => SettingsNavigation.GoBack(FindParentFrame());

    private Frame? FindParentFrame()
    {
        DependencyObject? d = this;
        while (d != null)
        {
            if (d is Page page)
                return page.Frame;
            d = VisualTreeHelper.GetParent(d);
        }

        return null;
    }
}
