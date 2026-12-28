using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>
/// The row of a header of the service. Its color fills the whole row, dark enough for white text in both themes. A header without a color is a
/// quiet label, as the other lists have. Inset is the room at the sides of the name, so the name stands in line with the items.
/// </summary>
public sealed partial class SectionHeader : UserControl
{
    public SectionHeader() => InitializeComponent();

    public Thickness Inset { get => Band.Padding; set => Band.Padding = value; }

    public string Title { get => Label.Text; set => Label.Text = value; }

    /// <summary>The color of the header. Transparent for a header without one.</summary>
    public Color Tint
    {
        get;
        set
        {
            field = value;
            Band.Background = new SolidColorBrush(value.A > 0 ? SlideItem.Readable(value) : value);
            Label.Style = (Style)Application.Current.Resources[value.A > 0 ? "ColoredHeaderTextStyle" : "PaneHeaderTextStyle"];
        }
    }
}
