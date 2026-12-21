using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>The shared slide thumbnail. Set Item; set Compact for a small thumbnail such as a Table row.</summary>
public sealed partial class SlideThumbnail : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(SlideItem), typeof(SlideThumbnail), new PropertyMetadata(null));
    public static readonly DependencyProperty CompactProperty = DependencyProperty.Register(nameof(Compact), typeof(bool), typeof(SlideThumbnail), new PropertyMetadata(false, OnCompactChanged));

    public SlideItem? Item { get => (SlideItem?)GetValue(ItemProperty); set => SetValue(ItemProperty, value); }
    /// <summary>Small thumbnail: a smaller action icon and no length badge, which would cover the words.</summary>
    public bool Compact { get => (bool)GetValue(CompactProperty); set => SetValue(CompactProperty, value); }

    public SlideThumbnail()
    {
        InitializeComponent();
        // The thumbnail background option lives on the Show page; every thumbnail on every page follows it.
        Loaded += (_, _) => ThumbView.Changed += OnThumbViewChanged;
        Unloaded += (_, _) => ThumbView.Changed -= OnThumbViewChanged;
    }

    void OnThumbViewChanged() => Item?.RefreshBackdrop();

    static void OnCompactChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var t = (SlideThumbnail)d;
        bool c = (bool)e.NewValue;
        t.Badges.Margin = new Thickness(c ? 3 : 5);
        t.Badges.Spacing = c ? 2 : 4;
        foreach (var b in new[] { t.ActionBadge, t.ActionsBadge })
        {
            b.Padding = c ? new Thickness(3, 1, 3, 1) : new Thickness(4, 2, 4, 2);
            b.MinHeight = c ? 0 : 20;
        }
        t.ActionIcon.FontSize = t.ActionsIcon.FontSize = t.ActionsCount.FontSize = c ? 9 : 11;
        t.LengthBadge.Opacity = c ? 0 : 1;
    }
}
