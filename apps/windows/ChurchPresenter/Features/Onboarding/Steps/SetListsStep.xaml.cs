using ChurchPresenter.Onboarding;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Features.Onboarding.Steps;

/// <summary>The Set lists page of the setup dialog: an optional Sunday Manager sign-in.</summary>
/// <remarks>
/// Requires: <see cref="ViewModel"/> is set before the page is shown.
/// Ensures: the password goes only to the sign-in command; wide, the split card fills the step's height.
/// </remarks>
public sealed partial class SetListsStep : UserControl
{
    private ScrollViewer? _scroller;

    public SetListsStep()
    {
        InitializeComponent();
        SundayCard.SignIn = password => ViewModel?.SundayManagerSignInCommand.ExecuteAsync(password) ?? Task.CompletedTask;
        SundayCard.SignOut = () => ViewModel?.SundayManagerSignOutCommand.ExecuteAsync(null) ?? Task.CompletedTask;
    }

    public OnboardingViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            Bindings?.Update();
        }
    }

    private void Page_SizeChanged(object sender, SizeChangedEventArgs e) => StepLayout.Apply(this, e.NewSize.Width);

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        _scroller = StepLayout.FindScroller(this);
        if (_scroller is not null)
            _scroller.SizeChanged += Scroller_SizeChanged;

        FitHeight();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        if (_scroller is not null)
            _scroller.SizeChanged -= Scroller_SizeChanged;

        _scroller = null;
    }

    private void Scroller_SizeChanged(object sender, SizeChangedEventArgs e) => FitHeight();

    /// <summary>The page is at least as tall as the scroll viewport, so the wide card can stretch to fill it.</summary>
    private void FitHeight()
    {
        if (_scroller is { } scroller)
            MinHeight = StepLayout.FillHeight(scroller);
    }
}
