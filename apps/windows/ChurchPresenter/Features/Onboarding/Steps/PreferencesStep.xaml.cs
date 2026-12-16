using ChurchPresenter.Onboarding;
using ChurchPresenter.Onboarding.Model;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Onboarding.Steps;

/// <summary>The Preferences page of the setup dialog: theme tiles and three default toggles.</summary>
/// <remarks>
/// Requires: <see cref="ViewModel"/> is set before the page is shown.
/// Ensures: picking a theme only sets <see cref="OnboardingViewModel.Theme"/>; the view model previews it.
/// </remarks>
public sealed partial class PreferencesStep : UserControl
{
    public PreferencesStep()
    {
        InitializeComponent();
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

    /// <summary>Shows the shared-settings notice only for the join choice.</summary>
    public static Visibility ShowWhenJoin(WorkspaceChoice choice) => choice == WorkspaceChoice.CloudJoin ? Visibility.Visible : Visibility.Collapsed;

    private void Page_SizeChanged(object sender, SizeChangedEventArgs e) => StepLayout.Apply(this, e.NewSize.Width);

    private void System_Checked(object sender, RoutedEventArgs e) => Choose(OnboardingTheme.System);

    private void Light_Checked(object sender, RoutedEventArgs e) => Choose(OnboardingTheme.Light);

    private void Dark_Checked(object sender, RoutedEventArgs e) => Choose(OnboardingTheme.Dark);

    private void Choose(OnboardingTheme theme)
    {
        if (ViewModel is { } vm && vm.Theme != theme)
            vm.Theme = theme;
    }
}
