using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>One action of a cue, as its card shows it.</summary>
public sealed record CueLine(string Glyph, string Text);

/// <summary>The shared slide thumbnail. Set Item; set Compact for a small thumbnail such as a Table row.</summary>
public sealed partial class SlideThumbnail : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(SlideItem), typeof(SlideThumbnail), new PropertyMetadata(null));
    public static readonly DependencyProperty CompactProperty = DependencyProperty.Register(nameof(Compact), typeof(bool), typeof(SlideThumbnail), new PropertyMetadata(false, OnCompactChanged));

    public SlideItem? Item { get => (SlideItem?)GetValue(ItemProperty); set => SetValue(ItemProperty, value); }
    /// <summary>Small thumbnail: a smaller action icon and no length badge, which would cover the words.</summary>
    public bool Compact { get => (bool)GetValue(CompactProperty); set => SetValue(CompactProperty, value); }

    public bool IsCue(SlideItem? item) => item?.Slide.Item.Kind == Data.ItemKind.Cue;
    public bool HasBuilds(string? text) => !string.IsNullOrEmpty(text);
    public static string KeyTip(string? key) => string.IsNullOrEmpty(key) ? "" : $"Hot key {key}";

    public SlideThumbnail() => InitializeComponent();

    static void OnCompactChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var t = (SlideThumbnail)d;
        bool c = (bool)e.NewValue;
        t.Badges.Margin = new Thickness(c ? 3 : 5);
        t.Badges.Spacing = c ? 2 : 4;
        foreach (var b in new[] { t.KeyBadge, t.ActionBadge, t.ActionsBadge, t.TransitionBadge, t.TimeBadge })
        {
            b.Padding = c ? new Thickness(3, 1, 3, 1) : new Thickness(4, 2, 4, 2);
            b.MinHeight = c ? 0 : 20;
        }
        t.KeyLetter.FontSize = t.ActionIcon.FontSize = t.ActionsIcon.FontSize = t.TransitionIcon.FontSize = t.ActionsCount.FontSize = t.TimeText.FontSize = c ? 9 : 11;
        t.LengthBadge.Opacity = c ? 0 : 1;
    }
}
