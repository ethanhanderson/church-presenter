using System.Numerics;

using ChurchPresenter.Onboarding;

using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

using Windows.UI.ViewManagement;

namespace ChurchPresenter.Features.Onboarding.Steps;

/// <summary>The WelcomeStep page of the setup dialog.</summary>
/// <remarks>Requires: <see cref="ViewModel"/> is set before the page is shown. Ensures: the page changes state only through the view model; the entrance animation is skipped when Windows animations are off.</remarks>
public sealed partial class WelcomeStep : UserControl
{
    private const float RisePixels = 8f;

    public WelcomeStep()
    {
        InitializeComponent();
    }

    public OnboardingViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            // This page has no bindings.
        }
    }

    private void Page_SizeChanged(object sender, SizeChangedEventArgs e) => StepLayout.Apply(this, e.NewSize.Width);

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        if (!new UISettings().AnimationsEnabled)
            return;

        Visual visual = ElementCompositionPreview.GetElementVisual(Hero);
        ElementCompositionPreview.SetIsTranslationEnabled(Hero, true);
        Compositor compositor = visual.Compositor;
        CubicBezierEasingFunction ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0f, 0f), new Vector2(0f, 1f));

        ScalarKeyFrameAnimation fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, ease);
        fade.Duration = TimeSpan.FromMilliseconds(320);

        ScalarKeyFrameAnimation rise = compositor.CreateScalarKeyFrameAnimation();
        rise.InsertKeyFrame(0f, RisePixels);
        rise.InsertKeyFrame(1f, 0f, ease);
        rise.Duration = TimeSpan.FromMilliseconds(320);

        visual.StartAnimation("Opacity", fade);
        visual.StartAnimation("Translation.Y", rise);
    }
}
