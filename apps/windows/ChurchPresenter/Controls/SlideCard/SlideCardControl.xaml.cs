using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.SlideCard;

public sealed partial class SlideCardControl : UserControl
{
    public static readonly DependencyProperty ItemProperty =
        DependencyProperty.Register(
            nameof(Item),
            typeof(SlideCardItem),
            typeof(SlideCardControl),
            new PropertyMetadata(null, OnItemChanged));

    public SlideCardControl() => InitializeComponent();

    public SlideCardItem? Item
    {
        get => (SlideCardItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    private static void OnItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SlideCardControl control)
            control.DataContext = e.NewValue;
    }
}
