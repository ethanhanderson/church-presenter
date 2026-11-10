#nullable enable

using System.Numerics;

using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace ChurchPresenter.Controls;

/// <summary>
/// Applies a composition rounded-rectangle clip so child content respects <see cref="CornerRadius"/>.
/// WinUI <c>Border</c> corner rounding does not reliably clip descendants on its own.
/// </summary>
internal static class RoundedCompositionClip
{
    public static void Update(FrameworkElement element, CornerRadius cornerRadius, ref RectangleClip? clipStorage)
    {
        if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
            return;

        if (!HasRoundedCorners(cornerRadius))
        {
            Clear(element, ref clipStorage);
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        RectangleClip clip = clipStorage ??= visual.Compositor.CreateRectangleClip();
        float width = (float)element.ActualWidth;
        float height = (float)element.ActualHeight;
        clip.Left = 0;
        clip.Top = 0;
        clip.Right = width;
        clip.Bottom = height;
        clip.TopLeftRadius = ToRadius(cornerRadius.TopLeft);
        clip.TopRightRadius = ToRadius(cornerRadius.TopRight);
        clip.BottomLeftRadius = ToRadius(cornerRadius.BottomLeft);
        clip.BottomRightRadius = ToRadius(cornerRadius.BottomRight);
        visual.Clip = clip;
    }

    public static void Clear(FrameworkElement element, ref RectangleClip? clipStorage)
    {
        ElementCompositionPreview.GetElementVisual(element).Clip = null;
        clipStorage?.Dispose();
        clipStorage = null;
    }

    private static bool HasRoundedCorners(CornerRadius cornerRadius) =>
        cornerRadius.TopLeft > 0
        || cornerRadius.TopRight > 0
        || cornerRadius.BottomLeft > 0
        || cornerRadius.BottomRight > 0;

    private static Vector2 ToRadius(double value) => new((float)value, (float)value);
}
