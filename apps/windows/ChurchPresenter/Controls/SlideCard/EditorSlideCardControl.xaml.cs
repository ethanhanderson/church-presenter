using ChurchPresenter.ViewModels;

using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.SlideCard;

public sealed partial class EditorSlideCardControl : UserControl
{
    private RectangleClip? _thumbnailChromeClip;

    public static readonly DependencyProperty ItemProperty =
        DependencyProperty.Register(
            nameof(Item),
            typeof(WorkspaceSlideCardItem),
            typeof(EditorSlideCardControl),
            new PropertyMetadata(null, OnItemChanged));

    public EditorSlideCardControl()
    {
        InitializeComponent();
        SizeChanged += OnCardSizeChanged;
        ThumbnailChrome.Loaded += (_, _) => UpdateThumbnailChromeClip();
        ThumbnailChrome.SizeChanged += (_, _) => UpdateThumbnailChromeClip();
        Unloaded += OnUnloaded;
    }

    public WorkspaceSlideCardItem? Item
    {
        get => (WorkspaceSlideCardItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    private static void OnItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not EditorSlideCardControl control)
            return;

        control.DataContext = e.NewValue;
        control.UpdateCardHeight(control.ActualWidth);
    }

    private void OnCardSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _ = sender;
        UpdateCardHeight(e.NewSize.Width);
        UpdateThumbnailChromeClip();
    }

    private void UpdateCardHeight(double width)
    {
        if (width <= 0)
            return;

        if (DataContext is WorkspaceSlideCardItem item && item.ThumbnailStageWidth > 0)
        {
            double previewWidth = Math.Max(0, width - (SlideCardItem.ThumbnailPreviewInsetValue * 2));
            double thumbHeight = previewWidth * item.ThumbnailStageHeight / item.ThumbnailStageWidth;
            CardRoot.Height = SlideCardItem.ThumbnailPreviewInsetValue
                + thumbHeight
                + SlideCardItem.ThumbnailFooterHeightValue;
            return;
        }

        double fallbackPreviewWidth = Math.Max(0, width - (SlideCardItem.ThumbnailPreviewInsetValue * 2));
        CardRoot.Height = SlideCardItem.ThumbnailPreviewInsetValue
            + (fallbackPreviewWidth * 9.0 / 16.0)
            + SlideCardItem.ThumbnailFooterHeightValue;
    }

    private void UpdateThumbnailChromeClip() =>
        RoundedCompositionClip.Update(ThumbnailChrome, ThumbnailChrome.CornerRadius, ref _thumbnailChromeClip);

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        RoundedCompositionClip.Clear(ThumbnailChrome, ref _thumbnailChromeClip);
    }
}
