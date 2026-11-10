using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

internal static class InspectorPaintRowSelection
{
    public static void GoTo(Control row, Border? chrome, bool selected)
    {
        VisualStateManager.GoToState(row, selected ? "Selected" : "Unselected", false);
        if (chrome is null)
            return;

        if (selected
            && Application.Current.Resources.TryGetValue("SubtleFillColorSecondaryBrush", out object? subtle)
            && subtle is Brush selectedBrush)
        {
            chrome.Background = selectedBrush;
        }
        else
        {
            chrome.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }
    }

    public static bool ContainsFocus(FrameworkElement row)
    {
        if (row.XamlRoot is null)
            return false;

        if (Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(row.XamlRoot) is not DependencyObject focused)
            return false;

        return IsInside(row, focused);
    }

    public static bool IsInside(DependencyObject root, DependencyObject? node)
    {
        for (DependencyObject? current = node; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, root))
                return true;
        }

        return false;
    }
}
