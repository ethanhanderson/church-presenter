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

    public static readonly DependencyProperty ShowCheckProperty = DependencyProperty.Register(nameof(ShowCheck), typeof(bool), typeof(SlideCard), new PropertyMetadata(true));
    /// <summary>Shows the check badge on a selected card. The Edit page turns it off, because its rings already mark the selection.</summary>
    public bool ShowCheck { get => (bool)GetValue(ShowCheckProperty); set => SetValue(ShowCheckProperty, value); }

    public Visibility KeyVisibility(string? key, bool show) => show && !string.IsNullOrEmpty(key) ? Visibility.Visible : Visibility.Collapsed;

    public SlideCard() => InitializeComponent();

    /// <summary>On a small card the caption gives way to the number and the group key, which are beside it.</summary>
    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size room)
    {
        if (!double.IsInfinity(room.Width)) Caption.MaxWidth = Math.Clamp(Math.Floor(room.Width) - 68, 60, 150);
        return base.MeasureOverride(room);
    }

    static void OnWordsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((SlideCard)d).Thumb.Visibility = (bool)e.NewValue ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The words tile waits for the item: a tile that loads while the template of the list still makes the card does not get into the card.</summary>
    public bool ShowsWords(bool words, SlideItem? item) => words && item is { Slide.Item.Kind: not Data.ItemKind.Cue };
}
