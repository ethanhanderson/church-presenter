using System.Numerics;

using ChurchPresenter.Hosting;
using ChurchPresenter.Services.Shell;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;

namespace ChurchPresenter.Controls.Common;

/// <summary>The edge a region enters from. Pick the edge the region sits against, so it moves in from where it lives.</summary>
internal enum EntranceEdge
{
    /// <summary>A left pane (sidebar, navigator).</summary>
    Left,

    /// <summary>A right pane (output column, inspector).</summary>
    Right,

    /// <summary>The main content area or a bottom drawer: late content slides up (Microsoft Learn, content transition guidance).</summary>
    Bottom,
}

/// <summary>
/// One part of a page that enters on first open.
/// <paramref name="Ready"/> completes when the region's content is in place; the region stays hidden until then, so an empty
/// region never animates in. Null means the region is ready when it loads.
/// <paramref name="Target"/> resolves the element that moves, when it exists only after <paramref name="Element"/> loads (a template
/// part); it runs at that load, before the first frame. Null means <paramref name="Element"/> moves.
/// </summary>
internal sealed record EntranceRegion(UIElement Element, EntranceEdge From, Task? Ready = null, Func<UIElement?>? Target = null);

/// <summary>
/// Plays the content entrance of a shell page the first time the page opens after launch, and never again in the session (I176).
/// Uses the WinUI property transitions (<see cref="UIElement.OpacityTransition"/>, <see cref="UIElement.TranslationTransition"/>):
/// a fade with a short slide from the region's own edge, all regions at once with no stagger. Page-to-page motion stays with the
/// frame's navigation transition; this class never touches it.
/// </summary>
internal static class ContentEntrance
{
    private const float HorizontalDistance = 40f;
    private const float VerticalDistance = 32f;
    private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(333);

    // A region whose content never reports ready still enters, so a slow or failed load never leaves it hidden.
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// Requires: called on the UI thread before the page's first frame (the page constructor, after <c>InitializeComponent</c>).
    /// Ensures: on the first call for <paramref name="pageKey"/> in the session, hides each region at once and fades and slides it in
    /// when it has loaded and its content is ready; returns true. On every later call, changes nothing and returns false.
    /// Ensures: with system animations off, claims the key and shows the regions with no motion.
    /// Ensures: the transitions are cleared after the entrance, so later changes to the regions never animate through them.
    /// </summary>
    public static bool RunOnFirstOpen(string pageKey, params EntranceRegion[] regions)
    {
        ArgumentException.ThrowIfNullOrEmpty(pageKey);
        ArgumentNullException.ThrowIfNull(regions);

        IFirstOpenGate? gate = App.Services?.GetService<IFirstOpenGate>();
        if (gate is null || !gate.TryClaim(pageKey))
        {
            ShowNavigationDiagnostics.Log("Entrance.Skip", $"page={pageKey}");
            return false;
        }

        if (!AnimationsEnabled())
        {
            ShowNavigationDiagnostics.Log("Entrance.Play", $"page={pageKey} motion=off");
            return true;
        }

        ShowNavigationDiagnostics.Log("Entrance.Play", $"page={pageKey} regions={regions.Length}");
        foreach (EntranceRegion region in regions)
        {
            if (region.Target is null)
                Hide(region.Element, region.From);

            _ = PlayWhenReadyAsync(pageKey, region);
        }

        return true;
    }

    private static async Task PlayWhenReadyAsync(string pageKey, EntranceRegion region)
    {
        UIElement? element = region.Element;
        try
        {
            if (region.Element is FrameworkElement { IsLoaded: false } framework)
                await WaitForLoadedAsync(framework).ConfigureAwait(true);

            if (region.Target is not null)
            {
                element = region.Target();
                if (element is null)
                {
                    ShowNavigationDiagnostics.Log("Entrance.Skip", $"page={pageKey} region={DescribeRegion(region)} target=missing");
                    return;
                }

                Hide(element, region.From);
            }

            if (region.Ready is { IsCompleted: false } ready)
                await Task.WhenAny(ready, Task.Delay(ReadyTimeout)).ConfigureAwait(true);

            // One more dispatcher pass so the content that just arrived has measured before it moves.
            await Task.Yield();
        }
        catch (Exception ex)
        {
            ShowNavigationDiagnostics.Log("Entrance.Wait", $"page={pageKey} failed={ex.GetType().Name}");
        }

        element.OpacityTransition = new Microsoft.UI.Xaml.ScalarTransition { Duration = FadeDuration };
        element.TranslationTransition = new Microsoft.UI.Xaml.Vector3Transition { Duration = SlideDuration };
        element.Opacity = 1;
        element.Translation = Vector3.Zero;
        ShowNavigationDiagnostics.Log("Entrance.Start", $"page={pageKey} region={DescribeRegion(region)}");

        await Task.Delay(SlideDuration + TimeSpan.FromMilliseconds(50)).ConfigureAwait(true);
        element.OpacityTransition = null;
        element.TranslationTransition = null;
    }

    private static void Hide(UIElement element, EntranceEdge from)
    {
        element.Opacity = 0;
        element.Translation = StartOffset(from);
    }

    private static Task WaitForLoadedAsync(FrameworkElement element)
    {
        var loaded = new TaskCompletionSource();
        void OnLoaded(object sender, RoutedEventArgs e)
        {
            element.Loaded -= OnLoaded;
            loaded.TrySetResult();
        }

        element.Loaded += OnLoaded;
        if (element.IsLoaded)
        {
            element.Loaded -= OnLoaded;
            loaded.TrySetResult();
        }

        return loaded.Task;
    }

    private static Vector3 StartOffset(EntranceEdge edge) => edge switch
    {
        EntranceEdge.Left => new Vector3(-HorizontalDistance, 0, 0),
        EntranceEdge.Right => new Vector3(HorizontalDistance, 0, 0),
        _ => new Vector3(0, VerticalDistance, 0),
    };

    private static string DescribeRegion(EntranceRegion region) =>
        region.Element is FrameworkElement { Name.Length: > 0 } named
            ? $"{named.Name}({region.From})"
            : $"{region.Element.GetType().Name}({region.From})";

    private static bool AnimationsEnabled()
    {
        try
        {
            return new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
        }
        catch (Exception)
        {
            return true;
        }
    }
}
