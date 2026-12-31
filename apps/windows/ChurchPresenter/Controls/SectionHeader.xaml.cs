using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>
/// The row of a header of the service: a card with a tint of the header's color, as wide as the items under it. A header without a color is
/// only its name. The button for its commands comes with the pointer.
/// </summary>
public sealed partial class SectionHeader : UserControl
{
    public SectionHeader() => InitializeComponent();

    /// <summary>The user asks for the commands of the header. The sender is this row, and the argument is the button to open them at.</summary>
    public event Action<SectionHeader, FrameworkElement>? MenuRequested;

    public string Title { get => Label.Text; set { Label.Text = value.Trim().Length == 0 ? "No name" : value; Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(More, $"Header options, {value}"); } }

    /// <summary>The color of the header. Transparent for a header without one.</summary>
    public Color Tint
    {
        get;
        set
        {
            field = value;
            // A bright color covers more than a dark one, so it gets less. All headers then have the same weight in the list.
            double light = (0.2126 * value.R + 0.7152 * value.G + 0.0722 * value.B) / 255;
            Fill.Background = new SolidColorBrush(value) { Opacity = 0.42 - 0.24 * light };
            Card.Visibility = Ui.Vis(value.A > 0);
        }
    }

    bool _over;

    void ShowMore() => More.Opacity = _over || More.FocusState == FocusState.Keyboard ? 1 : 0;
    void OnPointerEntered(object sender, PointerRoutedEventArgs e) { _over = true; ShowMore(); }
    void OnPointerExited(object sender, PointerRoutedEventArgs e) { _over = false; ShowMore(); }
    void OnMoreFocus(object sender, RoutedEventArgs e) => ShowMore();
    void OnMore(object sender, RoutedEventArgs e) => MenuRequested?.Invoke(this, More);
}
