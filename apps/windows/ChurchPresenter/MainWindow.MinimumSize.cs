using System;

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace ChurchPresenter;

/// <summary>
/// Keeps the main window at least as large as its title bar content.
/// Ensures: the overlapped presenter refuses a size below <see cref="MinimumWidthDips"/> x <see cref="MinimumHeightDips"/>
/// effective pixels at the current display scale, and updates the limit when the scale changes.
/// </summary>
public sealed partial class MainWindow
{
    // The title bar holds about 1160 effective pixels of navigation, show controls, and caption buttons, and none of it
    // can shrink. A narrower window makes the root grid wider than the window, so every page lays out past its right edge.
    private const double MinimumWidthDips = 1240;
    private const double MinimumHeightDips = 720;

    private void AttachMinimumSize()
    {
        if (Content is not FrameworkElement root)
            return;

        root.Loaded += (_, _) =>
        {
            ApplyMinimumSize(root.XamlRoot);
            root.XamlRoot.Changed += (sender, _) => ApplyMinimumSize(sender);
        };
    }

    private void ApplyMinimumSize(XamlRoot? xamlRoot)
    {
        if (xamlRoot is null || AppWindow.Presenter is not OverlappedPresenter presenter)
            return;

        // The presenter takes physical pixels, like the other AppWindow sizes.
        double scale = xamlRoot.RasterizationScale;
        presenter.PreferredMinimumWidth = (int)Math.Ceiling(MinimumWidthDips * scale);
        presenter.PreferredMinimumHeight = (int)Math.Ceiling(MinimumHeightDips * scale);
    }
}
