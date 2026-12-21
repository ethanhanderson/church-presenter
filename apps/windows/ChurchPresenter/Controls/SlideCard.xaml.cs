using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>The shared slide card. Set Item; set Words for Easy view's plain words tile.</summary>
public sealed partial class SlideCard : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(SlideItem), typeof(SlideCard), new PropertyMetadata(null));
    public static readonly DependencyProperty WordsProperty = DependencyProperty.Register(nameof(Words), typeof(bool), typeof(SlideCard), new PropertyMetadata(false, OnWordsChanged));

    public SlideItem? Item { get => (SlideItem?)GetValue(ItemProperty); set => SetValue(ItemProperty, value); }
    public bool Words { get => (bool)GetValue(WordsProperty); set => SetValue(WordsProperty, value); }

    public static readonly DependencyProperty ShowGroupKeyProperty = DependencyProperty.Register(nameof(ShowGroupKey), typeof(bool), typeof(SlideCard), new PropertyMetadata(false));
    /// <summary>Shows the group key on a group's first card. Only the Show page has group keys.</summary>
    public bool ShowGroupKey { get => (bool)GetValue(ShowGroupKeyProperty); set => SetValue(ShowGroupKeyProperty, value); }

    public static readonly DependencyProperty ShowCheckProperty = DependencyProperty.Register(nameof(ShowCheck), typeof(bool), typeof(SlideCard), new PropertyMetadata(true, OnShowCheckChanged));
    /// <summary>Shows the check badge on a selected card. The Edit page turns it off, because its rings already mark the selection.</summary>
    public bool ShowCheck { get => (bool)GetValue(ShowCheckProperty); set => SetValue(ShowCheckProperty, value); }

    static void OnShowCheckChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((SlideCard)d).SelectionCheck.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed;

    public Visibility KeyVisibility(string? key, bool show) => show && !string.IsNullOrEmpty(key) ? Visibility.Visible : Visibility.Collapsed;

    public SlideCard() => InitializeComponent();

    static void OnWordsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var c = (SlideCard)d;
        bool w = (bool)e.NewValue;
        c.Thumb.Visibility = w ? Visibility.Collapsed : Visibility.Visible;
        c.WordsTile.Visibility = w ? Visibility.Visible : Visibility.Collapsed;
    }
}
