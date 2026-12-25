using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>A stage layout in its editor: the picture with sample words, and over it the bounds and the name of each element.</summary>
public sealed partial class StageCanvas : UserControl
{
    readonly ItemImage _picture = new();
    readonly Canvas _bounds = new() { Width = 1920, Height = 1080 };

    public StageCanvas() => Content = new Grid { Children = { _picture, new Viewbox { Stretch = Stretch.Uniform, Child = _bounds } } };

    public StageLayout? Layout { get; private set; }

    /// <summary>Shows a layout with one selected element, or none for -1. Call it again after each change, because a layout does not tell.</summary>
    public void Show(StageLayout? layout, int selected)
    {
        Layout = layout;
        _picture.Item = layout;
        _picture.Refresh();
        _bounds.Children.Clear();
        for (int i = 0; i < layout?.Regions.Count; i++) _bounds.Children.Add(Bounds(layout.Regions[i], i == selected));
    }

    static Grid Bounds(StageRegion r, bool selected)
    {
        var accent = StageLayout.RegionAccent(r.Kind);
        var host = new Grid { Width = r.W, Height = r.H };
        Canvas.SetLeft(host, r.X);
        Canvas.SetTop(host, r.Y);
        host.Children.Add(new Border
        {
            BorderThickness = new Thickness(selected ? 6 : 3),
            BorderBrush = new SolidColorBrush(selected ? (Color)Application.Current.Resources["SystemAccentColorLight2"] : Color.FromArgb(110, accent.R, accent.G, accent.B)),
            CornerRadius = new CornerRadius(8),
        });
        host.Children.Add(new Border
        {
            Background = new SolidColorBrush(accent), CornerRadius = new CornerRadius(0, 0, 8, 0),
            Padding = new Thickness(14, 4, 14, 6),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = r.Label, FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Colors.Black) },
        });
        return host;
    }
}
