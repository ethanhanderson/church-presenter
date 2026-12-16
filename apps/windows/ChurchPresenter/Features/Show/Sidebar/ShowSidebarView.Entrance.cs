using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Features.Show.Sidebar;

public sealed partial class ShowSidebarView
{
    // The NavigationView template part that holds the pane header, the outline, and the pane footer (the items pane), but not the deck.
    private const string PaneContentPartName = "PaneContentGrid";

    /// <summary>
    /// The pane part of the template, for the first-open entrance of the Show page (I176): the deck is this view's content, so the
    /// whole view cannot move with the pane.
    /// Requires: the view has loaded (the pane part exists only then). Ensures: returns null when the template has no pane part.
    /// </summary>
    internal UIElement? FindPaneEntranceTarget() => FindDescendantByName(this, PaneContentPartName);

    private static FrameworkElement? FindDescendantByName(DependencyObject root, string name)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Name: var childName } element && childName == name)
                return element;

            if (FindDescendantByName(child, name) is { } found)
                return found;
        }

        return null;
    }
}
