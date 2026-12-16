using ChurchPresenter.Onboarding;
using ChurchPresenter.Onboarding.Model;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Onboarding.Steps;

/// <summary>The Review page of the setup dialog: every choice, a Change link for each, and the apply progress.</summary>
/// <remarks>Requires: <see cref="ViewModel"/> is set before the page is shown. Ensures: the page changes state only through the view model commands.</remarks>
public sealed partial class ReviewStep : UserControl
{
    public ReviewStep()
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

    /// <summary>The glyph of the step a summary line belongs to, the same set the dialog header uses.</summary>
    public static string StepGlyph(OnboardingStep step) => step switch
    {
        OnboardingStep.Workspace => "",
        OnboardingStep.CloudAccount => "",
        OnboardingStep.Displays => "",
        OnboardingStep.Preferences => "",
        OnboardingStep.SetLists => "",
        _ => "",
    };

    /// <summary>The glyph for one summary line: the preference lines get their own icon, every other line uses its step's glyph.</summary>
    public static string LineGlyph(OnboardingStep step, string label) => label switch
    {
        "Theme" => "",
        "Media" => "",
        "Autosave" => "",
        "Updates" => "",
        _ => StepGlyph(step),
    };

    public static Visibility ShowGenericError(string? text, bool isCloudFailure) =>
        OnboardingBindings.IsGenericError(text, isCloudFailure) ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility ShowCloudError(string? text, bool isCloudFailure) =>
        OnboardingBindings.IsCloudError(text, isCloudFailure) ? Visibility.Visible : Visibility.Collapsed;

    private void Page_SizeChanged(object sender, SizeChangedEventArgs e) => StepLayout.Apply(this, e.NewSize.Width);

    private void Change_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm && sender is FrameworkElement { DataContext: OnboardingSummaryLine line })
            vm.GoToCommand.Execute(line.Step);
    }
}
