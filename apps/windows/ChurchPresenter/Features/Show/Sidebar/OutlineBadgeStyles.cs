using Microsoft.UI.Xaml;

namespace ChurchPresenter.Features.Show.Sidebar;

/// <summary>
/// Picks the InfoBadge dot style of an outline item from the live color token of its node (LIB-074, AUTH-060).
/// No token means the quiet marker for the last-selected source (LIB-058). The styles are XAML resources of
/// <see cref="ShowSidebarView"/>, so their brushes follow the element theme, including high contrast.
/// An item template binds to this static function because a template inside a NavigationView cannot find a converter resource.
/// </summary>
public static class OutlineBadgeStyles
{
    private static Style? _liveOn;
    private static Style? _liveOff;
    private static Style? _marker;

    /// <summary>Called by the view once its resources exist.</summary>
    public static void Register(Style liveOn, Style liveOff, Style marker)
    {
        _liveOn = liveOn;
        _liveOff = liveOff;
        _marker = marker;
    }

    public static Style? For(string? colorToken)
    {
        if (string.IsNullOrWhiteSpace(colorToken))
            return _marker;

        return string.Equals(colorToken, LiveDot.OnToken, StringComparison.OrdinalIgnoreCase) ? _liveOn : _liveOff;
    }
}
