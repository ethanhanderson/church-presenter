using ChurchPresenter.Controls;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.SlideCard;
using ChurchPresenter.ViewModels;

using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.UI;

namespace ChurchPresenter.Features.Show.Deck;

public sealed partial class ShowDeckContentPresenter
{
    private const double DragPreviewCardWidth = 136;
    private const double DragPreviewStackOffset = 8;

    private async Task<SoftwareBitmap?> TryCreateSlideDeckDragBitmapAsync(
        ShowSlideDeckItem primaryCard,
        IReadOnlyList<ShowSlideDeckItem> orderedItems,
        int totalCount)
    {
        if (orderedItems.Count == 0)
            return null;

        int dragIndex = FindDragDeckItemIndex(orderedItems, primaryCard);
        if (dragIndex < 0)
            dragIndex = orderedItems.Count - 1;

        int stackStart = Math.Max(0, dragIndex - 2);
        var stackItems = orderedItems.Skip(stackStart).Take(dragIndex - stackStart + 1).ToList();
        if (stackItems.Count == 0)
            stackItems.Add(primaryCard);

        double cardHeight = DragPreviewCardWidth * primaryCard.ThumbnailCardOuterHeight / primaryCard.ThumbnailCardOuterWidth;
        int backCount = Math.Max(0, stackItems.Count - 1);
        double canvasWidth = DragPreviewCardWidth + (backCount * DragPreviewStackOffset);
        double canvasHeight = cardHeight + (backCount * DragPreviewStackOffset);

        var canvas = new Grid
        {
            Width = canvasWidth,
            Height = canvasHeight,
            Background = new SolidColorBrush(Colors.Transparent),
        };

        for (int index = 0; index < stackItems.Count; index++)
        {
            bool isFront = index == stackItems.Count - 1;
            int depthFromFront = stackItems.Count - 1 - index;
            double offset = depthFromFront * DragPreviewStackOffset;

            UIElement card = BuildDragPreviewCard(stackItems[index], DragPreviewCardWidth, showFooter: isFront);
            card.Opacity = isFront ? 1 : 0.82 - (depthFromFront * 0.08);
            card.RenderTransform = new Microsoft.UI.Xaml.Media.TranslateTransform { X = offset, Y = offset };

            canvas.Children.Add(card);
        }

        if (totalCount > 1)
        {
            Border badge = BuildDragCountBadge(totalCount);
            badge.HorizontalAlignment = HorizontalAlignment.Right;
            badge.VerticalAlignment = VerticalAlignment.Top;
            badge.Margin = new Thickness(0, 4, 4, 0);
            canvas.Children.Add(badge);
        }

        return await RenderElementToSoftwareBitmapAsync(canvas, canvasWidth, canvasHeight).ConfigureAwait(true);
    }

    private static int FindDragDeckItemIndex(IReadOnlyList<ShowSlideDeckItem> orderedItems, ShowSlideDeckItem primaryCard)
    {
        for (int index = 0; index < orderedItems.Count; index++)
        {
            ShowSlideDeckItem candidate = orderedItems[index];
            if (!string.Equals(candidate.Slide.Id, primaryCard.Slide.Id, StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.Equals(candidate.InstanceKey, primaryCard.InstanceKey, StringComparison.OrdinalIgnoreCase))
                return index;
        }

        return orderedItems.ToList().FindIndex(item =>
            string.Equals(item.Slide.Id, primaryCard.Slide.Id, StringComparison.OrdinalIgnoreCase));
    }

    private Border BuildDragPreviewCard(ShowSlideDeckItem item, double outerWidth, bool showFooter)
    {
        double scale = outerWidth / item.ThumbnailCardOuterWidth;
        double innerWidth = item.ThumbnailCardInnerWidth * scale;
        double previewWidth = item.ThumbnailPreviewWidth * scale;
        double previewHeight = item.ThumbnailPreviewHeight * scale;
        double footerHeight = showFooter ? item.ThumbnailFooterHeight * scale : 0;
        double innerHeight = (item.ThumbnailPreviewInset * scale) + previewHeight + footerHeight;
        double outerInset = item.ThumbnailCardOuterInset * scale;

        Color groupColor = ParseGroupColor(item);
        Brush groupBrush = new SolidColorBrush(groupColor);
        Brush footerText = new SolidColorBrush(ContrastForeground(groupColor));

        var outer = new Border
        {
            Width = outerWidth,
            Height = innerHeight + (outerInset * 2),
            Background = groupBrush,
            BorderBrush = new SolidColorBrush(Color.FromArgb(48, 0, 0, 0)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6 * scale),
            Padding = new Thickness(outerInset),
        };

        var body = new Grid
        {
            Width = innerWidth,
            Height = innerHeight,
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength((item.ThumbnailPreviewInset * scale) + previewHeight) },
            },
        };

        if (showFooter)
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(footerHeight) });

        var thumbFrame = new Border
        {
            Width = previewWidth,
            Height = previewHeight,
            Margin = new Thickness(item.ThumbnailPreviewInset * scale, item.ThumbnailPreviewInset * scale, item.ThumbnailPreviewInset * scale, 0),
            CornerRadius = new CornerRadius(5 * scale),
            Child = BuildDragPreviewThumbnail(item, previewWidth, previewHeight),
        };
        Grid.SetRow(thumbFrame, 0);
        body.Children.Add(thumbFrame);

        if (showFooter)
        {
            var footer = new Grid
            {
                Height = footerHeight,
                Padding = new Thickness(12 * scale, 5 * scale, 12 * scale, 5 * scale),
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                },
            };
            footer.Children.Add(new TextBlock
            {
                FontSize = 11 * scale,
                FontWeight = FontWeights.SemiBold,
                Foreground = footerText,
                Text = $"{item.Ordinal}",
                TextLineBounds = TextLineBounds.Tight,
            });
            var labelBlock = new TextBlock
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                FontSize = 11 * scale,
                FontWeight = FontWeights.SemiBold,
                Foreground = footerText,
                Text = item.FooterLabel,
                TextLineBounds = TextLineBounds.Tight,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 1,
            };
            Grid.SetColumn(labelBlock, 1);
            footer.Children.Add(labelBlock);
            Grid.SetRow(footer, 1);
            body.Children.Add(footer);
        }

        outer.Child = body;
        return outer;
    }

    private UIElement BuildDragPreviewThumbnail(ShowSlideDeckItem item, double width, double height)
    {
        var root = new Grid
        {
            Width = width,
            Height = height,
        };

        if (item.ThumbnailShowsCheckerboard)
            root.Children.Add(new ThemeTransparencyPaperHost());
        else
            root.Background = ResolveDragPreviewThumbBackground(item);

        if (item.Thumbnail is ImageSource thumbnail)
        {
            root.Children.Add(new Viewbox
            {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Child = new Image
                {
                    Source = thumbnail,
                    Stretch = Stretch.Uniform,
                },
            });
        }

        return root;
    }

    private static Brush ResolveDragPreviewThumbBackground(ShowSlideDeckItem item)
    {
        if (item.ThumbnailShowsBackdrop && item.ThumbnailBgColor.A > 0)
            return new SolidColorBrush(item.ThumbnailBgColor);

        return new SolidColorBrush(Colors.Black);
    }

    private Border BuildDragCountBadge(int count)
    {
        Brush accent = FlattenBrushForDragPreview(
            LookupThemeBrush("AccentFillColorDefaultBrush"),
            new SolidColorBrush(Color.FromArgb(255, 0, 120, 212)));
        Brush onAccent = FlattenBrushForDragPreview(
            LookupThemeBrush("TextOnAccentFillColorPrimaryBrush"),
            new SolidColorBrush(Colors.White));

        return new Border
        {
            MinWidth = 26,
            MinHeight = 26,
            Padding = new Thickness(8, 4, 8, 4),
            Background = accent,
            CornerRadius = new CornerRadius(13),
            Child = new TextBlock
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = onAccent,
                Text = count.ToString(),
                TextLineBounds = TextLineBounds.Tight,
            },
        };
    }

    private async Task<SoftwareBitmap?> RenderElementToSoftwareBitmapAsync(UIElement element, double width, double height)
    {
        int pixelWidth = (int)Math.Max(1, Math.Ceiling(width));
        int pixelHeight = (int)Math.Max(1, Math.Ceiling(height));

        DragPreviewHost?.Children.Clear();
        if (DragPreviewHost is null)
            return null;

        DragPreviewHost.Children.Add(element);
        DragPreviewHost.UpdateLayout();

        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));

        var rtb = new RenderTargetBitmap();
        await rtb.RenderAsync(element, pixelWidth, pixelHeight);
        var pixels = await rtb.GetPixelsAsync();

        DragPreviewHost?.Children.Clear();

        var bitmap = new SoftwareBitmap(
            BitmapPixelFormat.Bgra8,
            rtb.PixelWidth,
            rtb.PixelHeight,
            BitmapAlphaMode.Premultiplied);
        bitmap.CopyFromBuffer(pixels);

        if (bitmap.BitmapPixelFormat != BitmapPixelFormat.Bgra8 || bitmap.BitmapAlphaMode != BitmapAlphaMode.Premultiplied)
            bitmap = SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);

        return bitmap;
    }

    private Brush? LookupThemeBrush(string key)
    {
        if (Resources.TryGetValue(key, out object? local) && local is Brush localBrush)
            return localBrush;
        if (Application.Current.Resources.TryGetValue(key, out object? app) && app is Brush appBrush)
            return appBrush;
        return null;
    }

    private static Brush FlattenBrushForDragPreview(Brush? brush, Brush fallback)
    {
        if (brush is AcrylicBrush acrylic)
            return new SolidColorBrush(acrylic.FallbackColor);
        if (brush is SolidColorBrush solid)
            return solid;
        return fallback;
    }

    private static Color ParseGroupColor(ShowSlideDeckItem item)
    {
        if (!PresentationModelUtilities.SlideHasGroup(item.Slide))
            return Color.FromArgb(255, 0x3C, 0x3C, 0x3C);

        string hex = SlideGroupThumbnailColors.GetHexColorForSlide(item.Slide);
        hex = hex.Trim().TrimStart('#');
        if (hex.Length != 6)
            return Color.FromArgb(255, 0x40, 0x40, 0x40);

        return Color.FromArgb(
            255,
            Convert.ToByte(hex[..2], 16),
            Convert.ToByte(hex.Substring(2, 2), 16),
            Convert.ToByte(hex.Substring(4, 2), 16));
    }

    private static Color ContrastForeground(Color background)
    {
        double luminance = (0.299 * background.R) + (0.587 * background.G) + (0.114 * background.B);
        return luminance > 160
            ? Color.FromArgb(255, 0x1A, 0x1A, 0x1A)
            : Colors.White;
    }
}

