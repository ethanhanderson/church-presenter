using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Views;

/// <summary>
/// Centers settings content with a Windows settings max width (~1008 px).
/// Wrap the constrained column in a <see cref="Grid"/> so SettingsExpander is not parented by a MaxWidth StackPanel.
/// </summary>
internal static class SettingsPageLayout
{
    internal const double MaxContentWidth = 1008;

    /// <summary>
    /// Caps <paramref name="widthTarget"/> at <see cref="MaxContentWidth"/> and centers it in the window (REQ-ADM-078).
    /// </summary>
    public static void BindSettingsColumnWidth(Page page, FrameworkElement widthTarget, double horizontalInset = 72)
    {
        widthTarget.HorizontalAlignment = HorizontalAlignment.Center;
        widthTarget.VerticalAlignment = VerticalAlignment.Top;

        void Update()
        {
            if (page.ActualWidth <= 0)
                return;

            double available = Math.Max(0, page.ActualWidth - horizontalInset);
            double width = Math.Min(MaxContentWidth, available);
            widthTarget.Width = width;
            widthTarget.MaxWidth = width;
        }

        page.SizeChanged += (_, _) => Update();
        page.Loaded += (_, _) => Update();
        Update();
    }
}
