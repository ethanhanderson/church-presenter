using System.Runtime.CompilerServices;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace ChurchPresenter.Hosting;

/// <summary>
/// Plays a horizontal page slide for frames that hold kept pages (I178). Every such frame navigates with
/// <see cref="SuppressNavigationTransitionInfo"/> and calls <see cref="Play"/> to slide the incoming page on its own RenderTransform
/// (Microsoft Learn, Page transitions: suppress the frame's animation when you play your own).
/// Why: a frame replays the transition info of its last navigation each time its content re-enters the tree. Inside a kept page that
/// replay ran on every return (recordings: the Show deck slid in again from its last inner direction, apart from the rest of the
/// page, and under the shell frame's built-in slide it did not move with the page at all). A suppressed navigation leaves nothing to
/// replay.
/// </summary>
internal static class FrameSlideTransition
{
    // Close to the built-in slide in recordings: a short, strong ease-out.
    private const double Distance = 120;
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(300);

    private sealed class Running
    {
        public required Storyboard Storyboard { get; init; }

        public required UIElement Page { get; init; }
    }

    private static readonly ConditionalWeakTable<Frame, Running> RunningSlides = new();

    /// <summary>The info to pass to the frame's navigate call: always a suppress, so the frame stores nothing it could replay.</summary>
    public static NavigationTransitionInfo FrameInfo { get; } = new SuppressNavigationTransitionInfo();

    /// <summary>
    /// Requires: called on the UI thread right after <paramref name="frame"/> navigated with <see cref="FrameInfo"/>.
    /// Ensures: a <see cref="SlideNavigationTransitionInfo"/> slides the frame's new content in from its edge; any other info, or
    /// system animations off, shows the content in place. A slide still running in the same frame ends at once, so no kept page is
    /// left offset. At the end the page has no RenderTransform from this class.
    /// </summary>
    public static void Play(Frame frame, NavigationTransitionInfo transition)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Finish(frame);
        if (frame.Content is not UIElement page || transition is not SlideNavigationTransitionInfo slide || !AnimationsEnabled())
            return;

        double from = slide.Effect == SlideNavigationTransitionEffect.FromLeft ? -Distance : Distance;
        var translate = new TranslateTransform { X = from };
        page.RenderTransform = translate;

        var animation = new DoubleAnimation
        {
            From = from,
            To = 0,
            Duration = Duration,
            EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 7 },
        };
        Storyboard.SetTarget(animation, translate);
        Storyboard.SetTargetProperty(animation, nameof(TranslateTransform.X));

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        var running = new Running { Storyboard = storyboard, Page = page };
        storyboard.Completed += (_, _) =>
        {
            if (RunningSlides.TryGetValue(frame, out Running? current) && ReferenceEquals(current, running))
                Finish(frame);
        };
        RunningSlides.AddOrUpdate(frame, running);
        storyboard.Begin();
    }

    private static void Finish(Frame frame)
    {
        if (!RunningSlides.TryGetValue(frame, out Running? running))
            return;

        RunningSlides.Remove(frame);
        running.Storyboard.Stop();
        if (running.Page.RenderTransform is TranslateTransform)
            running.Page.RenderTransform = null;
    }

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
