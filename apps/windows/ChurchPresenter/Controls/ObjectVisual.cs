using ChurchPresenter.Data;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;

namespace ChurchPresenter.Controls;

/// <summary>
/// Draws one CanvasObject as program output. The editor canvas and the screens both use it, so the editor shows the words
/// where the audience sees them (same wrap, outline, shadow and alignment). Colors here are slide content, not app chrome.
/// </summary>
public static class ObjectVisual
{
    /// <summary>The object's box at its size, opacity, corner radius, fill and turn. The caller places it with Canvas.Left and Top.</summary>
    /// <param name="words">The words to draw for a text object; normally <see cref="CanvasObject.ShownText"/>.</param>
    /// <param name="noPicture">What a media object shows when it has no picture. The screens show nothing.</param>
    public static Border Build(CanvasObject o, string words, UIElement? noPicture = null)
    {
        var box = new Border
        {
            Width = o.W, Height = o.H, Opacity = o.Opacity,
            CornerRadius = new CornerRadius(o.CornerRadius),
            Background = new SolidColorBrush(o.Fill),
            RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5),
            RenderTransform = new RotateTransform { Angle = o.Rotation },
        };
        if (o.Kind == CanvasKind.Shape && o.StrokeWidth > 0)
        {
            box.BorderThickness = new Thickness(o.StrokeWidth);
            box.BorderBrush = new SolidColorBrush(o.StrokeColor);
        }
        if (o.Kind == CanvasKind.Media && PictureOf(o) is { Length: > 0 } picture)
            box.Background = new ImageBrush { ImageSource = Pictures.Load(picture), Stretch = Stretch.UniformToFill };
        else
            box.Child = o.Kind switch
            {
                CanvasKind.Text => Words(o, words),
                CanvasKind.Media => noPicture,
                _ => null,
            };
        return box;
    }

    /// <summary>The picture a media object shows: the image itself, or the still of a video. Empty when the file is missing or the item is deleted.</summary>
    public static string PictureOf(CanvasObject o) => SourceCatalog.Find(o.MediaFile) is { Missing: false } e ? e.Cue.Picture : "";

    /// <summary>
    /// The words with their outline and shadow. XAML text has no stroke, so the outline is eight copies around the words,
    /// and the shadow is one copy moved along ShadowAngle. Both grow with the text size, as on a real screen.
    /// </summary>
    static UIElement Words(CanvasObject o, string words)
    {
        double size = o.ShownSize, k = size / 96;
        var holder = new Grid { Width = o.W };
        if (o.Shadow && o.ShadowDistance > 0)
        {
            double a = o.ShadowAngle * Math.PI / 180, d = o.ShadowDistance * k;
            holder.Children.Add(Copy(o, words, o.ShadowColor, d * Math.Cos(a), d * Math.Sin(a)));
        }
        if (o.StrokeWidth > 0)
        {
            double w = o.StrokeWidth * k;
            foreach (var (dx, dy) in Around) holder.Children.Add(Copy(o, words, o.StrokeColor, dx * w, dy * w));
        }
        holder.Children.Add(Copy(o, words, o.TextColor, 0, 0));

        var v = o.VAlign switch { TextVAlign.Top => VerticalAlignment.Top, TextVAlign.Bottom => VerticalAlignment.Bottom, _ => VerticalAlignment.Center };
        if (!o.ScaleToFit) { holder.VerticalAlignment = v; return holder; }
        return new Viewbox { StretchDirection = StretchDirection.DownOnly, Stretch = Stretch.Uniform, VerticalAlignment = v, Child = holder };
    }

    static readonly (double, double)[] Around = [(-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1)];

    static TextBlock Copy(CanvasObject o, string words, Color color, double dx, double dy) => new()
    {
        Text = words,
        FontFamily = new FontFamily(o.FontFamily),
        FontSize = o.ShownSize,
        LineHeight = o.ShownSize * 1.25,
        FontWeight = o.Bold ? FontWeights.SemiBold : FontWeights.Normal,
        FontStyle = o.Italic ? FontStyle.Italic : FontStyle.Normal,
        Foreground = new SolidColorBrush(color),
        TextAlignment = o.Align switch { TextAlign.Left => TextAlignment.Left, TextAlign.Right => TextAlignment.Right, _ => TextAlignment.Center },
        TextWrapping = TextWrapping.Wrap,
        RenderTransform = dx == 0 && dy == 0 ? null : new TranslateTransform { X = dx, Y = dy },
    };
}
