using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Onboarding.Steps;

/// <summary>The shared width rule for the setup step pages.</summary>
/// <remarks>Ensures: every step switches between the "Wide" and "Narrow" visual states at the same width.</remarks>
internal static class StepLayout
{
    /// <summary>The width, in effective pixels, from which a step uses its wide layout.</summary>
    internal const double WideMinWidth = 720;

    internal static bool IsWide(double width) => width >= WideMinWidth;

    /// <summary>The dialog's step scroller around a page, or null when the page is not in one. Used to fill the step's height.</summary>
    internal static ScrollViewer? FindScroller(DependencyObject page)
    {
        DependencyObject? parent = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(page);
        while (parent is not null and not ScrollViewer)
            parent = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(parent);

        return parent as ScrollViewer;
    }

    /// <summary>The page height that fills the scroller's viewport, less the scroller's bottom padding.</summary>
    internal static double FillHeight(ScrollViewer scroller) => Math.Max(0, scroller.ViewportHeight - scroller.Padding.Bottom);

    /// <summary>Moves the page to the "Wide" or "Narrow" state for the given width.</summary>
    /// <returns>True when the page is now wide.</returns>
    internal static bool Apply(Control page, double width)
    {
        bool wide = IsWide(width);
        VisualStateManager.GoToState(page, wide ? "Wide" : "Narrow", false);
        return wide;
    }
}
