using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;

namespace ChurchPresenter.Controls;

/// <summary>
/// Draws a stage layout with sample content at 1920×1080 inside a Viewbox. The same control is the
/// gallery thumbnail and the editor canvas, so both show the same picture. The control builds its
/// own visuals, so item containers can recycle it.
/// </summary>
public sealed class StageSchematic : UserControl
{
    readonly Grid _canvas = new() { Width = 1920, Height = 1080, Background = new SolidColorBrush(Colors.Black) };

    public static readonly DependencyProperty LayoutProperty =
        DependencyProperty.Register(nameof(Layout), typeof(StageLayout), typeof(StageSchematic), new PropertyMetadata(null, (d, _) => ((StageSchematic)d).Render()));

    public StageLayout? Layout { get => (StageLayout?)GetValue(LayoutProperty); set => SetValue(LayoutProperty, value); }

    /// <summary>True in the editor: each element shows its bounds and a name chip.</summary>
    public bool ShowBounds { get; set; }

    int _selected = -1;
    public int SelectedIndex { get => _selected; set { _selected = value; Render(); } }

    public StageSchematic()
    {
        Content = new Viewbox { Stretch = Stretch.Uniform, Child = _canvas };
    }

    void Render()
    {
        _canvas.Children.Clear();
        if (Layout is null) return;
        for (int i = 0; i < Layout.Regions.Count; i++) _canvas.Children.Add(Region(Layout.Regions[i], i == _selected));
    }

    UIElement Region(StageRegion r, bool selected)
    {
        var accent = StageLayout.RegionAccent(r.Kind);
        var host = new Grid
        {
            Width = r.W, Height = r.H,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(r.X, r.Y, 0, 0),
        };
        host.Children.Add(Sample(r));
        if (ShowBounds)
        {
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
        }
        return host;
    }

    static UIElement Sample(StageRegion r)
    {
        var white = new SolidColorBrush(Colors.White);
        TextBlock T(string text, double size, Brush fg, FontWeight w) => new()
        {
            Text = text, FontSize = size, Foreground = fg, FontWeight = w, TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(24, 0, 24, 0), FontFamily = new FontFamily("Segoe UI Variable Display"),
        };
        double fit = Math.Min(r.H * 0.42, r.W * 0.12);
        return r.Kind switch
        {
            RegionKind.Current => T("My chains are gone\nI've been set free", Math.Min(r.H * 0.2, 110), white, FontWeights.SemiBold),
            RegionKind.Next => T("My God, my Savior has ransomed me", Math.Min(r.H * 0.2, 60), new SolidColorBrush(Color.FromArgb(255, 0xA1, 0xA1, 0xAA)), FontWeights.Normal),
            RegionKind.Clock => T("9:41", fit * 1.3, white, FontWeights.SemiBold),
            RegionKind.Timer => T("12:04", fit * 1.3, new SolidColorBrush(StageLayout.RegionAccent(RegionKind.Timer)), FontWeights.SemiBold),
            RegionKind.Message => new Grid
            {
                Background = new SolidColorBrush(Color.FromArgb(255, 0xC4, 0x2B, 0x1C)),
                Children = { T("Repeat chorus ×2, then bridge", 48, white, FontWeights.SemiBold) },
            },
            _ => new TextBlock
            {
                Text = "• Welcome first-time guests\n• John 3:16 — grace is a gift\n• Baptism video after point 2\n• Close with Doxology",
                FontSize = Math.Min(r.H * 0.07, 56), Foreground = white, Margin = new Thickness(32, 72, 32, 32), LineHeight = Math.Min(r.H * 0.11, 86),
                FontFamily = new FontFamily("Segoe UI Variable Text"),
            },
        };
    }
}
