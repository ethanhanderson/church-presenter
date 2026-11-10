using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Hit target for horizontal value scrubbing. Sets
/// <see cref="UIElement.ProtectedCursor"/> to
/// <see cref="InputSystemCursorShape.SizeWestEast"/> so the resize cursor
/// applies only to the label, not the NumberBox text field.
/// </summary>
public sealed class InspectorScrubHandle : ContentControl
{
    public InspectorScrubHandle()
    {
        Background = new SolidColorBrush(Colors.Transparent);
        HorizontalContentAlignment = HorizontalAlignment.Left;
        VerticalContentAlignment = VerticalAlignment.Center;
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
    }
}
